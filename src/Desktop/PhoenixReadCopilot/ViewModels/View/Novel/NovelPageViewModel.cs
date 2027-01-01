using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.Windows;
using Windows.ApplicationModel.DataTransfer;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 小说阅读器页面协调器视图模型.
/// </summary>
internal sealed partial class NovelPageViewModel : LayoutPageViewModelBase
{
    private const int DefaultPageCapacity = 1;
    private static readonly TimeSpan OnlineSyncInterval = TimeSpan.FromSeconds(30);

    private readonly INovelService _novelService;
    private readonly INovelDownloadService _novelDownloadService;
    private readonly INovelStoreService _novelStoreService;
    private readonly IHistoryService _historyService;
    private readonly IFavoriteService _favoriteService;
    private readonly IPinService _pinService;
    private readonly INavigationService _navigationService;
    private readonly INotificationService _notificationService;
    private readonly IWindowService _windowService;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly ILogger<NovelPageViewModel> _logger;
    private readonly Debouncer _localProgressDebouncer;

    private CancellationTokenSource? _pageCts;
    private CancellationTokenSource? _chapterCts;
    private CancellationTokenSource? _prefetchCts;
    private NovelDetails? _details;
    private LocalLibraryEntry? _localEntry;
    private string _novelId = string.Empty;
    private long _lastOnlineSyncTicks;
    private List<NovelBookmark> _bookmarks = [];
    private (int ChapterIndex, int ParagraphIndex, int CharOffset)? _jumpBackTarget;
    private int _currentPageIndex;
    private int _totalPages = DefaultPageCapacity;
    private int _currentParagraphIndex;
    private int _currentCharOffset;
    private double _currentChapterProgressPercent;
    private bool _isDirtyForSync;

    public NovelSettingsViewModel SettingsVm { get; }
    public NovelCatalogSectionViewModel CatalogSection { get; }
    public NovelInfoSectionViewModel DetailSection { get; }
    public NovelBookmarkSectionViewModel BookmarkSection { get; }
    public NovelListSectionViewModel SameAuthorSection { get; }
    public NovelListSectionViewModel SameCopyrightOwnerSection { get; }
    public NovelListSectionViewModel RelatedSection { get; }
    public NovelAdaptationSectionViewModel AdaptationSection { get; }

    public ObservableCollection<INovelSectionViewModel> Sections { get; } = [];

    [ObservableProperty]
    public partial INovelSectionViewModel? SelectedSection { get; set; }

    [ObservableProperty]
    public partial string BookTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ChapterTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string IndicatorText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double ProgressValue { get; set; }

    [ObservableProperty]
    public partial bool IsIncognito { get; set; }

    [ObservableProperty]
    public partial bool IsPageLoading { get; set; }

    [ObservableProperty]
    public partial bool IsChapterLoading { get; set; }

    [ObservableProperty]
    public partial bool IsPageLoadFailed { get; set; }

    [ObservableProperty]
    public partial bool IsChapterLoadFailed { get; set; }

    [ObservableProperty]
    public partial bool IsCurrentChapterBookmarked { get; set; }

    [ObservableProperty]
    public partial bool IsFullScreen { get; set; }

    [ObservableProperty]
    public partial bool IsFullWindow { get; set; }

    [ObservableProperty]
    public partial bool IsCompactOverlay { get; set; }

    [ObservableProperty]
    public partial bool IsLocalMode { get; set; }

    [ObservableProperty]
    public partial bool HasJumpBack { get; set; }

    public bool IsAnySpecialWindowMode => IsFullScreen || IsFullWindow || IsCompactOverlay;
    public int TotalChapterCount => _details?.Chapters.Count ?? 0;
    public string NovelId => _novelId;
    public string CurrentChapterId =>
        _details is not null
        && CurrentChapterIndex >= 0
        && CurrentChapterIndex < _details.Chapters.Count
            ? _details.Chapters[CurrentChapterIndex].Id
            : string.Empty;

    public (NovelDetails Details, NovelChapter Chapter, bool IsIncognito)? GetPlaybackContext()
    {
        if (
            _details is null
            || CurrentChapterIndex < 0
            || CurrentChapterIndex >= _details.Chapters.Count
        )
        {
            return null;
        }

        return (_details, _details.Chapters[CurrentChapterIndex], IsIncognito);
    }

    [ObservableProperty]
    public partial bool CanGoPreviousChapter { get; set; }

    [ObservableProperty]
    public partial bool CanGoNextChapter { get; set; }

    [ObservableProperty]
    public partial bool IsSeparateWindow { get; set; }

    [ObservableProperty]
    public partial NovelChapterDocument? CurrentDocument { get; set; }

    [ObservableProperty]
    public partial int CurrentChapterIndex { get; set; } = -1;

    /// <summary>
    /// 请求正文视图渲染新章节并定位到指定锚点.
    /// </summary>
    public event EventHandler<NovelChapterRenderRequest>? ChapterLoaded;

    /// <summary>
    /// 请求正文视图翻页（-1 上一页，+1 下一页）.
    /// </summary>
    public event EventHandler<int>? TurnPageRequested;

    /// <summary>
    /// 右栏 Tab 列表初始化完成.
    /// </summary>
    public event EventHandler? SectionInitialized;

    /// <summary>
    /// 视图宿主全屏状态变更（同步给 WindowService）.
    /// </summary>
    public event EventHandler<bool>? FullScreenStateRequested;

    /// <summary>
    /// 仅作为无进度状态提示时用于构建最新锚点快照的回调（由 NovelReaderBody 注入）.
    /// </summary>
    public Func<(
        int ParagraphIndex,
        int CharOffset,
        string PreviewText
    )>? SnapshotAnchorFunc { get; set; }

    public NovelPageViewModel(
        INovelService novelService,
        INovelDownloadService novelDownloadService,
        INovelStoreService novelStoreService,
        IHistoryService historyService,
        IFavoriteService favoriteService,
        IPinService pinService,
        INavigationService navigationService,
        INotificationService notificationService,
        IWindowService windowService,
        ISettingsService settingsService,
        DispatcherQueue dispatcherQueue,
        ILoggerFactory loggerFactory
    )
        : base(settingsService)
    {
        _novelService = novelService;
        _novelDownloadService = novelDownloadService;
        _novelStoreService = novelStoreService;
        _historyService = historyService;
        _favoriteService = favoriteService;
        _pinService = pinService;
        _navigationService = navigationService;
        _notificationService = notificationService;
        _windowService = windowService;
        _dispatcherQueue = dispatcherQueue;
        _logger = loggerFactory.CreateLogger<NovelPageViewModel>();
        _localProgressDebouncer = new Debouncer(TimeSpan.FromMilliseconds(1000));

        SettingsVm = new NovelSettingsViewModel(settingsService, novelStoreService);
        CatalogSection = new NovelCatalogSectionViewModel(idx =>
            _ = LoadChapterAsync(idx, pushJumpBack: true)
        );
        DetailSection = new NovelInfoSectionViewModel(
            ToggleFavoriteAsync,
            SwitchToOnlineReadingAsync
        );
        BookmarkSection = new NovelBookmarkSectionViewModel(JumpToBookmark, DeleteBookmarkAsync);
        SameAuthorSection = new NovelListSectionViewModel(
            NovelSectionType.SameAuthor,
            Resources.NovelSameAuthor,
            Resources.NovelNoSameAuthor,
            (id, offset, ct) =>
                _novelService.GetSameAuthorNovelsAsync(id, offset, cancellationToken: ct),
            OpenAnotherNovel,
            _dispatcherQueue,
            _logger
        );
        SameCopyrightOwnerSection = new NovelListSectionViewModel(
            NovelSectionType.SameCopyrightOwner,
            Resources.NovelSameCopyrightOwner,
            Resources.NovelNoSameCopyrightOwner,
            (id, offset, ct) =>
                _novelService.GetSameCopyrightOwnerNovelsAsync(id, offset, cancellationToken: ct),
            OpenAnotherNovel,
            _dispatcherQueue,
            _logger
        );
        RelatedSection = new NovelListSectionViewModel(
            NovelSectionType.Related,
            Resources.NovelRelated,
            Resources.NovelNoRelated,
            async (id, _, ct) =>
                new PhoenixReadApi.NovelPage
                {
                    Items = await _novelService.GetRelatedNovelsAsync(id, ct),
                    HasMore = false,
                },
            OpenAnotherNovel,
            _dispatcherQueue,
            _logger
        );
        AdaptationSection = new NovelAdaptationSectionViewModel(
            _novelService,
            OpenAdaptation,
            _dispatcherQueue,
            _logger
        );

        Sections.Add(CatalogSection);
        Sections.Add(DetailSection);
        Sections.Add(BookmarkSection);
        Sections.Add(SameAuthorSection);
        Sections.Add(RelatedSection);
        Sections.Add(AdaptationSection);

        _novelStoreService.BookmarksChanged += OnBookmarksChanged;
        SelectInitialSection();
    }

    /// <inheritdoc/>
    protected override string GetPageKey() => nameof(Pages.Overlay.NovelPage);

    /// <inheritdoc/>
    protected override double GetDefaultNavColumnWidth() => 360d;

    /// <inheritdoc/>
    protected override double GetAutoHideWidthThreshold() => 900d;

    /// <inheritdoc/>
    protected override double GetAutoShowWidthThreshold() => 980d;

    public void SelectSection(INovelSectionViewModel section)
    {
        if (section == SelectedSection)
        {
            return;
        }

        SelectedSection = section;
        _settings.NovelPageLastSelectedSectionId = section.SectionType.ToString();

        switch (section)
        {
            case NovelListSectionViewModel listSection:
                _ = listSection.EnsureLoadedAsync();
                break;
            case NovelAdaptationSectionViewModel adaptationSection:
                _ = adaptationSection.EnsureLoadedAsync();
                break;
        }
    }

    public async Task InitializePageAsync(NovelNavigationArgs args)
    {
        if (args is null || string.IsNullOrWhiteSpace(args.NovelId))
        {
            return;
        }

        FlushCurrentProgressSnapshot();
        CancelAllPendingLoads();

        _pageCts = new CancellationTokenSource();
        CancellationToken ct = _pageCts.Token;

        _novelId = args.NovelId.Trim();
        _localEntry = args.LocalEntry;
        IsLocalMode = args.LocalEntry is not null;
        IsIncognito = args.IsIncognito;
        BookTitle = args.Title;
        ChapterTitle = string.Empty;
        IndicatorText = string.Empty;
        ProgressValue = 0;
        CurrentDocument = null;
        CurrentChapterIndex = -1;
        IsPageLoadFailed = false;
        IsChapterLoadFailed = false;
        IsPageLoading = true;
        _jumpBackTarget = null;
        HasJumpBack = false;
        _details = null;
        _bookmarks = [];
        _isDirtyForSync = false;

        DetailSection.Reset();
        DetailSection.IsLocalMode = IsLocalMode;
        DetailSection.CanSwitchToOnlineReading = IsLocalMode;
        if (args.Novel is not null)
        {
            DetailSection.ApplyNovel(args.Novel);
            UpdateSectionTabs(
                IsLocalMode,
                !string.IsNullOrWhiteSpace(args.Novel.CopyrightOwner)
            );
        }
        else
        {
            DetailSection.BookTitle = args.Title;
            DetailSection.CoverUri = args.CoverUri;
            UpdateSectionTabs(IsLocalMode, hasCopyrightOwner: false);
        }

        SameAuthorSection.Reset(_novelId);
        SameCopyrightOwnerSection.Reset(_novelId);
        RelatedSection.Reset(_novelId);
        AdaptationSection.Reset(_novelId);
        CatalogSection.SetChapters([], string.Empty);
        BookmarkSection.SetBookmarks([]);

        // 若上次停留在懒加载 Tab，重置后需重新触发加载
        try
        {
            Task<NovelDetails> detailsTask = _localEntry is not null
                ? Task.FromResult(_novelDownloadService.BuildLocalDetails(_localEntry))
                : _novelService.GetNovelDetailsAsync(_novelId, cancellationToken: ct);
            Task<IReadOnlyList<NovelBookmark>> bookmarksTask = _novelStoreService.GetBookmarksAsync(
                _novelId,
                ct
            );
            Task<NovelReadingProgress?> localProgressTask = _novelStoreService.GetProgressAsync(
                _novelId,
                ct
            );
            Task settingsTask = SettingsVm.LoadForNovelAsync(_novelId, ct);
            Task<bool> favTask = _localEntry is not null
                ? Task.FromResult(false)
                : _favoriteService.IsFavoritedAsync(_novelId, PhoenixContentType.Book, ct);
            Task<ProgressRecord?> remoteProgressTask =
                !IsLocalMode && !IsIncognito
                    ? _historyService.GetNovelProgressAsync(_novelId, ct)
                    : Task.FromResult<ProgressRecord?>(null);

            await Task.WhenAll(
                detailsTask,
                bookmarksTask,
                localProgressTask,
                settingsTask,
                favTask,
                remoteProgressTask
            );

            if (ct.IsCancellationRequested)
            {
                return;
            }

            NovelDetails details = await detailsTask;
            _details = details;
            BookTitle = !string.IsNullOrWhiteSpace(details.Novel.Title)
                ? details.Novel.Title
                : args.Title;
            DetailSection.ApplyNovel(details.Novel);
            DetailSection.DownloadDetails = details;
            DetailSection.IsFavorited = await favTask;
            UpdateSectionTabs(
                IsLocalMode,
                !string.IsNullOrWhiteSpace(details.Novel.CopyrightOwner)
            );
            OnPropertyChanged(nameof(TotalChapterCount));

            _bookmarks = [.. await bookmarksTask];
            BookmarkSection.SetBookmarks(_bookmarks);

            if (!IsLocalMode)
            {
                if (SelectedSection is NovelListSectionViewModel listSection)
                {
                    _ = listSection.EnsureLoadedAsync();
                }
                else if (SelectedSection is NovelAdaptationSectionViewModel adaptationSection)
                {
                    _ = adaptationSection.EnsureLoadedAsync();
                }
            }

            if (details.Chapters.Count == 0)
            {
                CatalogSection.SetChapters([], string.Empty);
                return;
            }

            (int startIndex, int startParagraph, int startOffset, string? restoredLabel) =
                ResolveInitialLocation(
                    details.Chapters,
                    args,
                    await localProgressTask,
                    await remoteProgressTask
                );

            CatalogSection.SetChapters(details.Chapters, details.Chapters[startIndex].Id);
            IsPageLoading = false;

            await LoadChapterAsync(startIndex, startParagraph, startOffset);

            if (!string.IsNullOrWhiteSpace(restoredLabel))
            {
                _notificationService.ShowInAppNotification(
                    string.Format(Resources.NovelRestoredProgressFormat, restoredLabel),
                    NotificationType.Information
                );
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"加载小说详情失败: novelId={_novelId}");
            IsPageLoadFailed = true;
        }
        finally
        {
            IsPageLoading = false;
        }
    }

    public async Task LoadChapterAsync(
        int chapterIndex,
        int initialParagraphIndex = 0,
        int initialCharOffset = 0,
        bool openAtLastPage = false,
        bool pushJumpBack = false,
        int transitionDirection = 0
    )
    {
        if (_details is null || chapterIndex < 0 || chapterIndex >= _details.Chapters.Count)
        {
            return;
        }

        if (
            pushJumpBack
            && CurrentChapterIndex >= 0
            && CurrentChapterIndex != chapterIndex
            && _details.Chapters.Count > 0
        )
        {
            (int ParagraphIndex, int CharOffset, string PreviewText) snap = CaptureAnchorSnapshot();
            _jumpBackTarget = (CurrentChapterIndex, snap.ParagraphIndex, snap.CharOffset);
            HasJumpBack = true;
        }

        // 切章前先持久化上一章进度
        if (CurrentChapterIndex >= 0 && CurrentChapterIndex != chapterIndex && _isDirtyForSync)
        {
            FlushCurrentProgressSnapshot();
        }

        _chapterCts?.Cancel();
        _chapterCts?.Dispose();
        _chapterCts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        CancellationToken ct = _chapterCts.Token;

        NovelChapter chapterMeta = _details.Chapters[chapterIndex];
        CurrentChapterIndex = chapterIndex;
        DetailSection.CurrentDownloadChapter = chapterMeta;
        ChapterTitle = NovelContentParser.FormatChapterDisplayTitle(
            chapterMeta.ChapterNumber,
            chapterMeta.Title
        );
        CanGoPreviousChapter = chapterIndex > 0;
        CanGoNextChapter = chapterIndex < _details.Chapters.Count - 1;
        CatalogSection.UpdateCurrentChapter(chapterMeta.Id);
        IsChapterLoadFailed = false;
        UpdateChapterBookmarkState();

        // 若内存已命中直接同步渲染，无闪烁
        NovelChapterContent? cached = _novelService.TryGetCachedChapterContent(
            _novelId,
            chapterMeta.Id
        );
        if (cached is null)
        {
            IsChapterLoading = true;
        }

        try
        {
            NovelChapterContent? content = cached;
            if (content is null && _localEntry is not null)
            {
                content = await _novelDownloadService.TryLoadLocalChapterAsync(
                    _localEntry,
                    chapterMeta.Id,
                    ct
                );
            }

            content ??= await _novelService.GetChapterContentAsync(_novelId, chapterMeta.Id, ct);
            if (ct.IsCancellationRequested || chapterIndex != CurrentChapterIndex)
            {
                return;
            }

            NovelChapterDocument doc = NovelContentParser.Parse(content, chapterMeta);
            CurrentDocument = doc;
            ChapterTitle = doc.Title;
            _currentParagraphIndex = Math.Max(0, initialParagraphIndex);
            _currentCharOffset = Math.Max(0, initialCharOffset);
            _currentPageIndex = 0;
            _totalPages = 1;
            _currentChapterProgressPercent = openAtLastPage ? 100d : 0d;
            UpdateIndicatorAndProgress();

            ChapterLoaded?.Invoke(
                this,
                new NovelChapterRenderRequest(
                    doc,
                    initialParagraphIndex,
                    initialCharOffset,
                    openAtLastPage,
                    transitionDirection
                )
            );

            _isDirtyForSync = true;
            ScheduleSaveProgress(forceOnline: true);
            SchedulePrefetchNeighbors(chapterIndex);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.ZLogError(
                ex,
                $"加载小说章节失败: novelId={_novelId}, chapterId={chapterMeta.Id}"
            );
            IsChapterLoadFailed = true;
        }
        finally
        {
            if (chapterIndex == CurrentChapterIndex)
            {
                IsChapterLoading = false;
            }
        }
    }

    public void UpdatePagedPosition(
        int pageIndex,
        int totalPages,
        int anchorParagraph,
        int anchorOffset
    )
    {
        _currentPageIndex = Math.Max(0, pageIndex);
        _totalPages = Math.Max(1, totalPages);
        _currentParagraphIndex = Math.Max(0, anchorParagraph);
        _currentCharOffset = Math.Max(0, anchorOffset);
        _currentChapterProgressPercent =
            _totalPages <= 1 ? 100d : (_currentPageIndex + 1d) / _totalPages * 100d;

        UpdateIndicatorAndProgress();
        _isDirtyForSync = true;
        ScheduleSaveProgress(forceOnline: false);
    }

    /// <summary>
    /// 供连续滚动模式无缝追加/前插章节使用.
    /// </summary>
    public async Task<(
        NovelChapterDocument Document,
        NovelChapter Meta
    )?> FetchChapterDocumentAsync(int chapterIndex, CancellationToken cancellationToken)
    {
        if (_details is null || chapterIndex < 0 || chapterIndex >= _details.Chapters.Count)
        {
            return null;
        }

        NovelChapter meta = _details.Chapters[chapterIndex];
        NovelChapterContent? content = _novelService.TryGetCachedChapterContent(_novelId, meta.Id);
        if (content is null && _localEntry is not null)
        {
            content = await _novelDownloadService.TryLoadLocalChapterAsync(
                _localEntry,
                meta.Id,
                cancellationToken
            );
        }

        content ??= await _novelService.GetChapterContentAsync(
            _novelId,
            meta.Id,
            cancellationToken
        );
        return (NovelContentParser.Parse(content, meta), meta);
    }

    /// <summary>
    /// 连续滚动时同步当前视口所在章节状态（不触发整页重绘）.
    /// </summary>
    public void UpdateActiveScrollChapter(
        int chapterIndex,
        NovelChapterDocument document,
        double chapterRatio,
        int anchorParagraph,
        int anchorOffset
    )
    {
        if (_details is null || chapterIndex < 0 || chapterIndex >= _details.Chapters.Count)
        {
            return;
        }

        bool chapterChanged = chapterIndex != CurrentChapterIndex;
        if (chapterChanged)
        {
            NovelChapter meta = _details.Chapters[chapterIndex];
            CurrentChapterIndex = chapterIndex;
            CurrentDocument = document;
            DetailSection.CurrentDownloadChapter = meta;
            ChapterTitle = document.Title;
            CanGoPreviousChapter = chapterIndex > 0;
            CanGoNextChapter = chapterIndex < _details.Chapters.Count - 1;
            CatalogSection.UpdateCurrentChapter(meta.Id);
            UpdateChapterBookmarkState();
            SchedulePrefetchNeighbors(chapterIndex);
        }

        _currentChapterProgressPercent = Math.Clamp(chapterRatio * 100d, 0d, 100d);
        _currentParagraphIndex = Math.Max(0, anchorParagraph);
        _currentCharOffset = Math.Max(0, anchorOffset);
        UpdateIndicatorAndProgress();
        _isDirtyForSync = true;
        ScheduleSaveProgress(forceOnline: chapterChanged);
    }

    public void UpdateScrollPosition(double chapterRatio, int anchorParagraph, int anchorOffset)
    {
        _currentChapterProgressPercent = Math.Clamp(chapterRatio * 100d, 0d, 100d);
        _currentParagraphIndex = Math.Max(0, anchorParagraph);
        _currentCharOffset = Math.Max(0, anchorOffset);

        UpdateIndicatorAndProgress();
        _isDirtyForSync = true;
        ScheduleSaveProgress(forceOnline: false);
    }

    [RelayCommand]
    private async Task RetryLoadPageAsync()
    {
        if (!string.IsNullOrWhiteSpace(_novelId))
        {
            await InitializePageAsync(
                new NovelNavigationArgs(
                    _novelId,
                    BookTitle,
                    DetailSection.CoverUri,
                    _details?.Novel,
                    IsIncognito: IsIncognito
                )
            );
        }
    }

    [RelayCommand]
    private async Task RetryLoadChapterAsync()
    {
        if (CurrentChapterIndex >= 0)
        {
            await LoadChapterAsync(CurrentChapterIndex, _currentParagraphIndex, _currentCharOffset);
        }
    }

    [RelayCommand]
    private void PreviousAction() => TurnPageRequested?.Invoke(this, -1);

    [RelayCommand]
    private void NextAction() => TurnPageRequested?.Invoke(this, 1);

    [RelayCommand]
    private Task PreviousChapterAsync() => GoToPreviousChapterAsync(openAtLastPage: false);

    [RelayCommand]
    private Task NextChapterAsync() => GoToNextChapterAsync();

    public async Task GoToPreviousChapterAsync(bool openAtLastPage = true)
    {
        if (CurrentChapterIndex > 0)
        {
            await LoadChapterAsync(
                CurrentChapterIndex - 1,
                openAtLastPage: openAtLastPage,
                transitionDirection: -1
            );
        }
        else
        {
            _notificationService.ShowInAppNotification(
                Resources.NovelFirstChapterTip,
                NotificationType.Information
            );
        }
    }

    public async Task GoToNextChapterAsync()
    {
        if (_details is not null && CurrentChapterIndex < _details.Chapters.Count - 1)
        {
            await LoadChapterAsync(CurrentChapterIndex + 1, transitionDirection: 1);
        }
        else
        {
            _notificationService.ShowInAppNotification(
                Resources.NovelLastChapterTip,
                NotificationType.Information
            );
        }
    }

    [RelayCommand]
    private async Task ToggleBookmarkAsync()
    {
        if (
            _details is null
            || CurrentChapterIndex < 0
            || CurrentChapterIndex >= _details.Chapters.Count
        )
        {
            return;
        }

        NovelChapter chapter = _details.Chapters[CurrentChapterIndex];
        NovelBookmark? existing = _bookmarks.FirstOrDefault(b =>
            string.Equals(b.ChapterId, chapter.Id, StringComparison.Ordinal)
        );
        if (existing is not null)
        {
            await _novelStoreService.RemoveBookmarkAsync(_novelId, existing.Id);
            _notificationService.ShowInAppNotification(
                Resources.NovelBookmarkRemoved,
                NotificationType.Information
            );
            return;
        }

        (int ParagraphIndex, int CharOffset, string PreviewText) snap = CaptureAnchorSnapshot();
        NovelBookmark bookmark = new()
        {
            Id = $"{_novelId}_{chapter.Id}_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            NovelId = _novelId,
            ChapterId = chapter.Id,
            ChapterNumber = chapter.ChapterNumber,
            ChapterTitle = ChapterTitle,
            ParagraphIndex = snap.ParagraphIndex,
            CharOffset = snap.CharOffset,
            PreviewText = snap.PreviewText,
            CreatedAtUnixMilliseconds = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        };
        await _novelStoreService.AddBookmarkAsync(bookmark);
        _notificationService.ShowInAppNotification(
            Resources.NovelBookmarkAdded,
            NotificationType.Success
        );
    }

    [RelayCommand]
    private void JumpBack()
    {
        if (_jumpBackTarget is not { } target)
        {
            return;
        }

        _jumpBackTarget = null;
        HasJumpBack = false;
        _ = LoadChapterAsync(target.ChapterIndex, target.ParagraphIndex, target.CharOffset);
    }

    [RelayCommand]
    private void DismissJumpBack()
    {
        _jumpBackTarget = null;
        HasJumpBack = false;
    }

    [RelayCommand]
    private void ToggleFullScreen()
    {
        if (IsFullScreen)
        {
            ExitFullScreen();
        }
        else
        {
            if (IsFullWindow)
            {
                IsFullWindow = false;
                _windowService.ExitOverlap();
            }
            else if (IsCompactOverlay)
            {
                IsCompactOverlay = false;
                _windowService.ExitCompactOverlay();
            }

            IsFullScreen = true;
            OnPropertyChanged(nameof(IsAnySpecialWindowMode));
            FullScreenStateRequested?.Invoke(this, true);
            _windowService.EnterFullScreen();
        }
    }

    public void ExitFullScreen()
    {
        if (!IsFullScreen)
        {
            return;
        }

        IsFullScreen = false;
        OnPropertyChanged(nameof(IsAnySpecialWindowMode));
        FullScreenStateRequested?.Invoke(this, false);
        _windowService.ExitFullScreen();
    }

    [RelayCommand]
    private void ToggleFullWindow()
    {
        if (IsFullWindow)
        {
            ExitFullWindow();
        }
        else
        {
            if (IsFullScreen)
            {
                IsFullScreen = false;
                _windowService.ExitFullScreen();
            }
            else if (IsCompactOverlay)
            {
                IsCompactOverlay = false;
                _windowService.ExitCompactOverlay();
            }

            IsFullWindow = true;
            OnPropertyChanged(nameof(IsAnySpecialWindowMode));
            _windowService.EnterOverlap();
        }
    }

    public void ExitFullWindow()
    {
        if (!IsFullWindow)
        {
            return;
        }

        IsFullWindow = false;
        OnPropertyChanged(nameof(IsAnySpecialWindowMode));
        _windowService.ExitOverlap();
    }

    [RelayCommand]
    private void ToggleCompactOverlay()
    {
        if (IsCompactOverlay)
        {
            ExitCompactOverlay();
        }
        else
        {
            if (IsFullScreen)
            {
                IsFullScreen = false;
                _windowService.ExitFullScreen();
            }
            else if (IsFullWindow)
            {
                IsFullWindow = false;
                _windowService.ExitOverlap();
            }

            IsCompactOverlay = true;
            IsNavColumnHidden = true;
            OnPropertyChanged(nameof(IsAnySpecialWindowMode));
            _windowService.EnterCompactOverlay();
        }
    }

    public void ExitCompactOverlay()
    {
        if (!IsCompactOverlay)
        {
            return;
        }

        IsCompactOverlay = false;
        OnPropertyChanged(nameof(IsAnySpecialWindowMode));
        _windowService.ExitCompactOverlay();
    }

    public void ExitCurrentWindowMode()
    {
        if (IsFullScreen)
        {
            ExitFullScreen();
        }
        else if (IsFullWindow)
        {
            ExitFullWindow();
        }
        else if (IsCompactOverlay)
        {
            ExitCompactOverlay();
        }
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (string.IsNullOrWhiteSpace(_novelId))
        {
            return;
        }

        FlushCurrentProgressSnapshot();
        string? chapterId =
            _details is not null
            && CurrentChapterIndex >= 0
            && CurrentChapterIndex < _details.Chapters.Count
                ? _details.Chapters[CurrentChapterIndex].Id
                : null;
        NovelNavigationArgs args = new(
            _novelId,
            BookTitle,
            DetailSection.CoverUri,
            _details?.Novel,
            chapterId,
            IsIncognito: IsIncognito
        );
        StandaloneWindow.OpenNovel(args);
    }

    [RelayCommand]
    private async Task PinAsync()
    {
        if (string.IsNullOrWhiteSpace(_novelId))
        {
            return;
        }

        await _pinService.PinAsync(
            new PhoenixReadCopilot.Core.Models.Pin.PinItem(
                _novelId,
                BookTitle,
                DetailSection.CoverUri?.ToString() ?? string.Empty,
                PinType.Book
            )
        );
        _notificationService.ShowInAppNotification(Resources.Fixed, NotificationType.Success);
    }

    [RelayCommand]
    private void CopyBookTitle() => CopyText(BookTitle);

    [RelayCommand]
    private void CopyChapterTitle() => CopyText(ChapterTitle);

    [RelayCommand]
    private void CopyChapterContent()
    {
        if (CurrentDocument is null)
        {
            return;
        }

        string text = string.Join(
            Environment.NewLine + Environment.NewLine,
            CurrentDocument.Paragraphs.Select(p => p.Text)
        );
        CopyText($"{CurrentDocument.Title}{Environment.NewLine}{Environment.NewLine}{text}");
    }

    public void Clean()
    {
        FlushCurrentProgressSnapshot();
        CancelAllPendingLoads();
        ExitCurrentWindowMode();
    }

    private void UpdateSectionTabs(bool isLocalMode, bool hasCopyrightOwner)
    {
        List<INovelSectionViewModel> desired =
        [
            CatalogSection,
            DetailSection,
            BookmarkSection,
        ];
        if (!isLocalMode)
        {
            desired.Add(SameAuthorSection);
            if (hasCopyrightOwner)
            {
                desired.Add(SameCopyrightOwnerSection);
            }

            desired.Add(RelatedSection);
            desired.Add(AdaptationSection);
        }

        if (Sections.SequenceEqual(desired))
        {
            return;
        }

        if (SelectedSection is null || !desired.Contains(SelectedSection))
        {
            SelectedSection = CatalogSection;
        }

        Sections.Clear();
        foreach (INovelSectionViewModel section in desired)
        {
            Sections.Add(section);
        }

        SectionInitialized?.Invoke(this, EventArgs.Empty);
    }

    private async Task SwitchToOnlineReadingAsync()
    {
        if (!IsLocalMode || string.IsNullOrWhiteSpace(_novelId))
        {
            return;
        }

        try
        {
            NovelDetails online = await _novelService.GetNovelDetailsAsync(
                _novelId,
                forceRefresh: true
            );
            string? chapterId =
                _details is not null
                && CurrentChapterIndex >= 0
                && CurrentChapterIndex < _details.Chapters.Count
                    ? _details.Chapters[CurrentChapterIndex].Id
                    : null;
            await InitializePageAsync(
                NovelNavigationArgs.FromNovel(
                    online.Novel,
                    initialChapterId: chapterId,
                    isIncognito: IsIncognito
                )
            );
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"切换小说在线阅读失败: novelId={_novelId}");
            _notificationService.ShowInAppNotification(
                Resources.NovelOnlineReadingUnavailable,
                NotificationType.Warning
            );
        }
    }

    private async Task ToggleFavoriteAsync()
    {
        if (string.IsNullOrWhiteSpace(_novelId))
        {
            return;
        }

        bool nextState = !DetailSection.IsFavorited;
        bool ok = await _favoriteService.SetFavoriteAsync(
            FavoriteTarget.FromNovel(_novelId),
            nextState,
            _details?.Novel
        );
        if (ok)
        {
            DetailSection.IsFavorited = nextState;
            _notificationService.ShowInAppNotification(
                nextState ? Resources.AddFavoriteSucceed : Resources.CancelFavoriteSucceed,
                NotificationType.Success
            );
        }
        else
        {
            _notificationService.ShowInAppNotification(
                Resources.FavoriteFailed,
                NotificationType.Error
            );
        }
    }

    private void JumpToBookmark(NovelBookmark bookmark)
    {
        if (_details is null)
        {
            return;
        }

        int idx = -1;
        for (int i = 0; i < _details.Chapters.Count; i++)
        {
            if (
                string.Equals(_details.Chapters[i].Id, bookmark.ChapterId, StringComparison.Ordinal)
            )
            {
                idx = i;
                break;
            }
        }

        if (idx >= 0)
        {
            _ = LoadChapterAsync(
                idx,
                bookmark.ParagraphIndex,
                bookmark.CharOffset,
                pushJumpBack: true
            );
        }
    }

    private async Task DeleteBookmarkAsync(NovelBookmark bookmark)
    {
        await _novelStoreService.RemoveBookmarkAsync(_novelId, bookmark.Id);
        _notificationService.ShowInAppNotification(
            Resources.NovelBookmarkRemoved,
            NotificationType.Information
        );
    }

    private void OpenAnotherNovel(Novel novel)
    {
        if (string.IsNullOrWhiteSpace(novel.Id))
        {
            return;
        }

        _ = InitializePageAsync(NovelNavigationArgs.FromNovel(novel, isIncognito: IsIncognito));
    }

    private void OpenAdaptation(NovelAdaptationItem item)
    {
        if (item.Value is Drama { Id.Length: > 0 } drama)
        {
            if (IsFullScreen)
            {
                ExitFullScreen();
            }

            _navigationService.NavigateToOver(
                typeof(VideoPlayerPage),
                PlayableMedia.FromDrama(drama) with
                {
                    IsIncognito = IsIncognito,
                }
            );
            return;
        }

        if (item.Value is Audiobook { Id.Length: > 0 } audiobook)
        {
            if (IsFullScreen)
            {
                ExitFullScreen();
            }

            _navigationService.NavigateToOver(
                typeof(AudiobookPage),
                AudiobookNavigationArgs.FromAudiobook(audiobook, isIncognito: IsIncognito)
            );
            return;
        }

        _notificationService.ShowInAppNotification(
            Resources.NovelAudiobookNotSupported,
            NotificationType.Information
        );
    }

    private void OnBookmarksChanged(object? sender, string novelId)
    {
        if (!string.Equals(novelId, _novelId, StringComparison.Ordinal))
        {
            return;
        }

        _ = RefreshBookmarksAsync();
    }

    private async Task RefreshBookmarksAsync()
    {
        IReadOnlyList<NovelBookmark> latest = await _novelStoreService.GetBookmarksAsync(_novelId);
        _dispatcherQueue.TryEnqueue(() =>
        {
            _bookmarks = [.. latest];
            BookmarkSection.SetBookmarks(_bookmarks);
            UpdateChapterBookmarkState();
        });
    }

    private void UpdateChapterBookmarkState()
    {
        if (
            _details is null
            || CurrentChapterIndex < 0
            || CurrentChapterIndex >= _details.Chapters.Count
        )
        {
            IsCurrentChapterBookmarked = false;
            return;
        }

        string cid = _details.Chapters[CurrentChapterIndex].Id;
        IsCurrentChapterBookmarked = _bookmarks.Any(b =>
            string.Equals(b.ChapterId, cid, StringComparison.Ordinal)
        );
    }

    private void UpdateIndicatorAndProgress()
    {
        int totalChapters = _details?.Chapters.Count ?? 0;
        if (SettingsVm.ActiveSettings.Mode == NovelReaderMode.Paged)
        {
            IndicatorText = string.Format(
                Resources.NovelPageIndicatorFormat,
                _currentPageIndex + 1,
                _totalPages
            );
            ProgressValue = _totalPages <= 1 ? 100d : (_currentPageIndex + 1d) / _totalPages * 100d;
        }
        else if (totalChapters > 0)
        {
            IndicatorText = string.Format(
                Resources.NovelScrollProgressFormat,
                CurrentChapterIndex + 1,
                (int)Math.Round(_currentChapterProgressPercent)
            );
            ProgressValue = _currentChapterProgressPercent;
        }
        else
        {
            IndicatorText = string.Empty;
            ProgressValue = 0;
        }
    }

    private (int Index, int Paragraph, int Offset, string? Label) ResolveInitialLocation(
        IReadOnlyList<NovelChapter> chapters,
        NovelNavigationArgs args,
        NovelReadingProgress? local,
        ProgressRecord? remote
    )
    {
        if (!args.PreferSavedProgress)
        {
            if (!string.IsNullOrWhiteSpace(args.InitialChapterId))
            {
                int idx = FindChapterIndex(chapters, args.InitialChapterId);
                if (idx >= 0)
                {
                    return (idx, 0, 0, null);
                }
            }

            if (args.InitialChapterNumber is > 0)
            {
                int idx = Math.Clamp(args.InitialChapterNumber.Value - 1, 0, chapters.Count - 1);
                return (idx, 0, 0, null);
            }
        }

        NovelReadingProgress? chosenLocal = local;
        if (
            remote is not null
            && !string.IsNullOrWhiteSpace(remote.ChapterId)
            && (
                chosenLocal is null
                || remote.UpdatedAtUnixMilliseconds > chosenLocal.UpdatedAtUnixMilliseconds
            )
        )
        {
            int remoteIdx = FindChapterIndex(chapters, remote.ChapterId);
            if (remoteIdx >= 0)
            {
                int para = remote.Position?.StartElementIndex ?? 0;
                int offset = remote.Position?.StartElementOffset ?? 0;
                string title = NovelContentParser.FormatChapterDisplayTitle(
                    chapters[remoteIdx].ChapterNumber,
                    chapters[remoteIdx].Title
                );
                return (remoteIdx, Math.Max(0, para), Math.Max(0, offset), title);
            }
        }

        if (chosenLocal is not null && !string.IsNullOrWhiteSpace(chosenLocal.ChapterId))
        {
            int localIdx = FindChapterIndex(chapters, chosenLocal.ChapterId);
            if (localIdx >= 0)
            {
                string title = NovelContentParser.FormatChapterDisplayTitle(
                    chapters[localIdx].ChapterNumber,
                    chapters[localIdx].Title
                );
                return (
                    localIdx,
                    Math.Max(0, chosenLocal.ParagraphIndex),
                    Math.Max(0, chosenLocal.CharOffset),
                    title
                );
            }
        }

        if (!string.IsNullOrWhiteSpace(args.InitialChapterId))
        {
            int idx = FindChapterIndex(chapters, args.InitialChapterId);
            if (idx >= 0)
            {
                return (idx, 0, 0, null);
            }
        }

        if (args.InitialChapterNumber is > 0)
        {
            int idx = Math.Clamp(args.InitialChapterNumber.Value - 1, 0, chapters.Count - 1);
            return (idx, 0, 0, null);
        }

        return (0, 0, 0, null);
    }

    private static int FindChapterIndex(IReadOnlyList<NovelChapter> chapters, string chapterId)
    {
        for (int i = 0; i < chapters.Count; i++)
        {
            if (string.Equals(chapters[i].Id, chapterId, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private void ScheduleSaveProgress(bool forceOnline)
    {
        if (IsIncognito || _details is null || CurrentChapterIndex < 0)
        {
            return;
        }

        NovelReadingProgress progress = BuildProgressSnapshot();
        _ = _localProgressDebouncer.RunAsync(() => _novelStoreService.SaveProgressAsync(progress));

        long nowTicks = Environment.TickCount64;
        if (
            forceOnline
            || nowTicks - Interlocked.Read(ref _lastOnlineSyncTicks)
                >= (long)OnlineSyncInterval.TotalMilliseconds
        )
        {
            Interlocked.Exchange(ref _lastOnlineSyncTicks, nowTicks);
            _ = ReportOnlineProgressAsync(progress);
        }
    }

    private void FlushCurrentProgressSnapshot()
    {
        if (IsIncognito || !_isDirtyForSync || _details is null || CurrentChapterIndex < 0)
        {
            return;
        }

        _isDirtyForSync = false;
        NovelReadingProgress progress = BuildProgressSnapshot();
        _ = _novelStoreService.SaveProgressAsync(progress);
        _ = ReportOnlineProgressAsync(progress);
    }

    private async Task ReportOnlineProgressAsync(NovelReadingProgress progress)
    {
        if (IsIncognito || _details is null)
        {
            return;
        }

        // 本地离线阅读同样写入历史索引（IsLocal = true），但不发起在线上报
        bool reportOnline = !IsLocalMode;
        try
        {
            await _historyService.ReportNovelHistoryAsync(
                novelId: progress.NovelId,
                chapterId: progress.ChapterId,
                chapterIndex: Math.Max(0, progress.ChapterNumber - 1),
                chapterProgressPercent: progress.ChapterProgressPercent,
                overallProgressRate: progress.OverallProgressRate,
                paragraphIndex: progress.ParagraphIndex,
                paragraphOffset: progress.CharOffset,
                novel: _details.Novel,
                reportOnline: reportOnline
            );
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"上报小说阅读进度失败: novelId={progress.NovelId}");
        }
    }

    private NovelReadingProgress BuildProgressSnapshot()
    {
        IReadOnlyList<NovelChapter> chapters = _details!.Chapters;
        int safeIdx = Math.Clamp(CurrentChapterIndex, 0, Math.Max(0, chapters.Count - 1));
        NovelChapter ch = chapters[safeIdx];
        double overallProgressRate =
            chapters.Count > 0
                ? (safeIdx + (_currentChapterProgressPercent / 100d)) / chapters.Count
                : 0d;

        return new NovelReadingProgress
        {
            NovelId = _novelId,
            ChapterId = ch.Id,
            ChapterNumber = safeIdx + 1,
            ChapterTitle = ChapterTitle,
            ParagraphIndex = _currentParagraphIndex,
            CharOffset = _currentCharOffset,
            ChapterProgressPercent = _currentChapterProgressPercent,
            OverallProgressRate = Math.Clamp(overallProgressRate, 0d, 1d),
            UpdatedAtUnixMilliseconds = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        };
    }

    private void SchedulePrefetchNeighbors(int chapterIndex)
    {
        if (IsLocalMode || _details is null)
        {
            return;
        }

        _prefetchCts?.Cancel();
        _prefetchCts?.Dispose();
        _prefetchCts = new CancellationTokenSource();
        CancellationToken ct = _prefetchCts.Token;

        List<string> ids = [];
        for (int i = 1; i <= 3; i++)
        {
            if (chapterIndex + i < _details.Chapters.Count)
            {
                ids.Add(_details.Chapters[chapterIndex + i].Id);
            }
        }

        if (chapterIndex - 1 >= 0)
        {
            ids.Add(_details.Chapters[chapterIndex - 1].Id);
        }

        if (ids.Count == 0)
        {
            return;
        }

        string novelId = _novelId;
        _ = Task.Run(
            async () =>
            {
                try
                {
                    // 延迟预加载，避免与当前章紧贴连发触发服务端批接口截断
                    await Task.Delay(900, ct);
                    await _novelService.PrefetchChaptersAsync(novelId, ids, ct);
                }
                catch (OperationCanceledException) { }
            },
            ct
        );
    }

    private (int ParagraphIndex, int CharOffset, string PreviewText) CaptureAnchorSnapshot()
    {
        if (SnapshotAnchorFunc is not null)
        {
            return SnapshotAnchorFunc();
        }

        string preview = CurrentDocument is { Paragraphs.Count: > 0 }
            ? CurrentDocument
                .Paragraphs[
                    Math.Clamp(_currentParagraphIndex, 0, CurrentDocument.Paragraphs.Count - 1)
                ]
                .Text
            : ChapterTitle;
        if (preview.Length > 60)
        {
            preview = preview[..60] + "…";
        }

        return (_currentParagraphIndex, _currentCharOffset, preview);
    }

    private void SelectInitialSection()
    {
        string lastId = _settings.NovelPageLastSelectedSectionId;
        NovelSectionType targetType = NovelSectionType.Catalog;
        if (!string.IsNullOrEmpty(lastId) && Enum.TryParse(lastId, out NovelSectionType parsed))
        {
            targetType = parsed;
        }

        SelectedSection = Sections.FirstOrDefault(s => s.SectionType == targetType)
            ?? CatalogSection;
        SectionInitialized?.Invoke(this, EventArgs.Empty);
    }

    private void CopyText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        DataPackage package = new();
        package.SetText(text);
        Clipboard.SetContent(package);
        _notificationService.ShowInAppNotification(Resources.NovelCopied, NotificationType.Success);
    }

    private void CancelAllPendingLoads()
    {
        _pageCts?.Cancel();
        _pageCts?.Dispose();
        _pageCts = null;

        _chapterCts?.Cancel();
        _chapterCts?.Dispose();
        _chapterCts = null;

        _prefetchCts?.Cancel();
        _prefetchCts?.Dispose();
        _prefetchCts = null;
    }
}

/// <summary>
/// 章节渲染请求参数.
/// </summary>
internal sealed record NovelChapterRenderRequest(
    NovelChapterDocument Document,
    int InitialParagraphIndex,
    int InitialCharOffset,
    bool OpenAtLastPage,
    int TransitionDirection = 0
);
