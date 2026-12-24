using System.Numerics;
using System.Runtime.CompilerServices;
using Danmaku.Core.Enums;
using Danmaku.Core.Models;
using SharpGen.Runtime;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Windows.UI;

namespace Danmaku.Core;

/// <summary>
/// DanmakuDirectXRender 的辅助方法部分.
/// 包含资源创建、缓存管理和绘制辅助方法.
/// </summary>
internal partial class DanmakuDirectXRender
{
    #region 资源创建和缓存管理

    /// <summary>
    /// 获取或创建文本格式（使用缓存提升性能）.
    /// </summary>
    /// <param name="fontFamily">字体名称.</param>
    /// <param name="fontSize">字体大小.</param>
    /// <param name="isBold">是否粗体.</param>
    /// <returns>DirectWrite 文本格式.</returns>
    private IDWriteTextFormat GetOrCreateTextFormat(string fontFamily, float fontSize, bool isBold)
    {
        string key = $"{fontFamily}_{fontSize:F1}_{isBold}";

        lock (_resourceManager.CacheLock)
        {
            if (
                !_resourceManager.TextFormatCache.TryGetValue(
                    key,
                    out IDWriteTextFormat? textFormat
                )
            )
            {
                textFormat = _resourceManager.DWriteFactory.CreateTextFormat(
                    fontFamily,
                    isBold ? FontWeight.Bold : FontWeight.Normal,
                    FontStyle.Normal,
                    FontStretch.Normal,
                    fontSize
                );

                textFormat.WordWrapping = WordWrapping.NoWrap;

                // 限制缓存大小
                if (_resourceManager.TextFormatCache.Count < 100)
                {
                    _resourceManager.TextFormatCache[key] = textFormat;
                }
            }

            return textFormat;
        }
    }

    /// <summary>
    /// 获取或创建画刷（使用缓存提升性能）.
    /// </summary>
    /// <param name="color">颜色.</param>
    /// <returns>D2D1 纯色画刷.</returns>
    private ID2D1SolidColorBrush? GetOrCreateBrush(Color color)
    {
        uint colorKey = (uint)(color.A << 24 | color.R << 16 | color.G << 8 | color.B);

        lock (_resourceManager.CacheLock)
        {
            if (!_resourceManager.BrushCache.TryGetValue(colorKey, out ID2D1SolidColorBrush? brush))
            {
                brush = _resourceManager.D2DContext.CreateSolidColorBrush(
                    new Vortice.Mathematics.Color(color.R, color.G, color.B, color.A)
                );

                // 限制缓存大小
                if (_resourceManager.BrushCache.Count < 200)
                {
                    _resourceManager.BrushCache[colorKey] = brush;
                }
            }

            return brush;
        }
    }

    /// <summary>
    /// 创建颜色画刷（不使用缓存）.
    /// </summary>
    /// <param name="color">颜色.</param>
    /// <returns>D2D1 纯色画刷.</returns>
    private ID2D1SolidColorBrush CreateColorBrush(Color color)
    {
        return _resourceManager.D2DContext.CreateSolidColorBrush(
            new Vortice.Mathematics.Color(color.R, color.G, color.B, color.A)
        );
    }

    /// <summary>
    /// 在主帧 BeginDraw 之前预光栅化缺失的弹幕纹理，直接以 BitmapOptions.Target 绘制并复用缓存画刷.
    /// </summary>
    private void PreRasterizeMissingTextures()
    {
        if (_resourceManager.D2DTargetBitmap is null)
        {
            return;
        }

        bool switchedTarget = false;
        long startTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
        double maxTicks =
            MaxRasterizationMsPerFrame * System.Diagnostics.Stopwatch.Frequency / 1000.0;
        try
        {
            for (uint layerId = 0; layerId < _renderLayerList.Length; layerId++)
            {
                int count = _snapshotCounts[layerId];
                for (int i = 0; i < count; i++)
                {
                    if (_isStopped)
                    {
                        return;
                    }

                    DanmakuDirectXRenderItem renderItem = _renderSnapshots[layerId][i];
                    if (
                        renderItem.CachedBitmap is not null
                        || !renderItem.IsFirstRenderTimeSet
                        || (renderItem.TextLayout is null && renderItem.Segments is null)
                    )
                    {
                        continue;
                    }

                    TextureCacheKey key = GetTextureCacheKey(renderItem);
                    if (
                        _resourceManager.ObjectPool.TryGetTexture(
                            key,
                            out ID2D1Bitmap1? existingBitmap,
                            out _,
                            out _,
                            incrementRef: !renderItem.HasIncrementedCacheRef
                        )
                    )
                    {
                        renderItem.HasIncrementedCacheRef = true;
                        renderItem.CachedBitmap = existingBitmap;
                        continue;
                    }

                    if (
                        _frameRasterizationCount >= MaxRasterizationsPerFrame
                        || (
                            _frameRasterizationCount > 0
                            && (System.Diagnostics.Stopwatch.GetTimestamp() - startTimestamp)
                                >= maxTicks
                        )
                    )
                    {
                        return;
                    }

                    _frameRasterizationCount++;
                    switchedTarget = true;

                    ID2D1Bitmap1? newBitmap = CreateTextBitmap(renderItem);
                    if (newBitmap is not null)
                    {
                        renderItem.CachedBitmap = _resourceManager.ObjectPool.PreRenderTexture(
                            key,
                            newBitmap,
                            renderItem.Width,
                            renderItem.Height
                        );
                        renderItem.HasIncrementedCacheRef = true;
                    }
                }
            }
        }
        finally
        {
            if (switchedTarget && _resourceManager.D2DContext is not null)
            {
                _resourceManager.D2DContext.Target = _resourceManager.D2DTargetBitmap;
            }
        }
    }

    /// <summary>
    /// 创建文本的位图纹理（直接在 D2DContext 上使用 BitmapOptions.Target 离屏渲染，避免 CompatibleRenderTarget 分配）.
    /// </summary>
    /// <param name="renderItem">要渲染的弹幕项.</param>
    /// <returns>创建的位图，如果失败则返回 null.</returns>
    private ID2D1Bitmap1? CreateTextBitmap(DanmakuDirectXRenderItem renderItem)
    {
        ID2D1Bitmap1? targetBitmap = null;
        try
        {
            if (renderItem.Item is null)
            {
                return null;
            }

            // 计算位图尺寸，需要为描边预留额外空间
            float outlinePadding = renderItem.Item.HasOutline
                ? (float)_configState.OutlineSize * 2
                : 0;
            int width = (int)Math.Ceiling(renderItem.Width + outlinePadding);
            int height = (int)Math.Ceiling(renderItem.Height + outlinePadding);

            if (width <= 0 || height <= 0 || width > 4096 || height > 4096)
            {
                return null;
            }

            BitmapProperties1 bitmapProps = new(
                new Vortice.DCommon.PixelFormat(
                    Vortice.DXGI.Format.B8G8R8A8_UNorm,
                    Vortice.DCommon.AlphaMode.Premultiplied
                ),
                96.0f,
                96.0f,
                BitmapOptions.Target
            );

            targetBitmap = _resourceManager.D2DContext.CreateBitmap(
                new Vortice.Mathematics.SizeI(width, height),
                bitmapProps
            );

            _resourceManager.D2DContext.Target = targetBitmap;
            _resourceManager.D2DContext.TextAntialiasMode = Vortice
                .Direct2D1
                .TextAntialiasMode
                .Grayscale;
            _resourceManager.D2DContext.BeginDraw();
            _resourceManager.D2DContext.Clear(_clearColor); // 优化：使用预分配的 Color4

            // 计算描边偏移（让文本居中，避免边缘截断）
            float offset = renderItem.Item.HasOutline ? (float)_configState.OutlineSize : 0;

            if (renderItem.Segments is { Count: > 0 } segments)
            {
                // 混合图文弹幕渲染（文字 + 红果表情）
                DrawSegmentedContent(_resourceManager.D2DContext, renderItem, segments, offset);
            }
            else if (renderItem.TextLayout is not null)
            {
                // 🔤 纯文字弹幕渲染（原有极速路径）
                DrawPlainTextContent(_resourceManager.D2DContext, renderItem, offset);
            }

            Result result = _resourceManager.D2DContext.EndDraw(out _, out _);
            if (result.Failure)
            {
                Logger.Log($"CreateTextBitmap EndDraw failed: {result}");
                targetBitmap.Dispose();
                return null;
            }

            return targetBitmap;
        }
        catch (Exception ex)
        {
            Logger.Log($"CreateTextBitmap failed: {ex.Message}");
            targetBitmap?.Dispose();
            return null;
        }
    }

    /// <summary>
    /// 绘制纯文本弹幕内容（描边 + 文本，复用 D2DContext 缓存画刷）.
    /// </summary>
    private void DrawPlainTextContent(
        ID2D1DeviceContext target,
        DanmakuDirectXRenderItem renderItem,
        float offset
    )
    {
        if (renderItem.TextLayout is null)
        {
            return;
        }

        // 绘制描边（复用缓存画刷，使用完全不透明的颜色）
        if (renderItem.Item.HasOutline && _configState.OutlineSize > 0)
        {
            Color outlineColor =
                renderItem.Item.TextColor.R
                    + renderItem.Item.TextColor.G
                    + renderItem.Item.TextColor.B
                < 0x20
                    ? Microsoft.UI.Colors.White
                    : renderItem.Item.OutlineColor;
            outlineColor.A = 255;

            ID2D1SolidColorBrush? outlineBrush = GetOrCreateBrush(outlineColor);
            if (outlineBrush is not null)
            {
                float strokeWidth = (float)_configState.OutlineSize;
                for (int i = 0; i < _outlineOffsets.Length; i++)
                {
                    Vector2 outlineOffset = _outlineOffsets[i] * strokeWidth;
                    _reusableVector2.X = offset + outlineOffset.X;
                    _reusableVector2.Y = offset + outlineOffset.Y;
                    target.DrawTextLayout(
                        _reusableVector2,
                        renderItem.TextLayout,
                        outlineBrush,
                        DrawTextOptions.EnableColorFont
                    );
                }
            }
        }

        // 绘制主文本（复用缓存画刷，使用完全不透明的颜色）
        Color textColor = renderItem.Item.TextColor;
        textColor.A = 255;
        ID2D1SolidColorBrush? textBrush = GetOrCreateBrush(textColor);
        if (textBrush is not null)
        {
            _reusableVector2.X = offset;
            _reusableVector2.Y = offset;
            target.DrawTextLayout(
                _reusableVector2,
                renderItem.TextLayout,
                textBrush,
                DrawTextOptions.EnableColorFont
            );
        }
    }

    /// <summary>
    /// 绘制混合图文弹幕内容（文字 + 红果表情 WebP，复用 D2DContext 缓存画刷）.
    /// </summary>
    private void DrawSegmentedContent(
        ID2D1DeviceContext target,
        DanmakuDirectXRenderItem renderItem,
        List<DanmakuSegment> segments,
        float baseOffset
    )
    {
        Color outlineColor =
            renderItem.Item.TextColor.R + renderItem.Item.TextColor.G + renderItem.Item.TextColor.B
            < 0x20
                ? Microsoft.UI.Colors.White
                : renderItem.Item.OutlineColor;
        outlineColor.A = 255;

        Color textColor = renderItem.Item.TextColor;
        textColor.A = 255;

        ID2D1SolidColorBrush? outlineBrush = GetOrCreateBrush(outlineColor);
        ID2D1SolidColorBrush? textBrush = GetOrCreateBrush(textColor);

        float strokeWidth = (float)_configState.OutlineSize;
        float currentX = baseOffset;
        float totalHeight = renderItem.Height;

        foreach (DanmakuSegment seg in segments)
        {
            if (seg is { Type: DanmakuSegmentType.Text, TextLayout: not null })
            {
                float textY = baseOffset + MathF.Max(0, (totalHeight - seg.Height) / 2f);

                // 绘制文字描边
                if (
                    renderItem.Item.HasOutline
                    && _configState.OutlineSize > 0
                    && outlineBrush is not null
                )
                {
                    for (int i = 0; i < _outlineOffsets.Length; i++)
                    {
                        Vector2 outlineOffset = _outlineOffsets[i] * strokeWidth;
                        _reusableVector2.X = currentX + outlineOffset.X;
                        _reusableVector2.Y = textY + outlineOffset.Y;
                        target.DrawTextLayout(
                            _reusableVector2,
                            seg.TextLayout,
                            outlineBrush,
                            DrawTextOptions.EnableColorFont
                        );
                    }
                }

                // 绘制文字内容
                if (textBrush is not null)
                {
                    _reusableVector2.X = currentX;
                    _reusableVector2.Y = textY;
                    target.DrawTextLayout(
                        _reusableVector2,
                        seg.TextLayout,
                        textBrush,
                        DrawTextOptions.EnableColorFont
                    );
                }

                currentX += seg.Width;
            }
            else if (seg.Type == DanmakuSegmentType.Emoji)
            {
                ID2D1Bitmap1? emojiBmp = _emojiManager?.GetOrCreateEmojiBitmap(seg.Content);
                if (emojiBmp is not null)
                {
                    // 表情垂直居中：高度与汉字保持一致
                    float emojiSize = seg.Height;
                    float emojiY = baseOffset + MathF.Max(0, (totalHeight - emojiSize) / 2f);
                    Vortice.Mathematics.Rect destRect = new(currentX, emojiY, emojiSize, emojiSize);
                    Vortice.Mathematics.Rect srcRect = new(
                        0,
                        0,
                        emojiBmp.PixelSize.Width,
                        emojiBmp.PixelSize.Height
                    );

                    target.DrawBitmap(
                        emojiBmp,
                        destRect,
                        1.0f,
                        BitmapInterpolationMode.Linear,
                        srcRect
                    );
                }

                currentX += seg.Width;
            }
        }
    }

    /// <summary>
    /// GC 优化：生成纹理缓存的键（零分配，使用结构体）.
    /// </summary>
    /// <param name="renderItem">渲染项.</param>
    /// <returns>缓存键结构体.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static TextureCacheKey GetTextureCacheKey(DanmakuDirectXRenderItem renderItem)
    {
        // 零分配：直接构造结构体，不使用 StringBuilder
        return new TextureCacheKey(
            renderItem.Item.Text,
            renderItem.Item.TextColor,
            renderItem.Item.OutlineColor,
            renderItem.FontSize,
            renderItem.Item.HasOutline
        );
    }

    #endregion

    #region 绘制辅助方法

    /// <summary>
    /// 绘制弹幕文本（主入口，优先使用纹理缓存）.
    /// </summary>
    /// <param name="renderItem">要绘制的渲染项.</param>
    /// <param name="x">X 坐标.</param>
    /// <param name="y">Y 坐标.</param>
    private void DrawDanmakuText(DanmakuDirectXRenderItem renderItem, float x, float y)
    {
        if (renderItem.TextLayout is null && renderItem.Segments is null)
        {
            Logger.Log($"TextLayout and Segments are null for: {renderItem.Item.Text}");
            return;
        }

        try
        {
            // 如果禁用纹理缓存，直接绘制
            if (!_enableTextureCache)
            {
                DrawDanmakuTextDirect(renderItem, x, y);
                return;
            }

            // 尝试使用纹理缓存（快速路径）；若因本帧时间预算受限尚未光栅化，直接跳过等待下一帧即可
            TryDrawCachedTexture(renderItem, x, y);
        }
        catch (Exception ex)
        {
            Logger.Log(
                $"DrawDanmakuText error for '{renderItem.Item.Text}' at ({x},{y}): {ex.Message}"
            );

            // 回退到直接绘制（用于错误恢复）
            try
            {
                DrawDanmakuTextDirect(renderItem, x, y);
            }
            catch (Exception fallbackEx)
            {
                Logger.Log($"Fallback drawing failed: {fallbackEx.Message}");
            }
        }
    }

    /// <summary>
    /// 直接绘制弹幕文本（回退方法，仅用于错误恢复）.
    /// </summary>
    /// <param name="renderItem">要绘制的渲染项.</param>
    /// <param name="x">X 坐标.</param>
    /// <param name="y">Y 坐标.</param>
    private void DrawDanmakuTextDirect(DanmakuDirectXRenderItem renderItem, float x, float y)
    {
        Vortice.Mathematics.Rect rect = new(x, y, renderItem.Width, renderItem.Height);

        // Draw border if needed (for debugging)
        if (renderItem.Item.HasBorder || DebugMode)
        {
            ID2D1SolidColorBrush? borderBrush = GetOrCreateBrush(_configState.BorderColor);
            if (borderBrush is not null)
            {
                _resourceManager.D2DContext.DrawRectangle(rect, borderBrush, 2f);
            }
        }

        // 🎨 图文弹幕直接回退绘制
        if (renderItem.Segments is { Count: > 0 } segments)
        {
            Color outlineColor =
                renderItem.Item.TextColor.R
                    + renderItem.Item.TextColor.G
                    + renderItem.Item.TextColor.B
                < 0x20
                    ? Microsoft.UI.Colors.White
                    : renderItem.Item.OutlineColor;

            ID2D1SolidColorBrush? outlineBrush = GetOrCreateBrush(outlineColor);
            ID2D1SolidColorBrush? textBrush = GetOrCreateBrush(renderItem.Item.TextColor);
            float strokeWidth = (float)_configState.OutlineSize;
            float currentX = x;
            float totalHeight = renderItem.Height;

            foreach (DanmakuSegment seg in segments)
            {
                if (seg is { Type: DanmakuSegmentType.Text, TextLayout: not null })
                {
                    float textY = y + MathF.Max(0, (totalHeight - seg.Height) / 2f);
                    if (
                        renderItem.Item.HasOutline
                        && _configState.OutlineSize > 0
                        && outlineBrush is not null
                    )
                    {
                        foreach (Vector2 off in _outlineOffsets)
                        {
                            Vector2 offset = off * strokeWidth;
                            _reusableVector2.X = currentX + offset.X;
                            _reusableVector2.Y = textY + offset.Y;
                            _resourceManager.D2DContext.DrawTextLayout(
                                _reusableVector2,
                                seg.TextLayout,
                                outlineBrush,
                                DrawTextOptions.EnableColorFont
                            );
                        }
                    }

                    if (textBrush is not null)
                    {
                        _reusableVector2.X = currentX;
                        _reusableVector2.Y = textY;
                        _resourceManager.D2DContext.DrawTextLayout(
                            _reusableVector2,
                            seg.TextLayout,
                            textBrush,
                            DrawTextOptions.EnableColorFont
                        );
                    }

                    currentX += seg.Width;
                }
                else if (seg.Type == DanmakuSegmentType.Emoji)
                {
                    ID2D1Bitmap1? emojiBmp = _emojiManager?.GetOrCreateEmojiBitmap(seg.Content);
                    if (emojiBmp is not null)
                    {
                        float emojiSize = seg.Height;
                        float emojiY = y + MathF.Max(0, (totalHeight - emojiSize) / 2f);
                        Vortice.Mathematics.Rect destRect = new(
                            currentX,
                            emojiY,
                            emojiSize,
                            emojiSize
                        );
                        Vortice.Mathematics.Rect srcRect = new(
                            0,
                            0,
                            emojiBmp.PixelSize.Width,
                            emojiBmp.PixelSize.Height
                        );
                        _resourceManager.D2DContext.DrawBitmap(
                            emojiBmp,
                            destRect,
                            1.0f,
                            BitmapInterpolationMode.Linear,
                            srcRect
                        );
                    }

                    currentX += seg.Width;
                }
            }
            return;
        }

        if (renderItem.TextLayout is null)
        {
            return;
        }

        // Draw outline (优化版本 - 4方向，使用预计算偏移)
        if (renderItem.Item.HasOutline && _configState.OutlineSize > 0)
        {
            Color outlineColor =
                renderItem.Item.TextColor.R
                    + renderItem.Item.TextColor.G
                    + renderItem.Item.TextColor.B
                < 0x20
                    ? Microsoft.UI.Colors.White
                    : renderItem.Item.OutlineColor;

            ID2D1SolidColorBrush? outlineBrush = GetOrCreateBrush(outlineColor);
            float strokeWidth = (float)_configState.OutlineSize;

            // 使用预计算的偏移量（优化：重用 Vector2，避免每次分配）
            foreach (Vector2 off in _outlineOffsets)
            {
                Vector2 offset = off * strokeWidth;
                _reusableVector2.X = x + offset.X;
                _reusableVector2.Y = y + offset.Y;
                _resourceManager.D2DContext.DrawTextLayout(
                    _reusableVector2,
                    renderItem.TextLayout,
                    outlineBrush,
                    DrawTextOptions.EnableColorFont
                ); // 启用彩色字体支持
            }
        }

        // Draw main text with color font support (for emoji)
        ID2D1SolidColorBrush? textBrushDirect = GetOrCreateBrush(renderItem.Item.TextColor);
        _reusableVector2.X = x;
        _reusableVector2.Y = y;
        _resourceManager.D2DContext.DrawTextLayout(
            _reusableVector2,
            renderItem.TextLayout,
            textBrushDirect,
            DrawTextOptions.EnableColorFont
        ); // 启用彩色字体支持（关键：显示彩色 Emoji）
    }

    /// <summary>
    /// 尝试使用对象池中的纹理绘制（快速路径）.
    /// </summary>
    /// <param name="renderItem">要绘制的渲染项.</param>
    /// <param name="x">X 坐标.</param>
    /// <param name="y">Y 坐标.</param>
    /// <returns>如果成功使用缓存绘制返回 true，否则返回 false.</returns>
    private bool TryDrawCachedTexture(DanmakuDirectXRenderItem renderItem, float x, float y)
    {
        ID2D1Bitmap1? cachedBitmap = renderItem.CachedBitmap;
        if (cachedBitmap is null)
        {
            TextureCacheKey cacheKey = GetTextureCacheKey(renderItem);
            if (
                !_resourceManager.ObjectPool.TryGetTexture(
                    cacheKey,
                    out cachedBitmap,
                    out _,
                    out _,
                    incrementRef: !renderItem.HasIncrementedCacheRef
                )
            )
            {
                return false;
            }

            renderItem.HasIncrementedCacheRef = true;
            renderItem.CachedBitmap = cachedBitmap;
        }

        if (cachedBitmap is null)
        {
            return false;
        }

        // 计算绘制位置（需要减去描边偏移）
        float offset = renderItem.Item.HasOutline ? (float)_configState.OutlineSize : 0;

        // 计算透明度（Subtitle 模式使用完全不透明）
        float opacity =
            renderItem.Item.Mode == DanmakuMode.Subtitle ? 1.0f : (float)_configState.TextOpacity;

        // 直接传目标矩形绘制，避免频繁修改 D2DContext.Transform 打断 GPU 贴图合批
        Vortice.Mathematics.Size bmpSize = cachedBitmap.Size;
        Vortice.Mathematics.Rect destRect = new(
            x - offset,
            y - offset,
            bmpSize.Width,
            bmpSize.Height
        );
        Vortice.Mathematics.Rect srcRect = new(
            0,
            0,
            cachedBitmap.PixelSize.Width,
            cachedBitmap.PixelSize.Height
        );
        _resourceManager.D2DContext.DrawBitmap(
            cachedBitmap,
            destRect,
            opacity,
            BitmapInterpolationMode.Linear,
            srcRect
        );

        // 仅绘制带有边框标记的弹幕（如用户本人实时发送的弹幕）
        if (renderItem.Item.HasBorder)
        {
            byte borderAlpha = (byte)Math.Clamp(opacity * 220f, 0f, 255f);
            Color borderColor = Color.FromArgb(
                borderAlpha,
                renderItem.Item.TextColor.R,
                renderItem.Item.TextColor.G,
                renderItem.Item.TextColor.B
            );
            ID2D1SolidColorBrush? borderBrush = GetOrCreateBrush(borderColor);
            if (borderBrush is not null)
            {
                float padX = 4f * _scale;
                float radius = 3.5f * _scale;
                float strokeWidth = Math.Max(1.0f, 1.25f * _scale);
                // 垂直方向内缩半个线宽，严格控制在 renderItem.Height 行高内，避免相邻行弹幕边框重叠
                float halfStroke = strokeWidth * 0.5f;
                Vortice.Direct2D1.RoundedRectangle roundedRect = new()
                {
                    Rect = new Vortice.Mathematics.Rect(
                        x - padX,
                        y + halfStroke,
                        Math.Max(1f, renderItem.Width - 8f) + (padX * 2f),
                        Math.Max(1f, renderItem.Height - strokeWidth)
                    ),
                    RadiusX = radius,
                    RadiusY = radius,
                };
                _resourceManager.D2DContext.DrawRoundedRectangle(
                    roundedRect,
                    borderBrush,
                    strokeWidth
                );
            }
        }

        return true;
    }

    /// <summary>
    /// 绘制文本（从对象池获取或创建并缓存）.
    /// </summary>
    /// <param name="renderItem">要绘制的渲染项.</param>
    /// <param name="x">X 坐标.</param>
    /// <param name="y">Y 坐标.</param>
    private void DrawAndCacheTexture(DanmakuDirectXRenderItem renderItem, float x, float y)
    {
        TextureCacheKey cacheKey = GetTextureCacheKey(renderItem);

        // 尝试从对象池获取
        if (
            _resourceManager.ObjectPool.TryGetTexture(
                cacheKey,
                out ID2D1Bitmap1? cachedBitmap,
                out float width,
                out float height
            ) && cachedBitmap is not null
        )
        {
            // 找到了纹理，直接绘制（TryGetTexture 已经增加引用计数）
            DrawBitmapAtPosition(cachedBitmap, renderItem, x, y);
        }
        else
        {
            // 帧预算控制：限制单帧离屏光栅化数量，超出部分顺延至下一帧（8-16ms 后），防止单帧耗时飙升
            if (_frameRasterizationCount >= MaxRasterizationsPerFrame)
            {
                return;
            }

            _frameRasterizationCount++;

            // 纹理不存在，创建并缓存到对象池
            ID2D1Bitmap1? newBitmap = CreateTextBitmap(renderItem);
            if (newBitmap is not null)
            {
                // 添加到对象池（PreRenderTexture 会将 RefCount 初始化为 1）
                _resourceManager.ObjectPool.PreRenderTexture(
                    cacheKey,
                    newBitmap,
                    renderItem.Width,
                    renderItem.Height
                );

                // 绘制
                DrawBitmapAtPosition(newBitmap, renderItem, x, y);
            }
            else
            {
                // 创建失败，忽略
#if DEBUG
                Logger.Log($"CreateTextBitmap failed for '{renderItem.Item.Text}', ignore it");
#endif
                // DrawDanmakuTextDirect(renderItem, x, y);
            }
        }
    }

    /// <summary>
    /// 在指定位置绘制位图（提取的公共方法）.
    /// </summary>
    private void DrawBitmapAtPosition(
        ID2D1Bitmap1 bitmap,
        DanmakuDirectXRenderItem renderItem,
        float x,
        float y
    )
    {
        if (renderItem.Item is null)
        {
            return;
        }

        // 保存当前变换矩阵
        Matrix3x2 prevTransform = _resourceManager.D2DContext.Transform;

        // 计算绘制位置（需要减去描边偏移）
        float offset = renderItem.Item.HasOutline ? (float)_configState.OutlineSize : 0;

        // 设置到目标位置（优化：重用 Matrix3x2）
        _reusableMatrix.M11 = 1;
        _reusableMatrix.M12 = 0;
        _reusableMatrix.M21 = 0;
        _reusableMatrix.M22 = 1;
        _reusableMatrix.M31 = x - offset;
        _reusableMatrix.M32 = y - offset;
        _resourceManager.D2DContext.Transform = _reusableMatrix * prevTransform;

        // 计算透明度（Subtitle 模式使用完全不透明）
        float opacity =
            renderItem.Item.Mode == DanmakuMode.Subtitle ? 1.0f : (float)_configState.TextOpacity;

        // 绘制位图（应用真正的透明度！）
        _resourceManager.D2DContext.DrawBitmap(bitmap, opacity, InterpolationMode.Linear);

        // 恢复变换矩阵
        _resourceManager.D2DContext.Transform = prevTransform;
    }

    #endregion

    #region 其他辅助方法

    /// <summary>
    /// 根据弹幕宽度调整滚动速度.
    /// </summary>
    /// <param name="rollingSpeed">基础滚动速度.</param>
    /// <param name="width">弹幕宽度.</param>
    /// <returns>调整后的滚动速度.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float AdjustRollingSpeedByWidth(float rollingSpeed, float width)
    {
        return rollingSpeed * (Math.Min(width * 0.0015f, 0.2f) + 1f);
    }

    #endregion
}
