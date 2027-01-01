using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.ViewModels.View;
using Windows.Storage.Streams;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;

namespace PhoenixReadCopilot.Controls.Comic;

/// <summary>
/// 漫画无缝长条漫渲染与双向无限滚动视口控件（纯原生 ScrollViewer + ItemsRepeater 虚拟化）.
/// </summary>
internal sealed partial class ComicReaderBody : UserControl, INotifyPropertyChanged
{
    private const int MaxMountedChapters = 5;
    private const double AppendThresholdDip = 480d;
    private const double PrependThresholdDip = 260d;
    private const double BaseWheelStepDip = 120d;
    private const long ProgrammaticScrollWindowMs = 350L;

    private readonly List<int> _mountedChapters = [];
    private readonly Dictionary<FrameworkElement, CancellationTokenSource> _activeSliceLoads = [];
    private readonly Dictionary<FrameworkElement, ComicReaderSlotViewModel> _realizedSlots = [];

    private ObservableCollection<ComicReaderSlotViewModel> _slots = [];
    private CancellationTokenSource? _loadCts;
    private int _loadGeneration;
    private bool _isAppending;
    private bool _isPrepending;
    private bool _isChapterLoading;
    private bool _isChapterLoadFailed;
    private bool _suppressEdgeCheck;
    private double _lastViewportWidth;
    private double _lastScrollOffset;
    private int _lastFailedChapterIndex;

    private readonly record struct ScrollAnchor(
        int ChapterIndex,
        int ImageIndex,
        double LocalOffsetUnzoomed
    );

    private double? _targetScrollOffset;
    private long _lastProgrammaticScrollTicks;
    private FrameworkElement? _scrollTemplateRoot;

    public bool IsPrepending
    {
        get => _isPrepending;
        private set
        {
            if (_isPrepending != value)
            {
                _isPrepending = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsPrepending)));
            }
        }
    }

    public bool IsChapterLoading
    {
        get => _isChapterLoading;
        private set
        {
            if (_isChapterLoading != value)
            {
                _isChapterLoading = value;
                PropertyChanged?.Invoke(
                    this,
                    new PropertyChangedEventArgs(nameof(IsChapterLoading))
                );
            }
        }
    }

    public bool IsChapterLoadFailed
    {
        get => _isChapterLoadFailed;
        private set
        {
            if (_isChapterLoadFailed != value)
            {
                _isChapterLoadFailed = value;
                PropertyChanged?.Invoke(
                    this,
                    new PropertyChangedEventArgs(nameof(IsChapterLoadFailed))
                );
            }
        }
    }

    public ComicPageViewModel? ViewModel
    {
        get => (ComicPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(ComicPageViewModel),
        typeof(ComicReaderBody),
        new PropertyMetadata(null, (d, e) =>
            ((ComicReaderBody)d).OnViewModelChanged(
                (ComicPageViewModel?)e.OldValue,
                (ComicPageViewModel?)e.NewValue
            )
        )
    );

    public event PropertyChangedEventHandler? PropertyChanged;

    public ComicReaderBody()
    {
        InitializeComponent();
        SliceRepeater.ItemsSource = _slots;
        ScrollViewport.AddHandler(
            PointerWheelChangedEvent,
            new PointerEventHandler(OnEdgeFallbackPointerWheelChanged),
            handledEventsToo: true
        );
    }

    /// <summary>
    /// 按视口比例上下滚动（供键盘方向键、Space、PageUp/PageDown 等调用）.
    /// </summary>
    public void ScrollByViewport(double factor)
    {
        double maxOffset = Math.Max(0d, ScrollViewport.ScrollableHeight);
        double baseOffset = _targetScrollOffset ?? ScrollViewport.VerticalOffset;
        double target = Math.Clamp(
            baseOffset + ScrollViewport.ViewportHeight * factor,
            0d,
            maxOffset
        );
        ScrollSmoothTo(target);
    }

    private void ScrollSmoothTo(double targetY)
    {
        _targetScrollOffset = targetY;
        _lastProgrammaticScrollTicks = Environment.TickCount64;
        ScrollViewport.ChangeView(null, targetY, null, disableAnimation: false);
    }

    private void ScrollInstantTo(double horizontalOffset, double verticalOffset)
    {
        _targetScrollOffset = null;
        _lastScrollOffset = verticalOffset;
        _lastProgrammaticScrollTicks = Environment.TickCount64;
        ScrollViewport.ChangeView(horizontalOffset, verticalOffset, null, disableAnimation: true);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        AttachScrollTemplateWheelHandler();
        AttachViewModel(ViewModel);
        ApplyCanvasTheme();
        ConsumePendingJumpIfReady();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        DetachScrollTemplateWheelHandler();
        DetachViewModel(ViewModel);
        CancelAllLoads();
    }

    private void OnViewModelChanged(ComicPageViewModel? oldValue, ComicPageViewModel? newValue)
    {
        DetachViewModel(oldValue);
        AttachViewModel(newValue);
        ApplyCanvasTheme();
        ConsumePendingJumpIfReady();
    }

    private void AttachViewModel(ComicPageViewModel? vm)
    {
        if (vm is null)
        {
            return;
        }

        vm.JumpToChapterRequested -= OnJumpToChapterRequested;
        vm.JumpToChapterRequested += OnJumpToChapterRequested;
        vm.JumpToImageInCurrentChapterRequested -= OnJumpToImageInCurrentChapterRequested;
        vm.JumpToImageInCurrentChapterRequested += OnJumpToImageInCurrentChapterRequested;
        vm.ScrollByViewportRequested -= OnScrollByViewportRequested;
        vm.ScrollByViewportRequested += OnScrollByViewportRequested;
        vm.ResetViewportRequested -= OnResetViewportRequested;
        vm.ResetViewportRequested += OnResetViewportRequested;
        vm.SettingsVm.LayoutChanged -= OnSettingsLayoutChanged;
        vm.SettingsVm.LayoutChanged += OnSettingsLayoutChanged;
        vm.SettingsVm.ThemeChanged -= OnSettingsThemeChanged;
        vm.SettingsVm.ThemeChanged += OnSettingsThemeChanged;
    }

    private void DetachViewModel(ComicPageViewModel? vm)
    {
        if (vm is null)
        {
            return;
        }

        vm.JumpToChapterRequested -= OnJumpToChapterRequested;
        vm.JumpToImageInCurrentChapterRequested -= OnJumpToImageInCurrentChapterRequested;
        vm.ScrollByViewportRequested -= OnScrollByViewportRequested;
        vm.ResetViewportRequested -= OnResetViewportRequested;
        vm.SettingsVm.LayoutChanged -= OnSettingsLayoutChanged;
        vm.SettingsVm.ThemeChanged -= OnSettingsThemeChanged;
    }

    private void ConsumePendingJumpIfReady()
    {
        if (
            ViewModel is not null
            && _mountedChapters.Count == 0
            && ViewModel.ConsumePendingJumpTarget() is { } pending
        )
        {
            _ = LoadInitialChapterAsync(pending.ChapterIndex, pending.ImageIndex);
        }
    }

    private void OnResetViewportRequested(object? sender, EventArgs e)
    {
        CancelAllLoads();
        _mountedChapters.Clear();
        ReplaceSlotsCollection([]);
        _targetScrollOffset = null;
        _lastScrollOffset = 0d;
        IsChapterLoading = false;
        IsChapterLoadFailed = false;
    }

    private void OnJumpToChapterRequested(object? sender, (int ChapterIndex, int ImageIndex) target)
    {
        ViewModel?.ConsumePendingJumpTarget();
        _ = LoadInitialChapterAsync(target.ChapterIndex, target.ImageIndex);
    }

    private void OnJumpToImageInCurrentChapterRequested(object? sender, int targetImageIndex)
    {
        if (ViewModel is null)
        {
            return;
        }

        ScrollToChapterImage(ViewModel.CurrentChapterIndex, targetImageIndex);
    }

    private void OnScrollByViewportRequested(object? sender, double factor) =>
        ScrollByViewport(factor);

    private void OnSettingsLayoutChanged(object? sender, EventArgs e)
    {
        _targetScrollOffset = null;
        RecalculateSliceDimensions();
    }

    private void OnSettingsThemeChanged(object? sender, EventArgs e) => ApplyCanvasTheme();

    private void OnViewportSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Math.Abs(e.NewSize.Width - _lastViewportWidth) < 0.5)
        {
            return;
        }

        _lastViewportWidth = e.NewSize.Width;
        _targetScrollOffset = null;
        RecalculateSliceDimensions();
    }

    private void ApplyCanvasTheme()
    {
        if (ViewModel is null)
        {
            return;
        }

        // 始终保持非 null 的 Transparent 画刷，确保左右留白区也能命中滚轮与点击
        Color? custom = ViewModel.SettingsVm.ResolveCanvasBackgroundColor();
        RootCanvas.Background = new SolidColorBrush(custom ?? Colors.Transparent);
    }

    private void ReplaceSlotsCollection(ObservableCollection<ComicReaderSlotViewModel> nextSlots)
    {
        // 先清空当前已实现 Image 的位图，再整体替换 ItemsSource，防止 ItemsRepeater 回收残留旧图
        foreach (FrameworkElement element in _realizedSlots.Keys.ToList())
        {
            if (element is Grid grid && grid.Children.OfType<Image>().FirstOrDefault() is { } img)
            {
                img.Source = null;
            }
        }

        _realizedSlots.Clear();
        _slots = nextSlots;
        SliceRepeater.ItemsSource = nextSlots;
    }

    private async Task LoadInitialChapterAsync(int chapterIndex, int imageIndex)
    {
        if (ViewModel is null)
        {
            return;
        }

        CancelAllLoads();
        int generation = _loadGeneration;
        CancellationTokenSource loadCts = new();
        _loadCts = loadCts;
        CancellationToken ct = loadCts.Token;

        _suppressEdgeCheck = true;
        _isAppending = false;
        IsPrepending = false;
        _targetScrollOffset = null;
        IsChapterLoadFailed = false;
        IsChapterLoading = true;
        _lastFailedChapterIndex = chapterIndex;

        try
        {
            ComicChapterPayload? payload = await ViewModel.LoadChapterPayloadAsync(
                chapterIndex,
                ct
            );
            if (ct.IsCancellationRequested || generation != _loadGeneration)
            {
                return;
            }

            if (payload is null || payload.Slices.Count == 0)
            {
                IsChapterLoadFailed = true;
                return;
            }

            _mountedChapters.Clear();
            ObservableCollection<ComicReaderSlotViewModel> nextSlots = [.. payload.Slices];
            _mountedChapters.Add(chapterIndex);
            ReplaceSlotsCollection(nextSlots);
            RecalculateSliceDimensions();
            UpdateLayout();

            int safeImageIndex = ViewModel.ResolvePendingCloudImageIndex(
                payload.Slices.Count,
                imageIndex
            );
            double rate = (safeImageIndex + 1d) * 100d / payload.Slices.Count;
            ViewModel.OnVisibleSliceChanged(
                chapterIndex,
                safeImageIndex,
                payload.Slices.Count,
                rate
            );

            ScrollToChapterImage(chapterIndex, safeImageIndex);
        }
        catch (OperationCanceledException) { }
        catch
        {
            if (!ct.IsCancellationRequested && generation == _loadGeneration)
            {
                IsChapterLoadFailed = true;
            }
        }
        finally
        {
            if (generation == _loadGeneration)
            {
                IsChapterLoading = false;
                // 等异步 ChangeView 与布局完成后再恢复边界自动加载，避免误触发前置上一话
                DispatcherQueue.TryEnqueue(
                    Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
                    () =>
                    {
                        if (generation == _loadGeneration)
                        {
                            _lastScrollOffset = ScrollViewport.VerticalOffset;
                            _suppressEdgeCheck = false;
                        }
                    }
                );
            }

            if (_loadCts == loadCts)
            {
                _loadCts = null;
            }

            loadCts.Dispose();
        }
    }

    private async Task TryAppendNextChapterAsync()
    {
        if (ViewModel is null || _isAppending || _suppressEdgeCheck || _mountedChapters.Count == 0)
        {
            return;
        }

        int nextIdx = _mountedChapters[^1] + 1;
        if (nextIdx >= ViewModel.TotalChapterCount)
        {
            return;
        }

        int generation = _loadGeneration;
        _isAppending = true;
        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(
            _loadCts?.Token ?? CancellationToken.None
        );
        try
        {
            ComicChapterPayload? payload = await ViewModel.LoadChapterPayloadAsync(
                nextIdx,
                cts.Token
            );
            if (
                cts.Token.IsCancellationRequested
                || generation != _loadGeneration
                || payload is null
                || payload.Slices.Count == 0
            )
            {
                return;
            }

            // 预计算新话次切片的精确物理像素尺寸，避免 ItemsRepeater 按默认 800×1422 误测
            ApplySliceDimensions(payload.Slices);

            ScrollAnchor? anchor = CaptureScrollAnchor();
            bool headEvicted = false;
            _suppressEdgeCheck = true;
            if (_mountedChapters.Count >= MaxMountedChapters)
            {
                EvictChapterFromHead();
                headEvicted = true;
            }

            AppendPayloadToSlots(payload);
            _mountedChapters.Add(nextIdx);
            UpdateLayout();

            if (headEvicted && anchor is { } savedAnchor)
            {
                RestoreScrollAnchorWithVerify(savedAnchor, generation);
                return;
            }
        }
        catch (OperationCanceledException) { }
        catch { }
        finally
        {
            if (generation == _loadGeneration)
            {
                _isAppending = false;
                if (_suppressEdgeCheck)
                {
                    ReleaseEdgeCheckLater(generation);
                }
            }
        }
    }

    private async Task TryPrependPreviousChapterAsync()
    {
        if (ViewModel is null || IsPrepending || _suppressEdgeCheck || _mountedChapters.Count == 0)
        {
            return;
        }

        int prevIdx = _mountedChapters[0] - 1;
        if (prevIdx < 0)
        {
            return;
        }

        int generation = _loadGeneration;
        IsPrepending = true;
        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(
            _loadCts?.Token ?? CancellationToken.None
        );
        try
        {
            ComicChapterPayload? payload = await ViewModel.LoadChapterPayloadAsync(
                prevIdx,
                cts.Token
            );
            if (
                cts.Token.IsCancellationRequested
                || generation != _loadGeneration
                || payload is null
                || payload.Slices.Count == 0
            )
            {
                return;
            }

            // 预计算新话次切片的精确物理像素尺寸，避免 ItemsRepeater 按默认 800×1422 测量导致跳动
            ApplySliceDimensions(payload.Slices);

            // 使用精确切片锚点定位，彻底替代不可靠的 ExtentHeight 差值（兼容尾话裁剪、缩放与 ScrollViewer 内部锚定）
            ScrollAnchor? anchor = CaptureScrollAnchor();
            _suppressEdgeCheck = true;

            if (_mountedChapters.Count >= MaxMountedChapters)
            {
                EvictChapterFromTail();
            }

            InsertPayloadAtHead(payload);
            _mountedChapters.Insert(0, prevIdx);
            UpdateLayout();

            if (anchor is { } savedAnchor)
            {
                RestoreScrollAnchorWithVerify(savedAnchor, generation);
                return;
            }
        }
        catch (OperationCanceledException) { }
        catch { }
        finally
        {
            if (generation == _loadGeneration)
            {
                IsPrepending = false;
                if (_suppressEdgeCheck)
                {
                    ReleaseEdgeCheckLater(generation);
                }
            }
        }
    }

    private void AppendPayloadToSlots(ComicChapterPayload payload)
    {
        foreach (ComicReaderSlotViewModel slice in payload.Slices)
        {
            _slots.Add(slice);
        }
    }

    private void InsertPayloadAtHead(ComicChapterPayload payload)
    {
        int insertAt = 0;
        foreach (ComicReaderSlotViewModel slice in payload.Slices)
        {
            _slots.Insert(insertAt++, slice);
        }
    }

    private double EvictChapterFromHead()
    {
        int dropIdx = _mountedChapters[0];
        double removedHeight = 0d;
        while (_slots.Count > 0 && _slots[0].ChapterIndex == dropIdx)
        {
            removedHeight += GetSlotHeight(_slots[0]);
            _slots.RemoveAt(0);
        }

        _mountedChapters.RemoveAt(0);
        return removedHeight * Math.Max(0.01d, ScrollViewport.ZoomFactor);
    }

    private void EvictChapterFromTail()
    {
        int dropIdx = _mountedChapters[^1];
        while (_slots.Count > 0 && _slots[^1].ChapterIndex == dropIdx)
        {
            _slots.RemoveAt(_slots.Count - 1);
        }

        _mountedChapters.RemoveAt(_mountedChapters.Count - 1);
    }

    private void ReleaseEdgeCheckLater(int generation)
    {
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (generation == _loadGeneration)
            {
                _lastScrollOffset = ScrollViewport.VerticalOffset;
                _suppressEdgeCheck = false;
            }
        });
    }

    private ScrollAnchor? CaptureScrollAnchor()
    {
        if (_slots.Count == 0)
        {
            return null;
        }

        double zoom = Math.Max(0.01d, ScrollViewport.ZoomFactor);
        double currentUnzoomedY = ScrollViewport.VerticalOffset / zoom;
        double y = 0d;
        foreach (ComicReaderSlotViewModel slot in _slots)
        {
            double h = GetSlotHeight(slot);
            if (y + h > currentUnzoomedY || ReferenceEquals(slot, _slots[^1]))
            {
                return new ScrollAnchor(
                    slot.ChapterIndex,
                    slot.ImageIndex,
                    Math.Max(0d, currentUnzoomedY - y)
                );
            }

            y += h;
        }

        return null;
    }

    private double? ResolveAnchorZoomedY(ScrollAnchor anchor)
    {
        double zoom = Math.Max(0.01d, ScrollViewport.ZoomFactor);
        double y = 0d;
        foreach (ComicReaderSlotViewModel slot in _slots)
        {
            if (slot.ChapterIndex == anchor.ChapterIndex && slot.ImageIndex == anchor.ImageIndex)
            {
                return (y + anchor.LocalOffsetUnzoomed) * zoom;
            }

            y += GetSlotHeight(slot);
        }

        return null;
    }

    private void RestoreScrollAnchorWithVerify(ScrollAnchor anchor, int generation)
    {
        if (ResolveAnchorZoomedY(anchor) is { } firstY)
        {
            ScrollInstantTo(ScrollViewport.HorizontalOffset, firstY);
        }

        // 在下一帧（ItemsRepeater 完成异步测量与内置锚定后）再校验一次，彻底抵消双重偏移/滞后偏移
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Normal, () =>
        {
            if (generation != _loadGeneration)
            {
                return;
            }

            if (
                ResolveAnchorZoomedY(anchor) is { } verifiedY
                && Math.Abs(ScrollViewport.VerticalOffset - verifiedY) > 1.5d
            )
            {
                ScrollInstantTo(ScrollViewport.HorizontalOffset, verifiedY);
            }

            ReleaseEdgeCheckLater(generation);
        });
    }

    private void ApplySliceDimensions(IReadOnlyList<ComicReaderSlotViewModel> slices)
    {
        if (ViewModel is null || slices.Count == 0)
        {
            return;
        }

        double availableWidth = RootCanvas.ActualWidth > 0 ? RootCanvas.ActualWidth : 900d;
        double targetWidthDip = ViewModel.SettingsVm.ActiveSettings.WidthMode switch
        {
            ComicWidthMode.CustomPercent => Math.Max(
                240d,
                availableWidth
                    * Math.Clamp(ViewModel.SettingsVm.ActiveSettings.WidthPercent, 30d, 100d)
                    / 100d
            ),
            ComicWidthMode.MaxPixelWidth => Math.Min(
                availableWidth,
                Math.Clamp(ViewModel.SettingsVm.ActiveSettings.MaxPixelWidth, 400d, 1600d)
            ),
            _ => Math.Max(240d, availableWidth),
        };

        // 物理像素累计取整 + 相邻切片 1 物理像素微重叠：彻底消除 125%/150%/175% DPI 及缩放下的 1px 细线
        double scale = XamlRoot?.RasterizationScale ?? 1d;
        double snappedWidthPx = Math.Max(1d, Math.Round(targetWidthDip * scale));
        double snappedWidthDip = snappedWidthPx / scale;
        Thickness seamOverlapMargin = new(0, 0, 0, -1d / scale);

        double cumY = 0d;
        int currentChapter = -1;
        for (int i = 0; i < slices.Count; i++)
        {
            ComicReaderSlotViewModel slot = slices[i];
            if (slot.ChapterIndex != currentChapter)
            {
                cumY = 0d;
                currentChapter = slot.ChapterIndex;
            }

            double rawH = snappedWidthPx * slot.RawHeight / Math.Max(1, slot.RawWidth);
            double topPx = Math.Round(cumY);
            double bottomPx = Math.Round(cumY + rawH);
            slot.DisplayWidth = snappedWidthDip;
            slot.DisplayHeight = Math.Max(1d, bottomPx - topPx) / scale;
            slot.SliceMargin =
                i + 1 < slices.Count && slices[i + 1].ChapterIndex == slot.ChapterIndex
                    ? seamOverlapMargin
                    : new Thickness(0);
            cumY += rawH;
        }
    }

    private void RecalculateSliceDimensions() => ApplySliceDimensions(_slots);

    private void ScrollToChapterImage(int chapterIndex, int imageIndex)
    {
        double zoom = Math.Max(0.01d, ScrollViewport.ZoomFactor);
        double y = 0d;
        foreach (ComicReaderSlotViewModel slot in _slots)
        {
            if (slot.ChapterIndex == chapterIndex && slot.ImageIndex == imageIndex)
            {
                ScrollInstantTo(0d, y * zoom);
                return;
            }

            y += GetSlotHeight(slot);
        }
    }

    private void OnScrollViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        if (
            !e.IsIntermediate
            && Environment.TickCount64 - _lastProgrammaticScrollTicks > ProgrammaticScrollWindowMs
        )
        {
            _targetScrollOffset = null;
        }

        double offset = ScrollViewport.VerticalOffset;
        bool isScrollingDown = offset > _lastScrollOffset + 0.5d;
        bool isScrollingUp = offset < _lastScrollOffset - 0.5d;
        _lastScrollOffset = offset;

        if (_suppressEdgeCheck)
        {
            return;
        }

        ReportCurrentVisibleSlice();

        // 仅沿实际滚动方向触发追加或前置，避免刚跳至某话顶部向下滚时误触发上一话前置
        double remaining = ScrollViewport.ScrollableHeight - offset;
        if (isScrollingDown && remaining < AppendThresholdDip)
        {
            _ = TryAppendNextChapterAsync();
        }
        else if (isScrollingUp && offset < PrependThresholdDip)
        {
            _ = TryPrependPreviousChapterAsync();
        }
    }

    /// <summary>
    /// 在 ScrollViewer 模板根节点拦截滚轮：先于 ScrollViewer 原生处理冒泡到达，覆盖宽度留白区及 ZoomFactor 小于 1.0 的外侧空白区.
    /// </summary>
    private void AttachScrollTemplateWheelHandler()
    {
        ScrollViewport.ApplyTemplate();
        if (
            VisualTreeHelper.GetChildrenCount(ScrollViewport) == 0
            || VisualTreeHelper.GetChild(ScrollViewport, 0) is not FrameworkElement root
            || ReferenceEquals(_scrollTemplateRoot, root)
        )
        {
            return;
        }

        DetachScrollTemplateWheelHandler();
        _scrollTemplateRoot = root;
        _scrollTemplateRoot.PointerWheelChanged += OnScrollTemplateRootPointerWheelChanged;
    }

    private void DetachScrollTemplateWheelHandler()
    {
        _scrollTemplateRoot?.PointerWheelChanged -= OnScrollTemplateRootPointerWheelChanged;
        _scrollTemplateRoot = null;
    }

    private void OnScrollTemplateRootPointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (!e.Handled)
        {
            TryHandlePointerWheel(e);
        }
    }

    /// <summary>
    /// 在 ScrollViewer 内层全宽容器拦截滚轮（先于 ScrollViewer 冒泡到达）.
    /// </summary>
    private void OnContentHostPointerWheelChanged(object sender, PointerRoutedEventArgs e) =>
        TryHandlePointerWheel(e);

    /// <summary>
    /// 兜底监听（如 zoom 小于 1.0 时鼠标落在两侧空白区，或触控板抵达边界）.
    /// </summary>
    private void OnEdgeFallbackPointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (!e.Handled)
        {
            TryHandlePointerWheel(e);
            return;
        }

        if (_suppressEdgeCheck || ViewModel is null)
        {
            return;
        }

        bool isCtrlDown = InputKeyboardSource
            .GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(CoreVirtualKeyStates.Down);
        if (isCtrlDown)
        {
            return;
        }

        int delta = e.GetCurrentPoint(ScrollViewport).Properties.MouseWheelDelta;
        if (delta > 0 && ScrollViewport.VerticalOffset <= 1d)
        {
            _ = TryPrependPreviousChapterAsync();
        }
        else if (delta < 0 && ScrollViewport.VerticalOffset >= ScrollViewport.ScrollableHeight - 2d)
        {
            _ = TryAppendNextChapterAsync();
        }
    }

    private void TryHandlePointerWheel(PointerRoutedEventArgs e)
    {
        if (_suppressEdgeCheck || IsPrepending || _isAppending || ViewModel is null)
        {
            return;
        }

        // Ctrl + 滚轮保留给 ScrollViewer 原生缩放
        bool isCtrlDown = InputKeyboardSource
            .GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(CoreVirtualKeyStates.Down);
        if (isCtrlDown)
        {
            return;
        }

        int delta = e.GetCurrentPoint(ScrollViewport).Properties.MouseWheelDelta;
        if (delta == 0)
        {
            return;
        }

        if (delta > 0 && ScrollViewport.VerticalOffset <= 1d)
        {
            _ = TryPrependPreviousChapterAsync();
            e.Handled = true;
            return;
        }

        if (delta < 0 && ScrollViewport.VerticalOffset >= ScrollViewport.ScrollableHeight - 2d)
        {
            _ = TryAppendNextChapterAsync();
            e.Handled = true;
            return;
        }

        // 仅接管鼠标滚轮（触控板保留原生惯性滚动），按设定倍率累加目标偏移实现丝滑加速
        if (e.Pointer.PointerDeviceType == PointerDeviceType.Mouse)
        {
            double speed = Math.Clamp(ViewModel.SettingsVm.ActiveSettings.WheelScrollSpeed, 1d, 6d);
            double step = -(delta / 120d) * BaseWheelStepDip * speed;
            double maxOffset = Math.Max(0d, ScrollViewport.ScrollableHeight);
            double baseOffset = _targetScrollOffset ?? ScrollViewport.VerticalOffset;
            double target = Math.Clamp(baseOffset + step, 0d, maxOffset);
            ScrollSmoothTo(target);
            e.Handled = true;
        }
    }

    private void OnScrollViewportTapped(object sender, TappedRoutedEventArgs e)
    {
        if (ViewModel is null || !ViewModel.SettingsVm.ActiveSettings.ClickToScroll)
        {
            return;
        }

        if (e.OriginalSource is Button)
        {
            return;
        }

        double y = e.GetPosition(ScrollViewport).Y;
        double h = ScrollViewport.ActualHeight;
        if (h <= 0)
        {
            return;
        }

        if (y < h * 0.25)
        {
            ScrollByViewport(-0.8);
        }
        else if (y > h * 0.75)
        {
            ScrollByViewport(0.8);
        }
    }

    private void ReportCurrentVisibleSlice()
    {
        if (ViewModel is null || _slots.Count == 0)
        {
            return;
        }

        // VerticalOffset / ViewportHeight 处于缩放后坐标系，需换算回未缩放槽位坐标系
        double zoom = Math.Max(0.01d, ScrollViewport.ZoomFactor);
        double probeY =
            (ScrollViewport.VerticalOffset + ScrollViewport.ViewportHeight * 0.25) / zoom;
        double y = 0d;
        ComicReaderSlotViewModel? hit = null;
        foreach (ComicReaderSlotViewModel slot in _slots)
        {
            double h = GetSlotHeight(slot);
            hit = slot;
            if (y + h >= probeY)
            {
                break;
            }

            y += h;
        }

        if (hit is not null)
        {
            double rate = hit.ImageCount > 0 ? (hit.ImageIndex + 1d) * 100d / hit.ImageCount : 0d;
            ViewModel.OnVisibleSliceChanged(hit.ChapterIndex, hit.ImageIndex, hit.ImageCount, rate);
        }
    }

    private static double GetSlotHeight(ComicReaderSlotViewModel slot) =>
        Math.Max(0d, slot.DisplayHeight + slot.SliceMargin.Bottom);

    private void OnElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is not FrameworkElement element)
        {
            return;
        }

        if (args.Index < 0 || args.Index >= _slots.Count)
        {
            return;
        }

        ComicReaderSlotViewModel slot = _slots[args.Index];
        _realizedSlots[element] = slot;

        if (element is Grid grid && grid.Children.OfType<Image>().FirstOrDefault() is { } img)
        {
            img.Source = null;
            _ = LoadSliceImageAsync(element, img, slot, _loadGeneration);
        }
    }

    private void OnElementClearing(ItemsRepeater sender, ItemsRepeaterElementClearingEventArgs args)
    {
        if (args.Element is not FrameworkElement element)
        {
            return;
        }

        if (_activeSliceLoads.Remove(element, out CancellationTokenSource? cts))
        {
            cts.Cancel();
        }

        _realizedSlots.Remove(element);
        if (element is Grid grid && grid.Children.OfType<Image>().FirstOrDefault() is { } img)
        {
            img.Source = null;
        }
    }

    private async Task LoadSliceImageAsync(
        FrameworkElement container,
        Image imageControl,
        ComicReaderSlotViewModel slot,
        int generation
    )
    {
        if (ViewModel is null)
        {
            return;
        }

        if (_activeSliceLoads.Remove(container, out CancellationTokenSource? oldCts))
        {
            oldCts.Cancel();
        }

        CancellationTokenSource cts = new();
        _activeSliceLoads[container] = cts;
        CancellationToken ct = cts.Token;

        slot.IsFailed = false;
        slot.IsLoading = true;
        try
        {
            byte[] bytes;
            if (!string.IsNullOrWhiteSpace(slot.LocalImagePath) && File.Exists(slot.LocalImagePath))
            {
                bytes = await File.ReadAllBytesAsync(slot.LocalImagePath, ct);
            }
            else if (slot.OnlineChapter is not null && slot.OnlineImage is not null)
            {
                bytes = await ViewModel.ComicService.GetImageBytesAsync(
                    slot.OnlineChapter,
                    slot.OnlineImage,
                    isThumbnail: false,
                    ct
                );
            }
            else
            {
                if (IsStillCurrentSlot(container, slot, generation))
                {
                    slot.IsFailed = true;
                }

                return;
            }

            if (ct.IsCancellationRequested || !IsStillCurrentSlot(container, slot, generation))
            {
                return;
            }

            using InMemoryRandomAccessStream stream = new();
            await stream.WriteAsync(bytes.AsBuffer());
            stream.Seek(0);

            BitmapImage bitmap = new();
            await bitmap.SetSourceAsync(stream);
            if (!ct.IsCancellationRequested && IsStillCurrentSlot(container, slot, generation))
            {
                imageControl.Source = bitmap;
            }
        }
        catch (OperationCanceledException) { }
        catch
        {
            if (!ct.IsCancellationRequested && IsStillCurrentSlot(container, slot, generation))
            {
                slot.IsFailed = true;
            }
        }
        finally
        {
            if (IsStillCurrentSlot(container, slot, generation))
            {
                slot.IsLoading = false;
            }

            if (
                _activeSliceLoads.TryGetValue(container, out CancellationTokenSource? cur)
                && cur == cts
            )
            {
                _activeSliceLoads.Remove(container);
            }

            cts.Dispose();
        }
    }

    private bool IsStillCurrentSlot(
        FrameworkElement container,
        ComicReaderSlotViewModel slot,
        int generation
    ) =>
        generation == _loadGeneration
        && _realizedSlots.TryGetValue(container, out ComicReaderSlotViewModel? current)
        && ReferenceEquals(current, slot);

    private void OnRetrySliceClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ComicReaderSlotViewModel slot })
        {
            KeyValuePair<FrameworkElement, ComicReaderSlotViewModel> match =
                _realizedSlots.FirstOrDefault(p => p.Value == slot);
            if (match.Key is Grid grid && grid.Children.OfType<Image>().FirstOrDefault() is { } img)
            {
                _ = LoadSliceImageAsync(match.Key, img, slot, _loadGeneration);
            }
        }
    }

    private void OnRetryChapterClick(object sender, RoutedEventArgs e) =>
        _ = LoadInitialChapterAsync(_lastFailedChapterIndex, 0);

    private void CancelAllLoads()
    {
        _loadGeneration++;
        _loadCts?.Cancel();

        foreach (CancellationTokenSource cts in _activeSliceLoads.Values)
        {
            cts.Cancel();
        }
        _activeSliceLoads.Clear();
    }
}
