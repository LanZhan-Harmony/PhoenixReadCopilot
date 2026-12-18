using System.Collections.Concurrent;
using Danmaku.Core.Enums;
using Danmaku.Core.Models;
using Microsoft.Extensions.ObjectPool;
using Vortice.Direct2D1;

namespace Danmaku.Core;

/// <summary>
/// 对象池管理器，使用 Microsoft.Extensions.ObjectPool.
/// </summary>
internal sealed class ObjectPoolManager : IDisposable
{
    private bool _isDisposed;

    // 使用 Microsoft.Extensions.ObjectPool
    private readonly ObjectPool<DanmakuItem> _danmakuItemPool;
    private readonly ObjectPool<DanmakuDirectXRenderItem> _renderItemPool;

    // 纹理缓存 - 使用 ConcurrentDictionary（纹理不适合对象池）
    private readonly ConcurrentDictionary<TextureCacheKey, TexturePoolEntry> _textureCache;

    internal ObjectPoolManager()
    {
        // 创建 DanmakuItem 对象池（使用默认策略）
        DefaultObjectPoolProvider danmakuItemPolicy = new() { MaximumRetained = 2000 };
        _danmakuItemPool = danmakuItemPolicy.Create(new DanmakuItemPoolPolicy());

        // 创建 RenderItem 对象池（使用默认策略）
        DefaultObjectPoolProvider renderItemPolicy = new() { MaximumRetained = 2000 };
        _renderItemPool = renderItemPolicy.Create(new RenderItemPoolPolicy());

        // 纹理缓存（使用引用计数，支持同屏重复弹幕共享纹理）
        _textureCache = new ConcurrentDictionary<TextureCacheKey, TexturePoolEntry>();
    }

    /// <summary>
    /// 纹理缓存条目.
    /// </summary>
    private sealed class TexturePoolEntry
    {
        internal ID2D1Bitmap1? Bitmap;
        internal float Width;
        internal float Height;
        internal int RefCount; // 引用计数
    }

    #region DanmakuItem 对象池

    /// <summary>
    /// DanmakuItem 对象池策略.
    /// </summary>
    private sealed class DanmakuItemPoolPolicy : IPooledObjectPolicy<DanmakuItem>
    {
        public DanmakuItem Create()
        {
            return new DanmakuItem();
        }

        public bool Return(DanmakuItem obj)
        {
            // 重置对象状态
            if (obj is null)
            {
                return false;
            }

            obj.Id = string.Empty;
            obj.StartMs = 0;
            obj.HasBorder = false;
            obj.HasOutline = true;
            obj.AllowDensityControl = true;
            obj.IsRealtime = false;
            obj.BaseFontSize = 0;
            obj.OutlineSize = 2f;
            obj.FontFamilyName = null;
            obj.Text = string.Empty;
            obj.IsBold = null;
            obj.Mode = DanmakuMode.Rolling;
            obj.TextColor = Microsoft.UI.Colors.White;
            obj.OutlineColor = Microsoft.UI.Colors.Black;
            obj.DurationMs = 0;

            return true;
        }
    }

    /// <summary>
    /// 从对象池获取 DanmakuItem.
    /// </summary>
    internal DanmakuItem RentDanmakuItem()
    {
        return _danmakuItemPool.Get();
    }

    /// <summary>
    /// 归还 DanmakuItem 到对象池.
    /// </summary>
    internal void ReturnDanmakuItem(DanmakuItem? item)
    {
        if (item is not null)
        {
            _danmakuItemPool.Return(item);
        }
    }

    #endregion

    #region DanmakuDirectXRenderItem 对象池

    /// <summary>
    /// RenderItem 对象池策略.
    /// </summary>
    private sealed class RenderItemPoolPolicy : IPooledObjectPolicy<DanmakuDirectXRenderItem>
    {
        private static readonly DanmakuItem EmptyDanmakuItem = new();

        public DanmakuDirectXRenderItem Create()
        {
            // 创建一个空的 RenderItem（需要后续 Initialize）
            return new DanmakuDirectXRenderItem(EmptyDanmakuItem);
        }

        public bool Return(DanmakuDirectXRenderItem obj)
        {
            if (obj is null)
            {
                return false;
            }

            // 🔧 修复：释放 TextLayout
            // 每个 RenderItem 都有自己的 TextLayout，必须释放
            // 注意：缓存中的 TextLayout 由 MarkTextureUnused 负责释放
            obj.TextLayout?.Dispose();
            obj.TextLayout = null;
            obj.TextFormat = null;
            obj.CachedBitmap = null;
            obj.HasIncrementedCacheRef = false;
            obj.Item = EmptyDanmakuItem;
            if (obj.Segments is not null)
            {
                foreach (DanmakuSegment segment in obj.Segments)
                {
                    segment?.Dispose();
                }
                obj.Segments.Clear();
                obj.Segments = null;
            }

            return true;
        }
    }

    /// <summary>
    /// 从对象池获取 DanmakuDirectXRenderItem.
    /// </summary>
    internal DanmakuDirectXRenderItem RentRenderItem(DanmakuItem item)
    {
        DanmakuDirectXRenderItem renderItem = _renderItemPool.Get();
        renderItem.Initialize(item);
        return renderItem;
    }

    /// <summary>
    /// 归还 DanmakuDirectXRenderItem 到对象池.
    /// </summary>
    internal void ReturnRenderItem(DanmakuDirectXRenderItem? item)
    {
        if (item is not null)
        {
            _renderItemPool.Return(item);
        }
    }

    /// <summary>
    /// 归还 DanmakuDirectXRenderItem 到对象池，并清理对应的纹理缓存.
    /// </summary>
    /// <param name="item">要归还的渲染项.</param>
    internal void ReturnRenderItemAndClearTexture(DanmakuDirectXRenderItem? item)
    {
        if (item is null)
        {
            return;
        }

        // 先清理纹理缓存（仅当该项实际持有了纹理引用计数时才释放）
        item.CachedBitmap = null;
        if (item.HasIncrementedCacheRef)
        {
            TextureCacheKey key = new(
                item.Item.Text,
                item.Item.TextColor,
                item.Item.OutlineColor,
                item.FontSize,
                item.Item.HasOutline
            );

            MarkTextureUnused(key);
            item.HasIncrementedCacheRef = false;
        }

        // 再归还 RenderItem
        _renderItemPool.Return(item);
    }

    #endregion

    #region 纹理缓存管理

    /// <summary>
    /// 存储纹理到缓存（引用计数初始为 1），并返回实际生效的位图实例.
    /// </summary>
    internal ID2D1Bitmap1 PreRenderTexture(
        TextureCacheKey key,
        ID2D1Bitmap1 bitmap,
        float width,
        float height
    )
    {
        TexturePoolEntry newEntry = new()
        {
            Bitmap = bitmap,
            Width = width,
            Height = height,
            RefCount = 1,
        };

        if (_textureCache.TryAdd(key, newEntry))
        {
            return bitmap;
        }

        // 若并发已写入同键条目，释放多余位图并增加现有条目引用计数
        bitmap.Dispose();
        if (
            _textureCache.TryGetValue(key, out TexturePoolEntry? existing)
            && existing.Bitmap is not null
        )
        {
            Interlocked.Increment(ref existing.RefCount);
            return existing.Bitmap;
        }

        return bitmap;
    }

    /// <summary>
    /// 从缓存获取纹理（支持按需递增引用计数）.
    /// </summary>
    internal bool TryGetTexture(
        TextureCacheKey key,
        out ID2D1Bitmap1? bitmap,
        out float width,
        out float height,
        bool incrementRef = false
    )
    {
        if (_textureCache.TryGetValue(key, out TexturePoolEntry? entry) && entry.Bitmap is not null)
        {
            if (incrementRef)
            {
                Interlocked.Increment(ref entry.RefCount);
            }

            bitmap = entry.Bitmap;
            width = entry.Width;
            height = entry.Height;
            return true;
        }

        bitmap = null;
        width = 0;
        height = 0;
        return false;
    }

    /// <summary>
    /// 标记纹理引用计数减 1，仅当引用归零时才真正释放 GPU 资源.
    /// </summary>
    internal void MarkTextureUnused(TextureCacheKey key)
    {
        if (_textureCache.TryGetValue(key, out TexturePoolEntry? entry))
        {
            if (Interlocked.Decrement(ref entry.RefCount) <= 0)
            {
                if (_textureCache.TryRemove(key, out TexturePoolEntry? removed))
                {
                    removed.Bitmap?.Dispose();
                    removed.Bitmap = null;
                }
            }
        }
    }

    /// <summary>
    /// 获取纹理缓存统计信息.
    /// </summary>
    internal (int Total, int InUse) GetTextureStats()
    {
        int total = _textureCache.Count;
        int inUse = _textureCache.Values.Count(e => e.RefCount > 0);
        return (total, inUse);
    }

    /// <summary>
    /// 获取对象池统计信息（注意：ObjectPool 不提供 Count）.
    /// </summary>
    internal (int TextureCache, int TextLayoutCache) GetPoolStats()
    {
        return (_textureCache.Count, 0);
    }

    #endregion

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        // 清空纹理缓存
        foreach (TexturePoolEntry entry in _textureCache.Values)
        {
            entry.Bitmap?.Dispose();
        }
        _textureCache.Clear();

        // 注意：Microsoft.Extensions.ObjectPool 会自动管理池中的对象
        // 不需要手动清理
    }
}
