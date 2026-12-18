using Danmaku.Core.Enums;
using Danmaku.Core.Models;
using Microsoft.UI.Xaml.Controls;
using SharpGen.Runtime;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Danmaku.Core;

internal sealed partial class DanmakuDirectXRender : IDisposable
{
    internal DanmakuDirectXRender(
        SwapChainPanel swapChainPanel,
        DanmakuConfiguration? initialConfig = null
    )
    {
        _swapChainPanel = swapChainPanel ?? throw new ArgumentNullException(nameof(swapChainPanel));
        _scale = (float)(swapChainPanel.XamlRoot?.RasterizationScale ?? 1.0);
        _dpi = 96.0f * _scale; // 超采样 DPI

        // 逻辑像素尺寸
        CanvasWidth = (float)_swapChainPanel.ActualWidth * _scale;
        CanvasHeight = (float)_swapChainPanel.ActualHeight * _scale;

        // 初始化配置状态（使用传入的配置或默认配置）
        DanmakuConfiguration config = initialConfig ?? DanmakuConfiguration.CreateDefault();
        _configState = DanmakuConfigurationState.FromConfiguration(config);
        // 确保滚动速度使用正确的 scale
        if (config.RollingSpeedBase.HasValue)
        {
            _configState.RollingSpeed = (float)(config.RollingSpeedBase.Value * 0.02f * _scale);
        }

        // 优化 #5：纹理缓存 + 自动清理
        // 策略：弹幕在屏幕上时使用缓存，消失后立即释放
        // 优点：保留性能优势，同时避免内存累积
        _enableTextureCache = true;

        // 初始化 DirectX 资源管理器
        _resourceManager = new DirectXResourceManager(_swapChainPanel, _scale);

        // 订阅资源管理器事件
        _resourceManager.ScaleChanged += OnResourceManagerScaleChanged;
        _resourceManager.SizeChanged += OnResourceManagerSizeChanged;

        // 初始化红果表情管理器
        _emojiManager = new DanmakuEmojiManager(_resourceManager);

        float topMarginPx = DanmakuTopMargin * _scale;
        float bottomMarginPx = DanmakuBottomMargin * _scale;
        uint usableHeight = (uint)Math.Max(0, CanvasHeight - (topMarginPx + bottomMarginPx));

        const uint layerCount = DanmakuDefaultLayerDef.DefaultLayerCount;
        _renderLayerList = new RenderLayer[layerCount];
        for (uint i = 0; i < layerCount; i++)
        {
            _renderLayerList[i] = new RenderLayer(i, i == DanmakuDefaultLayerDef.SubtitleLayerId);
            if (usableHeight >= 1)
            {
                _renderLayerList[i]
                    .UpdateYSlotManagerLength(usableHeight, _configState.RollingAreaRatio);
            }
        }

        // GC 优化：预分配快照数组，避免每帧 ToArray()
        _renderSnapshots = new DanmakuDirectXRenderItem[layerCount][];
        _snapshotCounts = new int[layerCount];
        for (int i = 0; i < layerCount; i++)
        {
            _renderSnapshots[i] = new DanmakuDirectXRenderItem[128]; // 初始容量
        }

        // 独立自主渲染架构：
        // 策略：GameLoopThread 在高优先级独立工作线程自主循环，以 DXGI 硬件垂直同步 (VSync) 直接驱动，完全脱离 UI 线程
        // 优点：
        // - 100% 跑满显示器物理刷新率（60Hz/120Hz/144Hz/240Hz）
        // - 彻底消除 WinUI 3 UI 消息泵抖动与跨线程调度丢帧
        // - 低通滤波平滑步长，消除弹幕位移微抖动
        _frameStopwatch.Start();

        // 创建独立渲染循环线程
        _gameLoopThread = new GameLoopThread(RenderFrame);
    }

    /// <summary>
    /// 更新弹幕配置.
    /// </summary>
    /// <param name="config">新的配置（只有非空值会被应用）.</param>
    internal void UpdateConfiguration(DanmakuConfiguration config)
    {
        if (config is null)
        {
            return;
        }

        // 应用配置，传入回调用于更新 Y 轴槽管理器
        _configState.ApplyConfiguration(config, _scale, rollingAreaRatio =>
        {
            // 当滚动区域比例变化时，更新所有层的 Y 轴槽管理器
            if (_renderLayerList is not null)
            {
                float topMarginPx = DanmakuTopMargin * _scale;
                float bottomMarginPx = DanmakuBottomMargin * _scale;
                uint usableHeight = (uint)
                    Math.Max(0, CanvasHeight - (topMarginPx + bottomMarginPx));

                foreach (RenderLayer layer in _renderLayerList)
                {
                    layer.UpdateYSlotManagerLength(usableHeight, rollingAreaRatio);
                }
            }
        });
    }

    private void OnResourceManagerScaleChanged(object? sender, float scale)
    {
        _scale = scale;
        _dpi = 96.0f * _scale;
        CanvasWidth = _resourceManager.CanvasWidth;
        CanvasHeight = _resourceManager.CanvasHeight;
    }

    private void OnResourceManagerSizeChanged(object? sender, (double Width, double Height) size)
    {
        if (_renderLayerList is null)
        {
            return;
        }

        CanvasWidth = _resourceManager.CanvasWidth;
        CanvasHeight = _resourceManager.CanvasHeight;

        float topMarginPx = DanmakuTopMargin * _scale;
        float bottomMarginPx = DanmakuBottomMargin * _scale;
        uint usableHeight = (uint)Math.Max(0, CanvasHeight - (topMarginPx + bottomMarginPx));

        foreach (RenderLayer layer in _renderLayerList)
        {
            layer.UpdateYSlotManagerLength(usableHeight, _configState.RollingAreaRatio);
        }

        // 若当前处于切集冻结状态，尺寸变化后重新居中绘制冻结帧
        if (_frozenBitmap is not null)
        {
            DrawFrozenFrameInternal();
        }

        // 尺寸变化后，重置上一帧时间戳，并唤醒独立渲染线程重绘
        _lastFrameTime = _frameStopwatch.Elapsed;
        _hasClearedScreen = false;
        _gameLoopThread?.Wake();
    }

    internal void RenderDanmakuItem(uint layerId, DanmakuItem danmakuItem)
    {
        if (_resourceManager.D2DContext is null || _isStopped || CanvasWidth <= 0)
        {
            return;
        }

        if (layerId >= _renderLayerList.Length)
        {
            throw new ArgumentOutOfRangeException(
                nameof(layerId),
                $"Max layer count: {_renderLayerList.Length}"
            );
        }

        DanmakuYSlotManager ySlotManager = _renderLayerList[layerId].YSlotManager;

        // 对象池优化：从对象池租用 RenderItem
        DanmakuDirectXRenderItem? renderItem = null;
        IDWriteTextLayout? textLayout = null;
        bool addedToRenderList = false;

        try
        {
            renderItem = _resourceManager.ObjectPool.RentRenderItem(danmakuItem);

            if (renderItem.Item.Mode == DanmakuMode.Unknown)
            {
                return;
            }

            if (
                _configState is { AutoControlDensity: false, RollingDensity: > 0 }
                && renderItem.Item.Mode == DanmakuMode.Rolling
                && _renderLayerList[layerId].RenderList.Count >= _configState.RollingDensity
            )
            {
                return;
            }

            // Create text format - 使用缓存
            bool isBold = renderItem.Item.IsBold ?? _configState.IsTextBold;
            // Adjust font size
            float fontSize = (float)(renderItem.FontSize * _scale * _configState.FontSizeScale);

            string fontFamily = string.IsNullOrWhiteSpace(renderItem.Item.FontFamilyName)
                ? _configState.FontFamilyName
                : renderItem.Item.FontFamilyName;
            IDWriteTextFormat textFormat = GetOrCreateTextFormat(fontFamily, fontSize, isBold);

            // 红果表情解析：如果包含 [表情名]，拆分为混合图文分段
            if (DanmakuEmojiManager.HasEmojiPattern(renderItem.Item.Text))
            {
                List<DanmakuSegment>? segments = _emojiManager.ParseSegments(
                    renderItem.Item.Text,
                    textFormat,
                    fontSize,
                    CanvasWidth - 24f,
                    CanvasHeight
                );

                if (segments is not null && segments.Count > 0)
                {
                    renderItem.Segments = segments;
                    float totalW = 0f;
                    float maxH = 0f;
                    foreach (DanmakuSegment segment in segments)
                    {
                        totalW += segment.Width;
                        if (segment.Height > maxH)
                        {
                            maxH = segment.Height;
                        }
                    }
                    renderItem.Width = totalW + 8f;
                    renderItem.Height = maxH;
                }
            }

            // 纯文字弹幕：走标准的单个 TextLayout
            if (renderItem.Segments is null)
            {
                textLayout = _resourceManager.DWriteFactory.CreateTextLayout(
                    renderItem.Item.Text,
                    textFormat,
                    CanvasWidth - 24f,
                    CanvasHeight
                );

                TextMetrics textMetrics = textLayout.Metrics;
                renderItem.Width = textMetrics.Width + 8f;
                renderItem.Height = textMetrics.Height;
                renderItem.TextLayout = textLayout;
                textLayout = null; // 所有权转移到 renderItem
            }

            if (renderItem.Item.HasOutline)
            {
                renderItem.Height += renderItem.Item.OutlineSize;
            }

            if (renderItem.Width <= 0 || renderItem.Height <= 0)
            {
                return;
            }

            if (
                _maxDanmakuSize > 0
                && (renderItem.Width >= _maxDanmakuSize || renderItem.Height >= _maxDanmakuSize)
            )
            {
                return;
            }

            renderItem.TextFormat = textFormat;

            // 计算初始位置
            switch (renderItem.Item.Mode)
            {
                case DanmakuMode.Rolling:
                    renderItem.NeedToReleaseYSlot = ySlotManager.GetY(
                        renderItem.Id,
                        (uint)renderItem.Height,
                        out uint yRolling
                    );
                    renderItem.X = CanvasWidth;
                    renderItem.StartY = yRolling;
                    break;
                case DanmakuMode.Bottom:
                    renderItem.NeedToReleaseYSlot = ySlotManager.GetY(
                        renderItem.Id,
                        (uint)renderItem.Height,
                        out uint yBottom
                    );
                    renderItem.X = (CanvasWidth - renderItem.Width) / 2;
                    renderItem.StartY = yBottom;
                    break;
                case DanmakuMode.Top:
                    renderItem.NeedToReleaseYSlot = ySlotManager.GetY(
                        renderItem.Id,
                        (uint)renderItem.Height,
                        out uint yTop
                    );
                    renderItem.X = (CanvasWidth - renderItem.Width) / 2;
                    renderItem.StartY = yTop;
                    break;
                case DanmakuMode.ReverseRolling:
                    renderItem.NeedToReleaseYSlot = ySlotManager.GetY(
                        renderItem.Id,
                        (uint)renderItem.Height,
                        out uint yReverse
                    );
                    renderItem.X = -renderItem.Width;
                    renderItem.StartY = yReverse;
                    break;
                default:
                    renderItem.X = CanvasWidth;
                    renderItem.StartY = 0;
                    break;
            }

            if (
                _configState.AutoControlDensity
                && renderItem.Item.AllowDensityControl
                && !renderItem.NeedToReleaseYSlot
            )
            {
                return;
            }

            lock (_renderLayerList[layerId].RenderList)
            {
                _renderLayerList[layerId].RenderList.Add(renderItem);
                addedToRenderList = true; // 标记已添加
            }

            // 唤醒独立渲染线程
            _hasClearedScreen = false;
            _gameLoopThread?.Wake();
        }
        catch (Exception ex)
        {
            Logger.Log($"Error rendering danmaku: {ex.Message}");
        }
        finally
        {
            // 🔧 确保资源清理
            // 如果 textLayout 还没有转移给 renderItem，需要 Dispose
            textLayout?.Dispose();

            // 如果 renderItem 没有添加到渲染列表，需要归还
            if (renderItem is not null && !addedToRenderList)
            {
                _resourceManager.ObjectPool.ReturnRenderItem(renderItem);
            }
        }
    }

    private void UpdateDanmaku(TimeSpan elapsedTime, TimeSpan totalTime)
    {
        float elapsedMs = (float)elapsedTime.TotalMilliseconds;

        // 如果启用并行更新且弹幕数量较多，使用并行处理
        if (_configState.EnableParallelUpdate)
        {
            // 并行处理每一层
            Parallel.For(0, _renderLayerList.Length, layerId =>
                UpdateLayerDanmaku((uint)layerId, elapsedMs, totalTime)
            );
        }
        else
        {
            // 顺序处理（默认）
            for (uint layerId = 0; layerId < _renderLayerList.Length; layerId++)
            {
                UpdateLayerDanmaku(layerId, elapsedMs, totalTime);
            }
        }
    }

    /// <summary>
    /// 更新单个层的弹幕（线程安全）
    /// </summary>
    private void UpdateLayerDanmaku(uint layerId, float elapsedMs, TimeSpan totalTime)
    {
        // 关键修复：在更新前检查停止标志，避免在 UI 事件期间继续处理
        if (_isStopped)
        {
            return;
        }

        DanmakuYSlotManager ySlotManager = _renderLayerList[layerId].YSlotManager;
        List<DanmakuDirectXRenderItem> renderList = _renderLayerList[layerId].RenderList;

        lock (renderList)
        {
            for (int i = renderList.Count - 1; i >= 0; i--)
            {
                // 每次迭代都检查停止标志
                if (_isStopped)
                {
                    return;
                }

                DanmakuDirectXRenderItem renderItem = renderList[i];
                if (!renderItem.IsFirstRenderTimeSet)
                {
                    renderItem.FirstRenderTime = totalTime;
                    renderItem.IsFirstRenderTimeSet = true;
                }

                float durationMs = (float)
                    (totalTime - renderItem.FirstRenderTime).TotalMilliseconds;
                bool removeItem = false;

                switch (renderItem.Item.Mode)
                {
                    case DanmakuMode.Rolling:
                        if (!_isPaused)
                        {
                            renderItem.X -=
                                elapsedMs
                                * AdjustRollingSpeedByWidth(
                                    _configState.RollingSpeed,
                                    renderItem.Width
                                );
                        }
                        if (
                            renderItem.NeedToReleaseYSlot
                            && renderItem.X < CanvasWidth - renderItem.Width - 48
                        )
                        {
                            ySlotManager.ReleaseYSlot(renderItem.Id, (uint)renderItem.StartY);
                            renderItem.NeedToReleaseYSlot = false;
                        }
                        if (renderItem.X < (-renderItem.Width * 1.2))
                        {
                            removeItem = true;
                        }
                        break;

                    case DanmakuMode.Bottom:
                    case DanmakuMode.Top:
                        renderItem.X = (CanvasWidth - renderItem.Width) / 2;
                        float maxDurationMs =
                            renderItem.Item.DurationMs > 0
                                ? renderItem.Item.DurationMs
                                : DefaultBottomAndTopDurationMs;
                        if (durationMs > maxDurationMs)
                        {
                            removeItem = true;
                            if (renderItem.NeedToReleaseYSlot)
                            {
                                ySlotManager.ReleaseYSlot(renderItem.Id, (uint)renderItem.StartY);
                            }
                        }
                        break;

                    case DanmakuMode.ReverseRolling:
                        if (!_isPaused)
                        {
                            renderItem.X +=
                                elapsedMs
                                * AdjustRollingSpeedByWidth(
                                    _configState.RollingSpeed,
                                    renderItem.Width
                                );
                        }
                        if (renderItem is { NeedToReleaseYSlot: true, X: > 48f })
                        {
                            ySlotManager.ReleaseYSlot(renderItem.Id, (uint)renderItem.StartY);
                            renderItem.NeedToReleaseYSlot = false;
                        }
                        if (renderItem.X >= CanvasWidth)
                        {
                            removeItem = true;
                        }
                        break;
                }

                if (removeItem)
                {
                    // 对象池优化：归还 RenderItem 到对象池（仅当持有纹理引用时才递减引用计数）
                    renderItem.CachedBitmap = null;
                    if (renderItem.HasIncrementedCacheRef)
                    {
                        TextureCacheKey key = GetTextureCacheKey(renderItem);
                        _resourceManager.ObjectPool.MarkTextureUnused(key);
                        renderItem.HasIncrementedCacheRef = false;
                    }
                    _resourceManager.ObjectPool.ReturnRenderItem(renderItem);

                    renderList.RemoveAt(i);
                }
            }
        }
    }

    private void RenderDanmaku()
    {
        // 关键修复：在渲染前再次检查状态，防止在 UI 事件处理期间访问资源
        if (
            _resourceManager.D2DContext is null
            || CanvasWidth <= 0
            || CanvasHeight <= 0
            || _isStopped
        )
        {
            return;
        }

        try
        {
            _frameRasterizationCount = 0;

            // 1. 先拷贝各层当前帧快照，再在主 BeginDraw 前预光栅化缺失纹理（避免 CompatibleRenderTarget 分配）
            for (uint layerId = 0; layerId < _renderLayerList.Length; layerId++)
            {
                _snapshotCounts[layerId] = 0;
                if (!_renderLayerList[layerId].IsEnabled)
                {
                    continue;
                }

                List<DanmakuDirectXRenderItem> renderList = _renderLayerList[layerId].RenderList;
                if (renderList.Count == 0)
                {
                    continue;
                }

                int count;
                lock (renderList)
                {
                    count = renderList.Count;
                    if (_renderSnapshots[layerId].Length < count)
                    {
                        _renderSnapshots[layerId] = new DanmakuDirectXRenderItem[count * 2];
                    }

                    renderList.CopyTo(_renderSnapshots[layerId], 0);
                }

                _snapshotCounts[layerId] = count;
            }

            if (_enableTextureCache)
            {
                PreRasterizeMissingTextures();
            }

            _resourceManager.D2DContext.BeginDraw();
            _resourceManager.D2DContext.Clear(_clearColor); // 优化：使用预分配的 Color4

            int totalCount = 0;

            for (uint layerId = 0; layerId < _renderLayerList.Length; layerId++)
            {
                int count = _snapshotCounts[layerId];
                if (count == 0)
                {
                    continue;
                }

                // 无锁渲染快照（不阻塞更新线程）
                for (int i = 0; i < count; i++)
                {
                    DanmakuDirectXRenderItem renderItem = _renderSnapshots[layerId][i];

                    if (_isStopped || !renderItem.IsFirstRenderTimeSet)
                    {
                        continue;
                    }

                    totalCount++;

                    float topMarginPx = DanmakuTopMargin * _scale;
                    float bottomMarginPx = DanmakuBottomMargin * _scale;

                    float x = renderItem.X;
                    float y = renderItem.Item.Mode switch
                    {
                        DanmakuMode.Rolling or DanmakuMode.ReverseRolling => topMarginPx
                            + renderItem.StartY,
                        DanmakuMode.Bottom => Math.Max(
                            (
                                _configState.NoOverlapSubtitle
                                    ? Math.Max(CanvasHeight - (100f * _scale), CanvasHeight * 0.8f)
                                    : CanvasHeight
                            )
                                - bottomMarginPx
                                - renderItem.Height
                                - renderItem.StartY,
                            topMarginPx
                        ),
                        DanmakuMode.Top => topMarginPx + renderItem.StartY,
                        _ => topMarginPx,
                    };

                    // Draw danmaku
                    DrawDanmakuText(renderItem, x, y);
                }
            }

            // Debug info (仅在需要时)
            if (DebugMode)
            {
                RenderDebugInfo(totalCount);
            }

            Result result = _resourceManager.D2DContext.EndDraw(out _, out _);
            if (result.Failure)
            {
                Logger.Log($"EndDraw failed: {result}");
                // Device might be lost, try to recover on next frame
                if (
                    _resourceManager.D3DDevice is not null
                    && _resourceManager.D3DDevice.DeviceRemovedReason.Failure
                )
                {
                    Logger.Log($"Device lost: {_resourceManager.D3DDevice.DeviceRemovedReason}");
                }
            }
        }
        catch (Exception ex)
        {
            Logger.Log($"RenderDanmaku error: {ex.Message}");
        }
    }

    internal void SetLayerRenderState(uint layerId, bool render)
    {
        if (_renderLayerList is not null && layerId < _renderLayerList.Length)
        {
            _renderLayerList[layerId].IsEnabled = render;
        }
    }

    internal void ClearLayer(uint layerId)
    {
        if (_renderLayerList is not null && layerId < _renderLayerList.Length)
        {
            _renderLayerList[layerId].Clear(_resourceManager.ObjectPool);
        }
    }

    internal void Clear()
    {
        if (_renderLayerList is null)
        {
            return;
        }

        foreach (RenderLayer layer in _renderLayerList)
        {
            layer.Clear(_resourceManager.ObjectPool);
        }

        // 如果存在切集冻结帧，维持冻结帧呈现（防止闪黑）；否则清透明透出底层视频
        if (_frozenBitmap is not null)
        {
            DrawFrozenFrameInternal();
        }
        else
        {
            ForceClearAndPresent(opaqueBlack: false);
        }
        _hasClearedScreen = true;
    }

    /// <summary>
    /// 设置并立即呈现切集冻结帧（用于防闪黑过渡）.
    /// </summary>
    internal void SetFrozenFrame(byte[] pixels, int width, int height)
    {
        if (pixels is null || width <= 0 || height <= 0)
        {
            return;
        }

        lock (_resourceManager.RenderLock)
        {
            if (_resourceManager.D2DContext is null || _resourceManager.SwapChain is null)
            {
                return;
            }

            try
            {
                _frozenBitmap?.Dispose();
                _frozenBitmap = null;

                BitmapProperties1 properties = new(
                    new Vortice.DCommon.PixelFormat(
                        Format.B8G8R8A8_UNorm,
                        Vortice.DCommon.AlphaMode.Premultiplied
                    ),
                    96.0f,
                    96.0f,
                    BitmapOptions.None
                );

                fixed (byte* pData = pixels)
                {
                    _frozenBitmap = _resourceManager.D2DContext.CreateBitmap(
                        new SizeI(width, height),
                        (nint)pData,
                        (uint)(width * 4),
                        properties
                    );
                }

                DrawFrozenFrameInternal();
            }
            catch (Exception ex)
            {
                Logger.Log($"SetFrozenFrame failed: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// 在 SwapChainPanel 上居中绘制冻结帧并呈现双缓冲.
    /// </summary>
    private void DrawFrozenFrameInternal()
    {
        if (
            _frozenBitmap is null
            || _resourceManager.D2DContext is null
            || _resourceManager.SwapChain is null
        )
        {
            return;
        }

        if (CanvasWidth <= 0 || CanvasHeight <= 0)
        {
            return;
        }

        try
        {
            float bmpW = _frozenBitmap.PixelSize.Width;
            float bmpH = _frozenBitmap.PixelSize.Height;
            if (bmpW <= 0 || bmpH <= 0)
            {
                return;
            }

            float scale = Math.Min(CanvasWidth / bmpW, CanvasHeight / bmpH);
            float destW = bmpW * scale;
            float destH = bmpH * scale;
            float destX = (CanvasWidth - destW) / 2.0f;
            float destY = (CanvasHeight - destH) / 2.0f;

            Rect destRect = new(destX, destY, destW, destH);
            Rect srcRect = new(0, 0, bmpW, bmpH);

            for (int i = 0; i < 2; i++)
            {
                _resourceManager.D2DContext.BeginDraw();
                _resourceManager.D2DContext.Clear(_blackColor);
                _resourceManager.D2DContext.DrawBitmap(
                    _frozenBitmap,
                    destRect,
                    1.0f,
                    BitmapInterpolationMode.Linear,
                    srcRect
                );
                _resourceManager.D2DContext.EndDraw(out _, out _);
                _resourceManager.SwapChain.Present(0, PresentFlags.None);
            }
        }
        catch (Exception ex)
        {
            Logger.Log($"DrawFrozenFrameInternal error: {ex.Message}");
        }
    }

    /// <summary>
    /// 强制以硬件方式将双缓冲完全清空并立即呈现.
    /// </summary>
    /// <param name="opaqueBlack">是否使用纯黑色填充（切集/无视频时为 true，透出视频时为 false）.</param>
    internal void ForceClearAndPresent(bool opaqueBlack = false)
    {
        lock (_resourceManager.RenderLock)
        {
            if (
                _resourceManager.D2DContext is null
                || _resourceManager.SwapChain is null
                || CanvasWidth <= 0
                || CanvasHeight <= 0
            )
            {
                return;
            }

            try
            {
                Color4 targetColor = opaqueBlack ? _blackColor : _clearColor;
                for (int i = 0; i < 2; i++)
                {
                    _resourceManager.D2DContext.BeginDraw();
                    _resourceManager.D2DContext.Clear(targetColor);
                    _resourceManager.D2DContext.EndDraw(out _, out _);
                    _resourceManager.SwapChain.Present(0, PresentFlags.None);
                }
            }
            catch (Exception ex)
            {
                Logger.Log($"ForceClearAndPresent error: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// 立即释放切集冻结帧并将渲染层清透，使底层视频立刻展现.
    /// </summary>
    internal void ClearFrozenFrame()
    {
        bool hadFrozenFrame;
        lock (_resourceManager.RenderLock)
        {
            hadFrozenFrame = _frozenBitmap is not null;
            _frozenBitmap?.Dispose();
            _frozenBitmap = null;
        }

        if (hadFrozenFrame)
        {
            _hasClearedScreen = false;
            ForceClearAndPresent(opaqueBlack: false);
        }
    }

    internal void Start()
    {
        _isStopped = false;
        _isPaused = false;
        _lastFrameTime = _frameStopwatch.Elapsed;
        _frameStopwatch.Start();

        bool hadFrozenFrame;
        lock (_resourceManager.RenderLock)
        {
            // 释放切集冻结帧
            hadFrozenFrame = _frozenBitmap is not null;
            _frozenBitmap?.Dispose();
            _frozenBitmap = null;
        }

        // 仅当存在切集冻结帧时才在 UI 线程立即清屏透出底层视频，避免普通 Resume() 抢锁清屏造成卡顿
        if (hadFrozenFrame)
        {
            _hasClearedScreen = false;
            ForceClearAndPresent(opaqueBlack: false);
        }

        if (_gameLoopThread is not null)
        {
            _gameLoopThread.IsPaused = false;
            _gameLoopThread.Wake();
        }
    }

    internal void Pause()
    {
        _isPaused = true;
        _gameLoopThread?.IsPaused = true;
        _frameStopwatch.Stop();
    }

    internal void Stop()
    {
        _isStopped = true;
        _isPaused = true;

        _gameLoopThread?.IsPaused = true;

        Clear();
    }

    public void Dispose()
    {
        // 关键修复：先停止渲染循环，避免在 Dispose 期间继续访问资源
        // 1. 立即停止渲染（设置标志位）
        _isStopped = true;
        _isPaused = true;

        // 2. 停止游戏循环线程并等待安全退出
        _gameLoopThread?.Dispose();
        _gameLoopThread = null;

        // 3. 清理弹幕列表
        Clear();

        // 4. 清理切集冻结帧
        lock (_resourceManager.RenderLock)
        {
            _frozenBitmap?.Dispose();
            _frozenBitmap = null;
        }

        // 6. 清理事件订阅
        if (_resourceManager is not null)
        {
            _resourceManager.ScaleChanged -= OnResourceManagerScaleChanged;
            _resourceManager.SizeChanged -= OnResourceManagerSizeChanged;
        }

        // 7. 清理 SwapChainPanel 引用（避免循环引用）
        if (_swapChainPanel is not null)
        {
            _swapChainPanel = null;
        }

        // 8. 清理缓存的描边画刷
        _cachedOutlineBrush?.Dispose();
        _cachedOutlineBrush = null;

        // 9. 清理调试渲染器与表情管理器
        _debugRenderer?.Dispose();
        _debugRenderer = null;
        _emojiManager?.Dispose();

        // 10. 最后释放资源管理器（包含 DirectX 资源）
        _resourceManager?.Dispose();
    }

    private void RenderDebugInfo(int totalCount)
    {
        if (CanvasWidth == 0 || _resourceManager is null)
        {
            return;
        }

        _debugRenderer ??= new DebugRenderer(
            _resourceManager.D2DContext,
            _resourceManager.DWriteFactory
        );
        DebugInfo debugInfo = new()
        {
            BufferWidth = (int)CanvasWidth,
            BufferHeight = (int)CanvasHeight,
            LogicalWidth = _resourceManager.LogicalWidth,
            LogicalHeight = _resourceManager.LogicalHeight,
            ScaleX = _scale,
            ScaleY = _scale,
            DanmakuCount = totalCount,
            RunningTime = _lastFrameTime, // 这里可以从外部传入总时间
            FrameRate = _currentFrameRate,
        };

        _debugRenderer.RenderDebugInfo(debugInfo, _scale);
    }

    /// <summary>
    /// 更新性能统计
    /// </summary>
    private void UpdatePerformanceStats(TimeSpan elapsedTime)
    {
        // 使用传入的精确帧间隔时间计算帧率
        if (elapsedTime.TotalSeconds > 0)
        {
            // 计算当前帧率（使用指数移动平均平滑处理）
            double currentFps = 1.0 / elapsedTime.TotalSeconds;
            _currentFrameRate = _currentFrameRate * 0.9 + currentFps * 0.1;
        }
    }

    /// <summary>
    /// 获取当前所有层的活跃弹幕总数.
    /// </summary>
    private int GetActiveDanmakuCount()
    {
        if (_renderLayerList is null)
        {
            return 0;
        }

        int count = 0;
        foreach (RenderLayer layer in _renderLayerList)
        {
            count += layer.RenderList.Count;
        }

        return count;
    }

    #region 独立自主渲染循环实现

    /// <summary>
    /// 渲染帧的主方法（在专用高优先级渲染线程循环调用）.
    /// </summary>
    private void RenderFrame()
    {
        if (_isPaused || _isStopped)
        {
            return;
        }

        try
        {
            lock (_resourceManager.RenderLock)
            {
                if (
                    _isPaused
                    || _isStopped
                    || _resourceManager.D2DContext is null
                    || _resourceManager.SwapChain is null
                )
                {
                    return;
                }

                int activeCount = GetActiveDanmakuCount();
                if (activeCount == 0)
                {
                    if (_hasClearedScreen)
                    {
                        // 屏幕已清空，且当前无弹幕：重置上一帧时间戳，进入节能等待
                        _lastFrameTime = _frameStopwatch.Elapsed;
                        _gameLoopThread?.WaitForWork(40);
                        return;
                    }
                }

                TimeSpan currentTime = _frameStopwatch.Elapsed;
                TimeSpan rawElapsedTime = currentTime - _lastFrameTime;
                _lastFrameTime = currentTime;

                float rawMs = (float)rawElapsedTime.TotalMilliseconds;
                float effectiveMs = ResolveQuantizedFrameStep(rawMs);

                TimeSpan effectiveElapsedTime = TimeSpan.FromMilliseconds(effectiveMs);
                _totalTime += effectiveElapsedTime;

                // 更新性能统计
                UpdatePerformanceStats(rawElapsedTime);

                if (activeCount > 0)
                {
                    _hasClearedScreen = false;
                    // 更新弹幕位置（使用真实时间步长，保证恒定物理速度）
                    UpdateDanmaku(effectiveElapsedTime, _totalTime);
                }
                else
                {
                    // 标记当前帧为清屏帧
                    _hasClearedScreen = true;
                    if (_frozenBitmap is not null)
                    {
                        DrawFrozenFrameInternal();
                        return;
                    }
                }

                // 渲染弹幕
                RenderDanmaku();

                // 硬件垂直同步呈现：Present(1, PresentFlags.None)
                // 1. 由显卡/DWM 硬件垂直同步驱动，精准匹配显示器物理刷新率（60Hz/120Hz/144Hz/240Hz）
                // 2. 在后台独立高优先级线程阻塞等待硬件 V-Blank，完全避开 WinUI 3 UI 消息循环抖动
                Result? presentResult = _resourceManager.SwapChain?.Present(1, PresentFlags.None);
                if (presentResult is { Failure: true })
                {
                    Logger.Log($"Present failed: {presentResult.Value}");
                }

                // 防止窗口遮挡或极少情况下 Present 立即返回导致紧密忙等
                if (rawMs < 1.0f)
                {
                    Thread.Sleep(1);
                }
            }
        }
        catch (Exception ex)
        {
            Logger.Log($"Render error: {ex.Message}");
        }
    }

    /// <summary>
    /// 将帧间隔量化到稳定的 V-Blank 周期，消除 Present(1) 返回时间微抖动导致的文本晃动，同时在跨帧/切屏时精确追齐时间.
    /// </summary>
    private float ResolveQuantizedFrameStep(float rawMs)
    {
        if (rawMs <= 0.0f)
        {
            return 0.0f;
        }

        if (rawMs > 200.0f)
        {
            _vsyncMismatchStreak = 0;
            return 200.0f;
        }

        // 正常单 V-Blank 区间（±35% 容差，覆盖 60/120/144/240Hz 的 Present 返回微抖动）
        if (rawMs >= _vsyncPeriodMs * 0.65f && rawMs <= _vsyncPeriodMs * 1.35f)
        {
            _vsyncMismatchStreak = 0;
            _vsyncPeriodMs = (_vsyncPeriodMs * 0.95f) + (rawMs * 0.05f);
            return _vsyncPeriodMs;
        }

        // 若连续 5 帧稳定在另一单帧周期（如切到高刷/低刷显示器或 VRR 稳定切换），重新锁定 V-Blank 周期
        if (rawMs >= 3.0f && rawMs <= 35.0f)
        {
            _vsyncMismatchStreak++;
            if (_vsyncMismatchStreak >= 5)
            {
                _vsyncPeriodMs = rawMs;
                _vsyncMismatchStreak = 0;
                return _vsyncPeriodMs;
            }
        }
        else
        {
            _vsyncMismatchStreak = 0;
        }

        // 发生掉帧（例如 2x/3x V-Blank）时按整周期量化推进，避免半帧相位错位
        float vblanks = MathF.Round(rawMs / _vsyncPeriodMs);
        if (
            vblanks >= 1.0f
            && MathF.Abs(rawMs - (vblanks * _vsyncPeriodMs)) <= _vsyncPeriodMs * 0.35f
        )
        {
            return Math.Min(vblanks * _vsyncPeriodMs, 200.0f);
        }

        return rawMs;
    }

    #endregion
}
