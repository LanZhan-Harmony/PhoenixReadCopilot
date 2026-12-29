using System.Numerics;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using PhoenixReadApi;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Helpers.Animations;
using PhoenixReadCopilot.ViewModels.View;
using Windows.Foundation;
using Windows.UI;
using Windows.UI.Text;
using Windows.UI.ViewManagement;

namespace PhoenixReadCopilot.Controls.Novel;

/// <summary>
/// 纯原生小说正文渲染控件（每章一个 RichTextBlock，支持分页/双栏与无限连续滚动，默认透明背景透出亚克力/云母材质）.
/// </summary>
internal sealed partial class NovelReaderBody : UserControl
{
    private const int MaxPagedFrames = 500;
    private const int MaxMountedScrollChapters = 8;
    private const double ScrollAppendThreshold = 420d;
    private const double ScrollPrependThreshold = 260d;
    private const string ChapterDividerTag = "ChapterDivider";
    private const double BottomChromeReserve = 38d;
    private const double SlideDurationSeconds = 0.36d;
    private const double FadeDurationSeconds = 0.28d;
    private static readonly AccessibilitySettings Accessibility = new();

    private readonly record struct ScrollChapterEntry(
        int ChapterIndex,
        NovelChapterDocument Document,
        StackPanel Container,
        RichTextBlock RichText
    );

    private readonly DispatcherQueueTimer _resizeTimer;
    private readonly DispatcherQueueTimer _wheelCooldownTimer;
    private readonly List<FrameworkElement> _pagedColumns = [];
    private readonly List<Paragraph> _chapterParagraphElements = [];
    private readonly List<ScrollChapterEntry> _scrollEntries = [];

    private NovelChapterDocument? _currentDoc;
    private string _lastLayoutKey = string.Empty;
    private int _currentSpreadIndex;
    private int _totalSpreads = 1;
    private int _pendingParagraphIndex;
    private int _pendingCharOffset;
    private bool _pendingOpenAtLastPage;
    private int _pendingTransitionDirection;
    private bool _hasPendingRestore;
    private bool _isWheelCooling;
    private bool _isAppendingScrollChapter;
    private bool _isPrependingScrollChapter;
    private bool _suppressScrollEdgeCheck;
    private bool _scrollViewportReady;
    private int _scrollGeneration;
    private CancellationTokenSource? _scrollAppendCts;
    private CancellationTokenSource? _scrollPrependCts;
    private Point _pointerDownPos;
    private bool _isPointerDown;
    private SolidColorBrush? _customBackgroundBrush;
    private SolidColorBrush? _customForegroundBrush;
    private IAudiobookPlaybackService? _audiobookPlayback;
    private readonly TextHighlighter _speechHighlighter = new();
    private RichTextBlock? _highlightedRtb;
    private bool _speechAttached;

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

        _wheelCooldownTimer = DispatcherQueue.CreateTimer();
        _wheelCooldownTimer.Interval = TimeSpan.FromMilliseconds(140);
        _wheelCooldownTimer.IsRepeating = false;
        _wheelCooldownTimer.Tick += (_, _) => _isWheelCooling = false;

        // 启用合成线程 Translation 独立通道用于翻页位移动画
        PagedStripPanel.EnableTranslation(true);

        // ScrollViewer 会将滚轮事件标记为已处理，需使用 handledEventsToo 捕获边界继续滚动
        ScrollViewport.AddHandler(
            PointerWheelChangedEvent,
            new PointerEventHandler(OnScrollViewportPointerWheelChanged),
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
        _wheelCooldownTimer.Stop();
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

        _audiobookPlayback ??= Ioc.Default.GetService<IAudiobookPlaybackService>();
        if (_audiobookPlayback is not null && !_speechAttached)
        {
            _speechAttached = true;
            _audiobookPlayback.HighlightChanged += OnSpeechHighlightChanged;
            _audiobookPlayback.SessionClosed += OnSpeechSessionClosed;
        }

        UpdateSpeechHighlighterBrush();
        ApplySpeechHighlight(_audiobookPlayback?.CurrentHighlight);
    }

    private void DetachViewModel(NovelPageViewModel? vm)
    {
        if (_audiobookPlayback is not null && _speechAttached)
        {
            _speechAttached = false;
            _audiobookPlayback.HighlightChanged -= OnSpeechHighlightChanged;
            _audiobookPlayback.SessionClosed -= OnSpeechSessionClosed;
        }

        ClearSpeechHighlight();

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

    private void RenderPaged(
        NovelChapterDocument doc,
        NovelReaderSettings settings,
        double viewportWidth,
        double viewportHeight
    )
    {
        ResetPagedVisual();
        PagedStripPanel.Children.Clear();
        _pagedColumns.Clear();
        _chapterParagraphElements.Clear();

        double hPad = Math.Clamp(settings.HorizontalPadding, 16, Math.Max(16, viewportWidth / 4));
        double vPad = Math.Clamp(settings.VerticalPadding, 12, Math.Max(12, viewportHeight / 4));
        double innerWidth = Math.Max(120, viewportWidth - hPad * 2);
        double pageHeight = Math.Max(120, viewportHeight - vPad * 2 - BottomChromeReserve);

        int columnCount = settings.ColumnLayout switch
        {
            NovelColumnLayout.Single => 1,
            NovelColumnLayout.Double => innerWidth >= 600 ? 2 : 1,
            _ => innerWidth >= 900 ? 2 : 1,
        };

        double gap = columnCount == 2 ? Math.Clamp(settings.ColumnGap, 24, 140) : 0;
        double columnWidth =
            columnCount == 2
                ? Math.Min(settings.MaxColumnWidth, (innerWidth - gap) / 2d)
                : Math.Min(settings.MaxColumnWidth, innerWidth);
        columnWidth = Math.Max(120, columnWidth);

        RichTextBlock master = BuildRichTextBlock(
            doc,
            settings,
            recordParagraphs: true,
            includeAuthorSpeak: true
        );
        master.Width = columnWidth;
        master.Height = pageHeight;
        ApplyThemeToRichTextBlock(master);

        _pagedColumns.Add(master);
        Grid currentSpread = CreateSpreadGrid(
            viewportWidth,
            viewportHeight,
            vPad,
            columnCount,
            columnWidth,
            gap
        );
        PlaceFrameInSpread(currentSpread, master, columnIndex: 0);
        PagedStripPanel.Children.Add(currentSpread);
        PagedStripPanel.UpdateLayout();

        FrameworkElement lastFrame = master;
        int frameCount = 1;
        while (HasOverflow(lastFrame) && frameCount < MaxPagedFrames)
        {
            RichTextBlockOverflow overflow = new()
            {
                Width = columnWidth,
                Height = pageHeight,
                Margin = new Thickness(0),
            };

            if (lastFrame is RichTextBlock rtb)
            {
                rtb.OverflowContentTarget = overflow;
            }
            else if (lastFrame is RichTextBlockOverflow prevOverflow)
            {
                prevOverflow.OverflowContentTarget = overflow;
            }

            int slotInSpread = frameCount % columnCount;
            if (slotInSpread == 0)
            {
                currentSpread = CreateSpreadGrid(
                    viewportWidth,
                    viewportHeight,
                    vPad,
                    columnCount,
                    columnWidth,
                    gap
                );
                PagedStripPanel.Children.Add(currentSpread);
            }

            PlaceFrameInSpread(currentSpread, overflow, slotInSpread);
            _pagedColumns.Add(overflow);
            overflow.Measure(new Size(columnWidth, pageHeight));
            PagedStripPanel.UpdateLayout();

            lastFrame = overflow;
            frameCount++;
        }

        _totalSpreads = Math.Max(1, PagedStripPanel.Children.Count);

        int targetSpread = 0;
        if (_hasPendingRestore)
        {
            if (_pendingOpenAtLastPage)
            {
                targetSpread = _totalSpreads - 1;
            }
            else if (_pendingParagraphIndex > 0 && doc.Paragraphs.Count > 0)
            {
                targetSpread = EstimateSpreadForParagraph(doc, _pendingParagraphIndex, columnCount);
            }

            _hasPendingRestore = false;
            _pendingOpenAtLastPage = false;
        }
        else
        {
            targetSpread = Math.Clamp(_currentSpreadIndex, 0, _totalSpreads - 1);
        }

        _currentSpreadIndex = targetSpread;
        int transitionDirection = _pendingTransitionDirection;
        _pendingTransitionDirection = 0;
        if (transitionDirection != 0)
        {
            ApplyChapterEntranceAnimation(viewportWidth, transitionDirection);
        }
        else
        {
            ApplySpreadOffset(viewportWidth, animate: false);
        }

        ReportCurrentPagedPosition();
    }

    private void RenderScrollInitial(
        NovelChapterDocument doc,
        NovelReaderSettings settings,
        double viewportWidth
    )
    {
        CancelScrollLoads();
        _scrollGeneration++;
        ScrollChaptersPanel.Children.Clear();
        _scrollEntries.Clear();
        _chapterParagraphElements.Clear();
        ScrollLoadingFooter.Visibility = Visibility.Collapsed;
        ScrollEndFooter.Visibility = Visibility.Collapsed;

        double hPad = Math.Clamp(settings.HorizontalPadding, 16, Math.Max(16, viewportWidth / 4));
        double contentWidth = Math.Max(
            200,
            Math.Min(settings.MaxColumnWidth + 120, viewportWidth - hPad * 2)
        );
        ScrollContentHost.Width = contentWidth;
        ScrollContentHost.Margin = new Thickness(
            hPad,
            settings.VerticalPadding,
            hPad,
            settings.VerticalPadding + BottomChromeReserve
        );

        int initialIdx = Math.Max(0, ViewModel?.CurrentChapterIndex ?? 0);
        ScrollChapterEntry entry = CreateScrollChapterEntry(
            initialIdx,
            doc,
            settings,
            showDivider: false
        );
        _scrollEntries.Add(entry);
        ScrollChaptersPanel.Children.Add(entry.Container);
        UpdateScrollEndFooterVisibility();

        double targetRatio = 0d;
        if (_hasPendingRestore)
        {
            if (_pendingOpenAtLastPage)
            {
                targetRatio = 1d;
            }
            else if (_pendingParagraphIndex > 0 && doc.Paragraphs.Count > 0)
            {
                targetRatio = (double)_pendingParagraphIndex / doc.Paragraphs.Count;
            }

            _hasPendingRestore = false;
            _pendingOpenAtLastPage = false;
        }

        int initialGeneration = _scrollGeneration;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (
                initialGeneration != _scrollGeneration
                || ViewModel?.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Scroll
            )
            {
                return;
            }

            _suppressScrollEdgeCheck = true;
            try
            {
                ScrollViewport.UpdateLayout();
                double offset = Math.Clamp(targetRatio, 0d, 1d) * ScrollViewport.ScrollableHeight;
                ScrollViewport.ChangeView(null, offset, null, disableAnimation: true);
                ViewModel?.UpdateScrollPosition(
                    targetRatio,
                    _pendingParagraphIndex,
                    _pendingCharOffset
                );
            }
            finally
            {
                _suppressScrollEdgeCheck = false;
                _scrollViewportReady = true;
            }

            // 若当前章短于视口，自动续接下一章
            if (ScrollViewport.ScrollableHeight < ScrollAppendThreshold)
            {
                _ = TryAppendNextScrollChapterAsync(initialGeneration);
            }
        });
    }

    private ScrollChapterEntry CreateScrollChapterEntry(
        int chapterIndex,
        NovelChapterDocument doc,
        NovelReaderSettings settings,
        bool showDivider
    )
    {
        StackPanel container = new() { Spacing = 16 };
        if (showDivider)
        {
            container.Children.Add(CreateScrollDivider());
        }

        RichTextBlock rtb = BuildRichTextBlock(
            doc,
            settings,
            recordParagraphs: false,
            includeAuthorSpeak: false
        );
        ApplyThemeToRichTextBlock(rtb);
        container.Children.Add(rtb);

        if (!string.IsNullOrWhiteSpace(doc.AuthorSpeak))
        {
            Border noteBorder = new()
            {
                Padding = new Thickness(16, 12, 16, 12),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Background = Application.Current.Resources.TryGetValue(
                    "CardBackgroundFillColorDefaultBrush",
                    out object? bg
                )
                    ? bg as Brush
                    : null,
                BorderBrush = Application.Current.Resources.TryGetValue(
                    "CardStrokeColorDefaultBrush",
                    out object? stroke
                )
                    ? stroke as Brush
                    : null,
            };
            StackPanel noteStack = new() { Spacing = 6 };
            noteStack.Children.Add(
                new TextBlock
                {
                    Text = Strings.Resources.NovelAuthorSpeak,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Application.Current.Resources.TryGetValue(
                        "TextFillColorSecondaryBrush",
                        out object? fg1
                    )
                        ? fg1 as Brush
                        : null,
                }
            );
            noteStack.Children.Add(
                new TextBlock
                {
                    Text = doc.AuthorSpeak,
                    IsTextSelectionEnabled = true,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 22,
                    Foreground = Application.Current.Resources.TryGetValue(
                        "TextFillColorSecondaryBrush",
                        out object? fg2
                    )
                        ? fg2 as Brush
                        : null,
                }
            );
            noteBorder.Child = noteStack;
            container.Children.Add(noteBorder);
        }

        return new ScrollChapterEntry(chapterIndex, doc, container, rtb);
    }

    private async Task TryAppendNextScrollChapterAsync(int generation)
    {
        if (
            ViewModel is null
            || _isAppendingScrollChapter
            || _scrollEntries.Count == 0
            || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Scroll
        )
        {
            return;
        }

        int nextIndex = _scrollEntries[^1].ChapterIndex + 1;
        if (nextIndex >= ViewModel.TotalChapterCount)
        {
            UpdateScrollEndFooterVisibility();
            return;
        }

        _isAppendingScrollChapter = true;
        ScrollLoadingFooter.Visibility = Visibility.Visible;
        ScrollEndFooter.Visibility = Visibility.Collapsed;
        _scrollAppendCts?.Cancel();
        _scrollAppendCts?.Dispose();
        _scrollAppendCts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        CancellationToken ct = _scrollAppendCts.Token;

        try
        {
            (NovelChapterDocument Document, NovelChapter Meta)? fetched =
                await ViewModel.FetchChapterDocumentAsync(nextIndex, ct);
            if (
                fetched is null
                || ct.IsCancellationRequested
                || generation != _scrollGeneration
                || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Scroll
            )
            {
                return;
            }

            NovelReaderSettings settings = ViewModel.SettingsVm.ActiveSettings;
            ScrollChapterEntry newEntry = CreateScrollChapterEntry(
                nextIndex,
                fetched.Value.Document,
                settings,
                showDivider: true
            );
            _scrollEntries.Add(newEntry);
            ScrollChaptersPanel.Children.Add(newEntry.Container);

            // 滑动窗口上限控制：超出时移除最旧章节并补偿滚动偏移避免视口跳动
            if (_scrollEntries.Count > MaxMountedScrollChapters)
            {
                _suppressScrollEdgeCheck = true;
                try
                {
                    double oldExtent = ScrollViewport.ExtentHeight;
                    double oldOffset = ScrollViewport.VerticalOffset;
                    _scrollEntries.RemoveAt(0);
                    ScrollChaptersPanel.Children.RemoveAt(0);
                    RemoveLeadingDivider(_scrollEntries[0]);
                    ScrollViewport.UpdateLayout();
                    double removedHeight = oldExtent - ScrollViewport.ExtentHeight;
                    if (removedHeight > 0)
                    {
                        ScrollViewport.ChangeView(
                            null,
                            Math.Max(0, oldOffset - removedHeight),
                            null,
                            disableAnimation: true
                        );
                    }
                }
                finally
                {
                    _suppressScrollEdgeCheck = false;
                }
            }

            UpdateScrollEndFooterVisibility();
        }
        catch (OperationCanceledException) { }
        catch
        {
            // 网络波动时静默终止本轮续接，用户继续滚动时可再次触发
        }
        finally
        {
            if (generation == _scrollGeneration)
            {
                ScrollLoadingFooter.Visibility = Visibility.Collapsed;
                _isAppendingScrollChapter = false;
            }
        }
    }

    private async Task TryPrependPreviousScrollChapterAsync(int generation)
    {
        if (
            ViewModel is null
            || _isPrependingScrollChapter
            || _scrollEntries.Count == 0
            || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Scroll
        )
        {
            return;
        }

        int prevIndex = _scrollEntries[0].ChapterIndex - 1;
        if (prevIndex < 0)
        {
            return;
        }

        _isPrependingScrollChapter = true;
        _scrollPrependCts?.Cancel();
        _scrollPrependCts?.Dispose();
        _scrollPrependCts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        CancellationToken ct = _scrollPrependCts.Token;

        try
        {
            (NovelChapterDocument Document, NovelChapter Meta)? fetched =
                await ViewModel.FetchChapterDocumentAsync(prevIndex, ct);
            if (
                fetched is null
                || ct.IsCancellationRequested
                || generation != _scrollGeneration
                || _scrollEntries.Count == 0
                || _scrollEntries[0].ChapterIndex - 1 != prevIndex
                || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Scroll
            )
            {
                return;
            }

            NovelReaderSettings settings = ViewModel.SettingsVm.ActiveSettings;
            _suppressScrollEdgeCheck = true;
            try
            {
                double oldExtent = ScrollViewport.ExtentHeight;
                double oldOffset = ScrollViewport.VerticalOffset;
                EnsureLeadingDivider(_scrollEntries[0]);
                ScrollChapterEntry newEntry = CreateScrollChapterEntry(
                    prevIndex,
                    fetched.Value.Document,
                    settings,
                    showDivider: false
                );
                _scrollEntries.Insert(0, newEntry);
                ScrollChaptersPanel.Children.Insert(0, newEntry.Container);
                ScrollViewport.UpdateLayout();
                double addedHeight = ScrollViewport.ExtentHeight - oldExtent;
                if (addedHeight > 0)
                {
                    ScrollViewport.ChangeView(
                        null,
                        oldOffset + addedHeight,
                        null,
                        disableAnimation: true
                    );
                }

                // 超出上限时移除底部最旧章节，不影响当前顶部滚动偏移
                if (_scrollEntries.Count > MaxMountedScrollChapters)
                {
                    _scrollEntries.RemoveAt(_scrollEntries.Count - 1);
                    ScrollChaptersPanel.Children.RemoveAt(ScrollChaptersPanel.Children.Count - 1);
                }

                UpdateScrollEndFooterVisibility();
            }
            finally
            {
                _suppressScrollEdgeCheck = false;
            }
        }
        catch (OperationCanceledException) { }
        catch
        {
            // 网络波动时静默终止本轮前插，用户继续上滚时可再次触发
        }
        finally
        {
            if (generation == _scrollGeneration)
            {
                _isPrependingScrollChapter = false;
            }
        }
    }

    private static Border CreateScrollDivider() =>
        new()
        {
            Tag = ChapterDividerTag,
            Height = 1,
            Margin = new Thickness(0, 12, 0, 8),
            Background = Application.Current.Resources.TryGetValue(
                "DividerStrokeColorDefaultBrush",
                out object? divBrush
            )
                ? divBrush as Brush
                : null,
        };

    private static void EnsureLeadingDivider(ScrollChapterEntry entry)
    {
        if (
            entry.Container.Children.Count > 0
            && entry.Container.Children[0] is Border { Tag: ChapterDividerTag }
        )
        {
            return;
        }

        entry.Container.Children.Insert(0, CreateScrollDivider());
    }

    private static void RemoveLeadingDivider(ScrollChapterEntry entry)
    {
        if (
            entry.Container.Children.Count > 0
            && entry.Container.Children[0] is Border { Tag: ChapterDividerTag }
        )
        {
            entry.Container.Children.RemoveAt(0);
        }
    }

    private void UpdateScrollEndFooterVisibility()
    {
        bool atLast =
            ViewModel is not null
            && _scrollEntries.Count > 0
            && _scrollEntries[^1].ChapterIndex >= ViewModel.TotalChapterCount - 1;
        ScrollEndFooter.Visibility = atLast ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CancelScrollLoads()
    {
        _scrollAppendCts?.Cancel();
        _scrollAppendCts?.Dispose();
        _scrollAppendCts = null;
        _isAppendingScrollChapter = false;

        _scrollPrependCts?.Cancel();
        _scrollPrependCts?.Dispose();
        _scrollPrependCts = null;
        _isPrependingScrollChapter = false;

        _scrollViewportReady = false;
        _suppressScrollEdgeCheck = false;
    }

    private RichTextBlock BuildRichTextBlock(
        NovelChapterDocument doc,
        NovelReaderSettings settings,
        bool recordParagraphs,
        bool includeAuthorSpeak
    )
    {
        RichTextBlock rtb = new()
        {
            IsTextSelectionEnabled = true,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        PopulateRichTextBlock(rtb, doc, settings, recordParagraphs, includeAuthorSpeak);
        return rtb;
    }

    private void PopulateRichTextBlock(
        RichTextBlock rtb,
        NovelChapterDocument doc,
        NovelReaderSettings settings,
        bool recordParagraphs,
        bool includeAuthorSpeak
    )
    {
        rtb.Blocks.Clear();
        FontFamily fontFamily = !string.IsNullOrWhiteSpace(settings.FontFamily)
            ? new FontFamily(settings.FontFamily)
            : new FontFamily("Microsoft YaHei UI");
        double fontSize = Math.Clamp(settings.FontSize, 12, 48);
        double lineHeight = Math.Max(fontSize * 1.15, fontSize * settings.LineHeightMultiplier);
        FontWeight baseWeight = settings.IsBold ? FontWeights.SemiBold : FontWeights.Normal;
        TextAlignment alignment =
            settings.TextAlignment == NovelTextAlignment.Justify
                ? TextAlignment.Justify
                : TextAlignment.Left;
        double indentPx = Math.Max(0, settings.FirstLineIndentChars * fontSize);

        rtb.FontFamily = fontFamily;
        rtb.FontSize = fontSize;
        rtb.FontWeight = baseWeight;
        rtb.LineHeight = lineHeight;
        rtb.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;

        if (!string.IsNullOrWhiteSpace(doc.Title))
        {
            Paragraph titlePara = new()
            {
                FontSize = fontSize * 1.55,
                FontWeight = FontWeights.Bold,
                LineHeight = fontSize * 2.0,
                Margin = new Thickness(0, fontSize * 0.4, 0, fontSize * 1.1),
                TextAlignment = TextAlignment.Left,
            };
            titlePara.Inlines.Add(new Run { Text = doc.Title });
            rtb.Blocks.Add(titlePara);
        }

        foreach (NovelParagraph p in doc.Paragraphs)
        {
            Paragraph para = new()
            {
                TextAlignment =
                    p.Kind == NovelParagraphKind.Heading ? TextAlignment.Left : alignment,
                TextIndent = p.Kind == NovelParagraphKind.Heading ? 0 : indentPx,
                Margin = new Thickness(0, 0, 0, settings.ParagraphSpacing),
                LineHeight = lineHeight,
            };

            if (p.Kind == NovelParagraphKind.Heading)
            {
                para.FontSize = fontSize * 1.2;
                para.FontWeight = FontWeights.SemiBold;
                para.Margin = new Thickness(0, fontSize * 0.6, 0, settings.ParagraphSpacing);
            }

            AppendInlines(para, p);
            rtb.Blocks.Add(para);
            if (recordParagraphs)
            {
                _chapterParagraphElements.Add(para);
            }
        }

        if (includeAuthorSpeak && !string.IsNullOrWhiteSpace(doc.AuthorSpeak))
        {
            Paragraph noteHeader = new()
            {
                FontSize = fontSize * 0.92,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, fontSize * 1.1, 0, 4),
                TextAlignment = TextAlignment.Left,
            };
            noteHeader.Inlines.Add(new Run { Text = Strings.Resources.NovelAuthorSpeak });
            rtb.Blocks.Add(noteHeader);

            Paragraph noteBody = new()
            {
                FontSize = fontSize * 0.88,
                LineHeight = fontSize * 1.5,
                Margin = new Thickness(0, 0, 0, settings.ParagraphSpacing),
                TextAlignment = TextAlignment.Left,
            };
            noteBody.Inlines.Add(new Run { Text = doc.AuthorSpeak });
            rtb.Blocks.Add(noteBody);
        }
    }

    private static void AppendInlines(Paragraph target, NovelParagraph paragraph)
    {
        string text = paragraph.Text;
        if (paragraph.Spans.Count == 0)
        {
            target.Inlines.Add(new Run { Text = text });
            return;
        }

        int cursor = 0;
        foreach (NovelInlineSpan span in paragraph.Spans.OrderBy(s => s.Start))
        {
            if (span.Start > cursor)
            {
                target.Inlines.Add(new Run { Text = text[cursor..span.Start] });
            }

            int start = Math.Max(cursor, span.Start);
            int end = Math.Min(text.Length, span.Start + span.Length);
            if (end > start)
            {
                Run run = new() { Text = text[start..end] };
                if (span.IsBold)
                {
                    run.FontWeight = FontWeights.Bold;
                }

                if (span.IsItalic)
                {
                    run.FontStyle = FontStyle.Italic;
                }

                target.Inlines.Add(run);
                cursor = end;
            }
        }

        if (cursor < text.Length)
        {
            target.Inlines.Add(new Run { Text = text[cursor..] });
        }
    }

    private static Grid CreateSpreadGrid(
        double viewportWidth,
        double viewportHeight,
        double vPad,
        int columnCount,
        double columnWidth,
        double gap
    )
    {
        Grid spread = new() { Width = viewportWidth, Height = viewportHeight };
        Grid columnsHost = new()
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, vPad, 0, 0),
        };
        columnsHost.ColumnDefinitions.Add(
            new ColumnDefinition { Width = new GridLength(columnWidth) }
        );
        if (columnCount == 2)
        {
            columnsHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(gap) });
            columnsHost.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(columnWidth) }
            );
        }

        spread.Children.Add(columnsHost);
        return spread;
    }

    private static void PlaceFrameInSpread(Grid spread, FrameworkElement frame, int columnIndex)
    {
        if (spread.Children[0] is Grid columnsHost)
        {
            Grid.SetColumn(frame, columnIndex == 0 ? 0 : 2);
            columnsHost.Children.Add(frame);
        }
    }

    private static bool HasOverflow(FrameworkElement frame) =>
        frame switch
        {
            RichTextBlock rtb => rtb.HasOverflowContent,
            RichTextBlockOverflow ov => ov.HasOverflowContent,
            _ => false,
        };

    private int EstimateSpreadForParagraph(
        NovelChapterDocument doc,
        int paragraphIndex,
        int columnCount
    )
    {
        int clampedPara = Math.Clamp(paragraphIndex, 0, _chapterParagraphElements.Count - 1);
        Paragraph targetPara = _chapterParagraphElements[clampedPara];
        Rect targetRect = targetPara.ContentStart.GetCharacterRect(LogicalDirection.Forward);
        if (!targetRect.IsEmpty && _pagedColumns.Count > 0)
        {
            for (int colIdx = 0; colIdx < _pagedColumns.Count; colIdx++)
            {
                try
                {
                    GeneralTransform transform = PagedStripPanel.TransformToVisual(
                        _pagedColumns[colIdx]
                    );
                    Rect rel = transform.TransformBounds(
                        new Rect(targetRect.X, targetRect.Y, 1, 1)
                    );
                    if (
                        rel.X >= -10
                        && rel.X <= _pagedColumns[colIdx].ActualWidth + 10
                        && rel.Y >= -10
                        && rel.Y <= _pagedColumns[colIdx].ActualHeight + 10
                    )
                    {
                        return Math.Clamp(colIdx / columnCount, 0, _totalSpreads - 1);
                    }
                }
                catch { }
            }
        }

        double ratio = (double)clampedPara / Math.Max(1, doc.Paragraphs.Count);
        return Math.Clamp((int)Math.Floor(ratio * _totalSpreads), 0, _totalSpreads - 1);
    }

    private void MoveSpread(int delta)
    {
        if (ViewModel is null || delta == 0)
        {
            return;
        }

        int next = _currentSpreadIndex + delta;
        if (next < 0)
        {
            _ = ViewModel.GoToPreviousChapterAsync(openAtLastPage: true);
            return;
        }

        if (next >= _totalSpreads)
        {
            _ = ViewModel.GoToNextChapterAsync();
            return;
        }

        _currentSpreadIndex = next;
        ApplySpreadOffset(SurfaceRoot.ActualWidth, animate: true);
        ReportCurrentPagedPosition();
    }

    private void ApplySpreadOffset(double viewportWidth, bool animate)
    {
        double targetX = -_currentSpreadIndex * viewportWidth;
        if (PagedStripPanel.GetElementVisual() is not { } visual)
        {
            return;
        }

        NovelPageTransition transition =
            animate && ViewModel is not null
                ? ViewModel.SettingsVm.ActiveSettings.PageTransition
                : NovelPageTransition.None;

        switch (transition)
        {
            case NovelPageTransition.Slide:
            {
                visual.StopAnimation(nameof(Visual.Opacity));
                visual.Opacity = 1f;
                // 借助隐式 Translation 动画在合成线程中从当前渲染帧平滑过渡至新终点
                CompositionFactory.EnableStandardTranslation(visual, SlideDurationSeconds);
                PagedStripPanel.SetTranslation(new Vector3((float)targetX, 0f, 0f));
                break;
            }
            case NovelPageTransition.Fade:
            {
                StopPagedTranslation(visual);
                visual.StopAnimation(nameof(Visual.Opacity));
                visual.Opacity = 1f;
                PagedStripPanel.SetTranslation(new Vector3((float)targetX, 0f, 0f));
                ScalarKeyFrameAnimation fadeAnim = visual
                    .CreateScalarKeyFrameAnimation(nameof(Visual.Opacity))
                    .AddKeyFrame(0f, 0.25f)
                    .AddKeyFrame(1f, 1f, visual.Compositor.GetLinearEase())
                    .SetDuration(FadeDurationSeconds);
                visual.StartAnimation(fadeAnim);
                break;
            }
            default:
                StopPagedTranslation(visual);
                visual.StopAnimation(nameof(Visual.Opacity));
                visual.Opacity = 1f;
                PagedStripPanel.SetTranslation(new Vector3((float)targetX, 0f, 0f));
                break;
        }
    }

    private void ApplyChapterEntranceAnimation(double viewportWidth, int direction)
    {
        double targetX = -_currentSpreadIndex * viewportWidth;
        if (PagedStripPanel.GetElementVisual() is not { } visual)
        {
            return;
        }

        NovelPageTransition transition = ViewModel is not null
            ? ViewModel.SettingsVm.ActiveSettings.PageTransition
            : NovelPageTransition.None;

        switch (transition)
        {
            case NovelPageTransition.Slide:
            {
                StopPagedTranslation(visual);
                visual.StopAnimation(nameof(Visual.Opacity));
                visual.Opacity = 1f;
                // 先将基准值落到目标偏移，再播放显式入场位移动画（下一章从右进，上一章从左进）
                Vector3 start = new((float)(targetX + direction * viewportWidth), 0f, 0f);
                Vector3 target = new((float)targetX, 0f, 0f);
                PagedStripPanel.SetTranslation(target);
                Vector3KeyFrameAnimation slideAnim = visual
                    .CreateVector3KeyFrameAnimation(CompositionFactory.TRANSLATION)
                    .AddKeyFrame(0f, start)
                    .AddKeyFrame(1f, target, CubicBezierPoints.FluentDecelerate)
                    .SetDuration(SlideDurationSeconds);
                visual.StartAnimation(slideAnim);
                break;
            }
            case NovelPageTransition.Fade:
                ApplySpreadOffset(viewportWidth, animate: true);
                break;
            default:
                ApplySpreadOffset(viewportWidth, animate: false);
                break;
        }
    }

    private void ResetPagedVisual()
    {
        if (PagedStripPanel.GetElementVisual() is not { } visual)
        {
            return;
        }

        StopPagedTranslation(visual);
        visual.StopAnimation(nameof(Visual.Opacity));
        visual.Opacity = 1f;
        PagedStripPanel.SetTranslation(Vector3.Zero);
    }

    private static void StopPagedTranslation(Visual visual)
    {
        visual.Properties.SetImplicitAnimation(CompositionFactory.TRANSLATION, null);
        visual.StopAnimation(CompositionFactory.TRANSLATION);
    }

    private void ReportCurrentPagedPosition()
    {
        if (ViewModel is null || _currentDoc is null)
        {
            return;
        }

        double ratio = _totalSpreads <= 1 ? 0d : (double)_currentSpreadIndex / _totalSpreads;
        int paraIndex =
            _currentDoc.Paragraphs.Count > 0
                ? Math.Clamp(
                    (int)Math.Floor(ratio * _currentDoc.Paragraphs.Count),
                    0,
                    _currentDoc.Paragraphs.Count - 1
                )
                : 0;
        ViewModel.UpdatePagedPosition(_currentSpreadIndex, _totalSpreads, paraIndex, 0);
    }

    private void OnScrollViewportViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        if (
            !_scrollViewportReady
            || _suppressScrollEdgeCheck
            || ViewModel is null
            || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Scroll
            || _scrollEntries.Count == 0
        )
        {
            return;
        }

        UpdateActiveScrollChapterFromViewport();

        if (ScrollViewport.VerticalOffset <= ScrollPrependThreshold)
        {
            _ = TryPrependPreviousScrollChapterAsync(_scrollGeneration);
        }

        double remaining = ScrollViewport.ScrollableHeight - ScrollViewport.VerticalOffset;
        if (remaining <= ScrollAppendThreshold)
        {
            _ = TryAppendNextScrollChapterAsync(_scrollGeneration);
        }
    }

    private void UpdateActiveScrollChapterFromViewport()
    {
        if (ViewModel is null || _scrollEntries.Count == 0)
        {
            return;
        }

        ScrollChapterEntry active = _scrollEntries[0];
        double activeRatio = 0d;

        foreach (ScrollChapterEntry entry in _scrollEntries)
        {
            try
            {
                GeneralTransform t = entry.Container.TransformToVisual(ScrollViewport);
                Rect bounds = t.TransformBounds(
                    new Rect(0, 0, entry.Container.ActualWidth, entry.Container.ActualHeight)
                );
                if (bounds.Top <= 80 && bounds.Bottom > 40)
                {
                    active = entry;
                    activeRatio =
                        bounds.Height > 0
                            ? Math.Clamp((80 - bounds.Top) / bounds.Height, 0d, 1d)
                            : 0d;
                    break;
                }

                if (bounds.Top > 80)
                {
                    break;
                }

                active = entry;
                activeRatio = 1d;
            }
            catch { }
        }

        _currentDoc = active.Document;
        int paraIdx =
            active.Document.Paragraphs.Count > 0
                ? Math.Clamp(
                    (int)Math.Floor(activeRatio * active.Document.Paragraphs.Count),
                    0,
                    active.Document.Paragraphs.Count - 1
                )
                : 0;
        ViewModel.UpdateActiveScrollChapter(
            active.ChapterIndex,
            active.Document,
            activeRatio,
            paraIdx,
            0
        );
        ApplyBehaviorVisibility();
    }

    private (int ParagraphIndex, int CharOffset, string PreviewText) CaptureCurrentAnchorSnapshot()
    {
        if (_currentDoc is null || _currentDoc.Paragraphs.Count == 0)
        {
            return (0, 0, ViewModel?.ChapterTitle ?? string.Empty);
        }

        double ratio = 0d;
        if (ViewModel?.SettingsVm.ActiveSettings.Mode == NovelReaderMode.Paged)
        {
            ratio = _totalSpreads <= 1 ? 0d : (double)_currentSpreadIndex / _totalSpreads;
        }
        else if (_scrollEntries.Count > 0)
        {
            ScrollChapterEntry active = _scrollEntries.FirstOrDefault(e =>
                e.Document == _currentDoc
            );
            if (active.Container is not null)
            {
                try
                {
                    GeneralTransform t = active.Container.TransformToVisual(ScrollViewport);
                    Rect bounds = t.TransformBounds(
                        new Rect(0, 0, active.Container.ActualWidth, active.Container.ActualHeight)
                    );
                    if (bounds.Height > 0)
                    {
                        ratio = Math.Clamp((80 - bounds.Top) / bounds.Height, 0d, 1d);
                    }
                }
                catch { }
            }
        }

        int paraIdx = Math.Clamp(
            (int)Math.Floor(ratio * _currentDoc.Paragraphs.Count),
            0,
            _currentDoc.Paragraphs.Count - 1
        );
        string preview = _currentDoc.Paragraphs[paraIdx].Text;
        if (preview.Length > 60)
        {
            preview = preview[..60] + "…";
        }

        return (paraIdx, 0, preview);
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

    private void OnSpeechHighlightChanged(object? sender, AudiobookHighlightState? state) =>
        ApplySpeechHighlight(state);

    private void OnSpeechSessionClosed(object? sender, EventArgs e) => ClearSpeechHighlight();

    private void UpdateSpeechHighlighterBrush()
    {
        bool isDark = ActualTheme == ElementTheme.Dark;
        Color accent = isDark ? Color.FromArgb(92, 96, 205, 255) : Color.FromArgb(72, 0, 120, 212);
        if (
            Application.Current.Resources.TryGetValue("SystemAccentColor", out object? res)
            && res is Color accentColor
        )
        {
            accent = Color.FromArgb(
                isDark ? (byte)96 : (byte)64,
                accentColor.R,
                accentColor.G,
                accentColor.B
            );
        }

        _speechHighlighter.Background = new SolidColorBrush(accent);
    }

    private void ClearSpeechHighlight()
    {
        if (_highlightedRtb is not null)
        {
            _highlightedRtb.TextHighlighters.Remove(_speechHighlighter);
            _highlightedRtb = null;
        }

        _speechHighlighter.Ranges.Clear();
    }

    private void ApplySpeechHighlight(AudiobookHighlightState? state)
    {
        ClearSpeechHighlight();
        if (state is null || !state.HasTimepoints || ViewModel is null)
        {
            return;
        }

        string novelId = ViewModel.NovelId;
        if (
            string.IsNullOrWhiteSpace(novelId)
            || (
                !string.Equals(state.RelatedNovelId, novelId, StringComparison.Ordinal)
                && !string.Equals(state.PlaybackBookId, novelId, StringComparison.Ordinal)
                && !string.Equals(state.SourceAudiobookId, novelId, StringComparison.Ordinal)
            )
        )
        {
            return;
        }

        RichTextBlock? targetRtb = null;
        NovelChapterDocument? targetDoc = null;
        if (ViewModel.SettingsVm.ActiveSettings.Mode == NovelReaderMode.Scroll)
        {
            foreach (ScrollChapterEntry entry in _scrollEntries)
            {
                if (
                    string.Equals(
                        entry.Document.ChapterId,
                        state.ChapterId,
                        StringComparison.Ordinal
                    )
                )
                {
                    targetRtb = entry.RichText;
                    targetDoc = entry.Document;
                    break;
                }
            }
        }
        else if (
            _currentDoc is not null
            && string.Equals(_currentDoc.ChapterId, state.ChapterId, StringComparison.Ordinal)
            && _pagedColumns.Count > 0
            && _pagedColumns[0] is RichTextBlock pagedMaster
        )
        {
            targetRtb = pagedMaster;
            targetDoc = _currentDoc;
        }

        if (targetRtb is null || targetDoc is null)
        {
            return;
        }

        const int blockBreakLength = 1;
        int cursor = 0;
        int startIndex = -1;
        int length = 0;

        if (!string.IsNullOrWhiteSpace(targetDoc.Title))
        {
            if (state.IsTitle)
            {
                startIndex = 0;
                length = targetDoc.Title.Length;
            }
            else
            {
                cursor += targetDoc.Title.Length + blockBreakLength;
            }
        }

        if (startIndex < 0 && !state.IsTitle)
        {
            foreach (NovelParagraph p in targetDoc.Paragraphs)
            {
                bool match = state.UseZeroBasedBodyIndex
                    ? p.Index == state.StartParagraphIndex
                    : (
                        p.RawIndex == state.StartParagraphIndex
                        || (
                            state.StartParagraphIndex == p.Index
                            && targetDoc.Paragraphs.All(x =>
                                x.RawIndex != state.StartParagraphIndex
                            )
                        )
                    );
                if (match)
                {
                    int localStart = Math.Clamp(state.StartParagraphOffset, 0, p.Text.Length);
                    int localEnd =
                        state.EndParagraphIndex == state.StartParagraphIndex
                        && state.EndParagraphOffset > localStart
                            ? Math.Clamp(state.EndParagraphOffset, localStart, p.Text.Length)
                            : p.Text.Length;
                    startIndex = cursor + localStart;
                    length = Math.Max(1, localEnd - localStart);
                    break;
                }

                cursor += p.Text.Length + blockBreakLength;
            }
        }

        if (startIndex < 0 || length <= 0)
        {
            return;
        }

        _speechHighlighter.Ranges.Clear();
        _speechHighlighter.Ranges.Add(new TextRange(startIndex, length));
        targetRtb.TextHighlighters.Add(_speechHighlighter);
        _highlightedRtb = targetRtb;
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

    private void OnSurfacePointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (
            ViewModel is null
            || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Paged
            || !ViewModel.SettingsVm.ActiveSettings.ClickToTurnPage
        )
        {
            return;
        }

        var point = e.GetCurrentPoint(SurfaceRoot);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        _pointerDownPos = point.Position;
        _isPointerDown = true;
    }

    private void OnSurfacePointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (
            !_isPointerDown
            || ViewModel is null
            || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Paged
            || !ViewModel.SettingsVm.ActiveSettings.ClickToTurnPage
        )
        {
            _isPointerDown = false;
            return;
        }

        _isPointerDown = false;
        Point releasePos = e.GetCurrentPoint(SurfaceRoot).Position;
        if (
            Math.Abs(releasePos.X - _pointerDownPos.X) > 6
            || Math.Abs(releasePos.Y - _pointerDownPos.Y) > 6
            || HasActiveSelection()
            || (e.OriginalSource is DependencyObject src && IsInsideInteractiveControl(src))
        )
        {
            return;
        }

        double width = SurfaceRoot.ActualWidth;
        if (width <= 0)
        {
            return;
        }

        if (releasePos.X <= width * 0.2)
        {
            MoveSpread(-1);
        }
        else if (releasePos.X >= width * 0.8)
        {
            MoveSpread(1);
        }
    }

    private void OnScrollViewportPointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (
            !_scrollViewportReady
            || ViewModel is null
            || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Scroll
            || e.KeyModifiers.HasFlag(global::Windows.System.VirtualKeyModifiers.Control)
        )
        {
            return;
        }

        int delta = e.GetCurrentPoint(ScrollViewport).Properties.MouseWheelDelta;
        if (delta > 0 && ScrollViewport.VerticalOffset <= 1)
        {
            _ = TryPrependPreviousScrollChapterAsync(_scrollGeneration);
        }
        else if (delta < 0 && ScrollViewport.ScrollableHeight - ScrollViewport.VerticalOffset <= 1)
        {
            _ = TryAppendNextScrollChapterAsync(_scrollGeneration);
        }
    }

    private void OnSurfacePointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (
            ViewModel is null
            || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Paged
            || !ViewModel.SettingsVm.ActiveSettings.WheelToTurnPage
            || e.KeyModifiers.HasFlag(global::Windows.System.VirtualKeyModifiers.Control)
        )
        {
            return;
        }

        int delta = e.GetCurrentPoint(SurfaceRoot).Properties.MouseWheelDelta;
        if (delta == 0 || _isWheelCooling)
        {
            e.Handled = true;
            return;
        }

        _isWheelCooling = true;
        _wheelCooldownTimer.Start();
        MoveSpread(delta > 0 ? -1 : 1);
        e.Handled = true;
    }

    private bool HasActiveSelection()
    {
        foreach (FrameworkElement col in _pagedColumns)
        {
            if (col is RichTextBlock rtb && !string.IsNullOrEmpty(rtb.SelectedText))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsInsideInteractiveControl(DependencyObject source)
    {
        DependencyObject? current = source;
        while (current is not null)
        {
            if (current is Button or ToggleSwitch or Slider or ComboBox or TextBox)
            {
                return true;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return false;
    }
}
