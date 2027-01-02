using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Helpers.Animations;
using PhoenixReadCopilot.ViewModels.View;
using Windows.Foundation;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace PhoenixReadCopilot.Controls.Novel;

/// <summary>
/// 纯原生小说正文渲染控件（每章一个 RichTextBlock，支持分页/双栏与无限连续滚动，默认透明背景透出亚克力/云母材质）.
/// </summary>
internal sealed partial class NovelReaderBody : UserControl
{
    private const double BottomChromeReserve = 38d;
    private static readonly AccessibilitySettings Accessibility = new();

    private readonly DispatcherQueueTimer _resizeTimer;
    private NovelChapterDocument? _currentDoc;
    private string _lastLayoutKey = string.Empty;
    private int _pendingParagraphIndex;
    private int _pendingCharOffset;
    private bool _pendingOpenAtLastPage;
    private int _pendingTransitionDirection;
    private bool _hasPendingRestore;
    private SolidColorBrush? _customBackgroundBrush;
    private SolidColorBrush? _customForegroundBrush;

    public NovelPageViewModel? ViewModel
    {
        get => (NovelPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(NovelPageViewModel),
        typeof(NovelReaderBody),
        new PropertyMetadata(null, (d, e) =>
            ((NovelReaderBody)d).OnViewModelChanged(
                (NovelPageViewModel?)e.OldValue,
                (NovelPageViewModel?)e.NewValue
            )
        )
    );

    public NovelReaderBody()
    {
        InitializeComponent();
        _resizeTimer = DispatcherQueue.CreateTimer();
        _resizeTimer.Interval = TimeSpan.FromMilliseconds(150);
        _resizeTimer.IsRepeating = false;
        _resizeTimer.Tick += OnResizeTimerTick;

        // 启用合成线程 Translation 独立通道用于翻页位移动画
        PagedStripPanel.EnableTranslation(true);

        // ScrollViewer 会将滚轮事件标记为已处理，需使用 handledEventsToo 捕获边界继续滚动
        ScrollViewport.AddHandler(
            PointerWheelChangedEvent,
            new PointerEventHandler(OnScrollViewportPointerWheelChanged),
            handledEventsToo: true
        );

        // RichTextBlock 可能将触摸指针/手势事件标记为已处理，使用 handledEventsToo 确保分页触摸滑动可响应
        PagedViewportHost.AddHandler(
            ManipulationStartedEvent,
            new ManipulationStartedEventHandler(OnPagedManipulationStarted),
            handledEventsToo: true
        );
        PagedViewportHost.AddHandler(
            ManipulationDeltaEvent,
            new ManipulationDeltaEventHandler(OnPagedManipulationDelta),
            handledEventsToo: true
        );
        PagedViewportHost.AddHandler(
            ManipulationCompletedEvent,
            new ManipulationCompletedEventHandler(OnPagedManipulationCompleted),
            handledEventsToo: true
        );
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        AttachViewModel(ViewModel);
        ApplyTheme();
        ApplyBehaviorVisibility();
        if (ViewModel?.CurrentDocument is { } doc && _currentDoc is null)
        {
            _currentDoc = doc;
            RenderCurrentDocument(forceRebuild: true);
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _resizeTimer.Stop();
        ResetInputState();
        ResetPagedVisual();
        CancelScrollLoads();
        DetachViewModel(ViewModel);
    }

    private void OnViewModelChanged(NovelPageViewModel? oldValue, NovelPageViewModel? newValue)
    {
        DetachViewModel(oldValue);
        AttachViewModel(newValue);
        ApplyTheme();
        ApplyBehaviorVisibility();
    }

    private void AttachViewModel(NovelPageViewModel? vm)
    {
        if (vm is null)
        {
            return;
        }

        vm.ChapterLoaded -= OnChapterLoaded;
        vm.TurnPageRequested -= OnTurnPageRequested;
        vm.SettingsVm.LayoutChanged -= OnLayoutSettingsChanged;
        vm.SettingsVm.ThemeChanged -= OnThemeSettingsChanged;
        vm.SettingsVm.BehaviorChanged -= OnBehaviorSettingsChanged;

        vm.ChapterLoaded += OnChapterLoaded;
        vm.TurnPageRequested += OnTurnPageRequested;
        vm.SettingsVm.LayoutChanged += OnLayoutSettingsChanged;
        vm.SettingsVm.ThemeChanged += OnThemeSettingsChanged;
        vm.SettingsVm.BehaviorChanged += OnBehaviorSettingsChanged;
        vm.SnapshotAnchorFunc = CaptureCurrentAnchorSnapshot;

        AttachSpeechService();
    }

    private void DetachViewModel(NovelPageViewModel? vm)
    {
        DetachSpeechService();

        if (vm is null)
        {
            return;
        }

        vm.ChapterLoaded -= OnChapterLoaded;
        vm.TurnPageRequested -= OnTurnPageRequested;
        vm.SettingsVm.LayoutChanged -= OnLayoutSettingsChanged;
        vm.SettingsVm.ThemeChanged -= OnThemeSettingsChanged;
        vm.SettingsVm.BehaviorChanged -= OnBehaviorSettingsChanged;
        if (vm.SnapshotAnchorFunc == CaptureCurrentAnchorSnapshot)
        {
            vm.SnapshotAnchorFunc = null;
        }
    }

    private void OnChapterLoaded(object? sender, NovelChapterRenderRequest request)
    {
        ResetTouchDragState();
        _currentDoc = request.Document;
        _pendingParagraphIndex = request.InitialParagraphIndex;
        _pendingCharOffset = request.InitialCharOffset;
        _pendingOpenAtLastPage = request.OpenAtLastPage;
        _pendingTransitionDirection = request.TransitionDirection;
        _hasPendingRestore = true;
        ApplyBehaviorVisibility();
        RenderCurrentDocument(forceRebuild: true);
    }

    private void OnLayoutSettingsChanged(object? sender, EventArgs e)
    {
        ResetTouchDragState();
        if (_currentDoc is not null)
        {
            (int p, int o, _) = CaptureCurrentAnchorSnapshot();
            _pendingParagraphIndex = p;
            _pendingCharOffset = o;
            _pendingOpenAtLastPage = false;
            _pendingTransitionDirection = 0;
            _hasPendingRestore = true;
        }

        RenderCurrentDocument(forceRebuild: true);
    }

    private void OnThemeSettingsChanged(object? sender, EventArgs e) => ApplyTheme();

    private void OnBehaviorSettingsChanged(object? sender, EventArgs e) =>
        ApplyBehaviorVisibility();

    private void OnTurnPageRequested(object? sender, int delta)
    {
        if (ViewModel is null || _currentDoc is null)
        {
            return;
        }

        if (ViewModel.SettingsVm.ActiveSettings.Mode == NovelReaderMode.Paged)
        {
            MoveSpread(delta);
            return;
        }

        double maxOffset = Math.Max(0d, ScrollViewport.ScrollableHeight);
        double target = Math.Clamp(
            ScrollViewport.VerticalOffset + delta * ScrollViewport.ViewportHeight * 0.85d,
            0d,
            maxOffset
        );
        ScrollViewport.ChangeView(null, target, null, disableAnimation: false);
    }

    private void OnSurfaceSizeChanged(object sender, SizeChangedEventArgs e)
    {
        PagedClip.Rect = new Rect(
            0,
            0,
            Math.Max(0, e.NewSize.Width),
            Math.Max(0, e.NewSize.Height)
        );
        if (_currentDoc is null || e.NewSize.Width <= 0 || e.NewSize.Height <= 0)
        {
            return;
        }

        _resizeTimer.Stop();
        _resizeTimer.Start();
    }

    private void OnResizeTimerTick(DispatcherQueueTimer sender, object args)
    {
        if (
            _currentDoc is null
            || ViewModel is null
            || SurfaceRoot.ActualWidth <= 0
            || SurfaceRoot.ActualHeight <= 0
        )
        {
            return;
        }

        ResetTouchDragState();
        (int p, int o, _) = CaptureCurrentAnchorSnapshot();
        _pendingParagraphIndex = p;
        _pendingCharOffset = o;
        _pendingOpenAtLastPage = false;
        _pendingTransitionDirection = 0;
        _hasPendingRestore = true;
        RenderCurrentDocument(forceRebuild: false);
    }

    private void RenderCurrentDocument(bool forceRebuild)
    {
        if (ViewModel is null || _currentDoc is null)
        {
            return;
        }

        NovelReaderSettings settings = ViewModel.SettingsVm.ActiveSettings;
        ApplyBehaviorVisibility();

        double availWidth = SurfaceRoot.ActualWidth;
        double availHeight = SurfaceRoot.ActualHeight;
        if (availWidth <= 0 || availHeight <= 0)
        {
            return;
        }

        string layoutKey =
            $"{_currentDoc.ChapterId}|{Math.Round(availWidth)}|{Math.Round(availHeight)}|{settings.BuildTypographySignature()}";
        if (!forceRebuild && layoutKey == _lastLayoutKey)
        {
            return;
        }

        _lastLayoutKey = layoutKey;
        if (settings.Mode == NovelReaderMode.Paged)
        {
            CancelScrollLoads();
            PagedViewportHost.Visibility = Visibility.Visible;
            ScrollViewport.Visibility = Visibility.Collapsed;
            RenderPaged(_currentDoc, settings, availWidth, availHeight);
        }
        else
        {
            PagedViewportHost.Visibility = Visibility.Collapsed;
            ScrollViewport.Visibility = Visibility.Visible;
            RenderScrollInitial(_currentDoc, settings, availWidth);
        }
    }

    private (int ParagraphIndex, int CharOffset, string PreviewText) CaptureCurrentAnchorSnapshot()
    {
        if (_currentDoc is null || _currentDoc.Paragraphs.Count == 0)
        {
            return (0, 0, ViewModel?.ChapterTitle ?? string.Empty);
        }

        int paraIdx = 0;
        int charOffset = 0;
        if (ViewModel?.SettingsVm.ActiveSettings.Mode == NovelReaderMode.Paged)
        {
            (paraIdx, charOffset) = ResolvePagedAnchor(_currentSpreadIndex);
        }
        else if (_scrollEntries.Count > 0)
        {
            ScrollChapterEntry active = _scrollEntries.FirstOrDefault(e =>
                e.Document == _currentDoc
            );
            if (active.Container is not null)
            {
                double fallbackRatio = 0d;
                try
                {
                    GeneralTransform t = active.Container.TransformToVisual(ScrollViewport);
                    Rect bounds = t.TransformBounds(
                        new Rect(0, 0, active.Container.ActualWidth, active.Container.ActualHeight)
                    );
                    if (bounds.Height > 0)
                    {
                        fallbackRatio = Math.Clamp((80 - bounds.Top) / bounds.Height, 0d, 1d);
                    }
                }
                catch { }

                (paraIdx, charOffset) = ResolveScrollAnchor(active, fallbackRatio);
            }
        }

        paraIdx = Math.Clamp(paraIdx, 0, _currentDoc.Paragraphs.Count - 1);
        string rawText = _currentDoc.Paragraphs[paraIdx].Text;
        int safeOffset = Math.Clamp(charOffset, 0, Math.Max(0, rawText.Length));
        string preview =
            safeOffset > 0 && safeOffset < rawText.Length
                ? rawText[safeOffset..].TrimStart()
                : rawText;
        if (preview.Length > 60)
        {
            preview = preview[..60] + "…";
        }

        return (paraIdx, safeOffset, preview);
    }

    private void ApplyTheme()
    {
        if (ViewModel is null || Accessibility.HighContrast)
        {
            ClearCustomTheme();
            return;
        }

        (Color Background, Color Foreground)? colors = ViewModel.SettingsVm.ResolveCustomColors();
        if (colors is null)
        {
            ClearCustomTheme();
            return;
        }

        _customBackgroundBrush = new SolidColorBrush(colors.Value.Background);
        _customForegroundBrush = new SolidColorBrush(colors.Value.Foreground);
        SurfaceRoot.Background = _customBackgroundBrush;
        BottomChapterText.Foreground = _customForegroundBrush;

        foreach (FrameworkElement col in _pagedColumns)
        {
            if (col is RichTextBlock rtb)
            {
                rtb.Foreground = _customForegroundBrush;
            }
        }

        foreach (ScrollChapterEntry entry in _scrollEntries)
        {
            entry.RichText.Foreground = _customForegroundBrush;
        }
    }

    private void ApplyThemeToRichTextBlock(RichTextBlock rtb)
    {
        if (_customForegroundBrush is not null && !Accessibility.HighContrast)
        {
            rtb.Foreground = _customForegroundBrush;
        }
        else
        {
            rtb.ClearValue(RichTextBlock.ForegroundProperty);
        }

        UpdateSpeechHighlighterBrush();
    }

    private void ClearCustomTheme()
    {
        _customBackgroundBrush = null;
        _customForegroundBrush = null;

        if (
            Accessibility.HighContrast
            && Application.Current.Resources.TryGetValue(
                "SolidBackgroundFillColorBaseBrush",
                out object? hcBg
            )
            && hcBg is Brush hcBrush
        )
        {
            SurfaceRoot.Background = hcBrush;
        }
        else
        {
            // 默认透明，透出窗口亚克力 / 云母背景材质
            SurfaceRoot.Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
        }

        BottomChapterText.ClearValue(TextBlock.ForegroundProperty);
        foreach (FrameworkElement col in _pagedColumns)
        {
            if (col is RichTextBlock rtb)
            {
                rtb.ClearValue(RichTextBlock.ForegroundProperty);
            }
        }

        foreach (ScrollChapterEntry entry in _scrollEntries)
        {
            entry.RichText.ClearValue(RichTextBlock.ForegroundProperty);
        }
    }

    private void ApplyBehaviorVisibility()
    {
        if (ViewModel is null)
        {
            return;
        }

        NovelReaderSettings s = ViewModel.SettingsVm.ActiveSettings;
        Visibility navVis =
            s.ShowBottomNavButtons && s.Mode == NovelReaderMode.Paged
                ? Visibility.Visible
                : Visibility.Collapsed;
        BottomPrevButton.Visibility = navVis;
        BottomNextButton.Visibility = navVis;
        BottomChapterBorder.Visibility =
            s.ShowBottomChapterTitle && !string.IsNullOrWhiteSpace(ViewModel.ChapterTitle)
                ? Visibility.Visible
                : Visibility.Collapsed;
    }
}
