using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using PhoenixReadApi;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.Windows;
using Windows.ApplicationModel.DataTransfer;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 漫画阅读视口单张图片切片视图模型.
/// </summary>
internal sealed partial class ComicReaderSlotViewModel : ObservableObject
{
    public int ChapterIndex { get; set; }
    public string ChapterId { get; set; } = string.Empty;
    public int ChapterNumber { get; set; }
    public string ChapterTitle { get; set; } = string.Empty;
    public int ImageIndex { get; set; }
    public int ImageCount { get; set; }
    public int RawWidth { get; set; } = 800;
    public int RawHeight { get; set; } = 1422;
    public ComicChapterContent? OnlineChapter { get; set; }
    public ComicImage? OnlineImage { get; set; }
    public string? LocalImagePath { get; set; }

    [ObservableProperty]
    public partial double DisplayWidth { get; set; } = 800d;

    [ObservableProperty]
    public partial double DisplayHeight { get; set; } = 1422d;

    [ObservableProperty]
    public partial Thickness SliceMargin { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool IsFailed { get; set; }
}

/// <summary>
/// 漫画已加载的话次切片包.
/// </summary>
internal sealed record ComicChapterPayload(
    int ChapterIndex,
    ComicChapter Chapter,
    IReadOnlyList<ComicReaderSlotViewModel> Slices
);

/// <summary>
/// 漫画阅读器页面协调器视图模型.
/// </summary>
internal sealed partial class ComicPageViewModel : LayoutPageViewModelBase
{
    private static readonly TimeSpan OnlineSyncInterval = TimeSpan.FromSeconds(30);

    private readonly IComicService _comicService;
    private readonly IComicDownloadService _comicDownloadService;
    private readonly IComicStoreService _comicStoreService;
    private readonly IHistoryService _historyService;
    private readonly IFavoriteService _favoriteService;
    private readonly IPinService _pinService;
    private readonly INavigationService _navigationService;
    private readonly INotificationService _notificationService;
    private readonly IWindowService _windowService;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly ILogger<ComicPageViewModel> _logger;
    private readonly Debouncer _localProgressDebouncer;

    private CancellationTokenSource? _pageCts;
    private CancellationTokenSource? _thumbnailCts;
    private CancellationTokenSource? _prefetchCts;
    private ComicDetails? _details;
    private LocalLibraryEntry? _localEntry;
    private string _comicId = string.Empty;
    private long _lastOnlineSyncTicks;
    private List<ComicBookmark> _bookmarks = [];
    private int _currentImageIndex;
    private int _currentImageCount;
    private double _currentChapterProgressPercent;
    private bool _isDirtyForSync;
    private bool _isCleaned;
    private (int ChapterIndex, int ImageIndex)? _pendingJumpTarget;
    private float? _pendingCloudPageRate;

    public IComicService ComicService => _comicService;
    public ComicSettingsViewModel SettingsVm { get; }
    public ComicCatalogSectionViewModel CatalogSection { get; }
    public ComicInfoSectionViewModel DetailSection { get; }
    public ComicBookmarkSectionViewModel BookmarkSection { get; }
    public ComicRecommendedSectionViewModel RecommendedSection { get; }
    public ComicRelatedNovelSectionViewModel RelatedNovelSection { get; }

    public ObservableCollection<IComicSectionViewModel> Sections { get; } = [];

    [ObservableProperty]
    public partial IComicSectionViewModel? SelectedSection { get; set; }

    [ObservableProperty]
    public partial string ComicTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ChapterTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string IndicatorText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string BottomIndicatorText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double ProgressValue { get; set; }

    [ObservableProperty]
    public partial int SliderImageNumber { get; set; } = 1;

    [ObservableProperty]
    public partial int SliderImageMax { get; set; } = 1;

    [ObservableProperty]
    public partial bool IsIncognito { get; set; }

    [ObservableProperty]
    public partial bool IsPageLoading { get; set; }

    [ObservableProperty]
    public partial bool IsPageLoadFailed { get; set; }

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
    public partial bool IsSeparateWindow { get; set; }

    public bool IsAnySpecialWindowMode => IsFullScreen || IsFullWindow || IsCompactOverlay;
    public int TotalChapterCount => _details?.Chapters.Count ?? 0;
    public int CurrentChapterIndex { get; private set; }
    public int CurrentImageIndex => _currentImageIndex;
    public int CurrentImageCount => _currentImageCount;
    public string ComicId => _comicId;

    public event EventHandler? SectionInitialized;
    public event EventHandler<(int ChapterIndex, int ImageIndex)>? JumpToChapterRequested;
    public event EventHandler<int>? JumpToImageInCurrentChapterRequested;
    public event EventHandler<double>? ScrollByViewportRequested;
    public event EventHandler? ResetViewportRequested;

    public ComicPageViewModel(
        IComicService comicService,
        IComicDownloadService comicDownloadService,
        IComicStoreService comicStoreService,
        IHistoryService historyService,
        IFavoriteService favoriteService,
        IPinService pinService,
        INavigationService navigationService,
        INotificationService notificationService,
        IWindowService windowService,
        ISettingsService settingsService,
        DispatcherQueue dispatcherQueue,
        ILogger<ComicPageViewModel> logger
    )
        : base(settingsService)
    {
        _comicService = comicService;
        _comicDownloadService = comicDownloadService;
        _comicStoreService = comicStoreService;
        _historyService = historyService;
        _favoriteService = favoriteService;
        _pinService = pinService;
        _navigationService = navigationService;
        _notificationService = notificationService;
        _windowService = windowService;
        _dispatcherQueue = dispatcherQueue;
        _logger = logger;
        _localProgressDebouncer = new Debouncer(TimeSpan.FromMilliseconds(800));

        SettingsVm = new ComicSettingsViewModel(settingsService, comicStoreService);
        SettingsVm.CatalogThumbnailChanged += OnCatalogThumbnailSettingChanged;

        CatalogSection = new ComicCatalogSectionViewModel(index =>
            JumpToChapterRequested?.Invoke(this, (index, 0))
        );
        DetailSection = new ComicInfoSectionViewModel(
            ToggleFavoriteAsync,
            SwitchToOnlineReadingAsync
        );
        BookmarkSection = new ComicBookmarkSectionViewModel(
            bookmark => JumpToBookmark(bookmark),
            DeleteBookmarkAsync
        );
        RecommendedSection = new ComicRecommendedSectionViewModel(OpenAnotherComic);
        RelatedNovelSection = new ComicRelatedNovelSectionViewModel(OpenRelatedNovel);

        Sections.Add(CatalogSection);
        Sections.Add(DetailSection);
        Sections.Add(BookmarkSection);
        Sections.Add(RecommendedSection);
        Sections.Add(RelatedNovelSection);
        SelectedSection = CatalogSection;
        SectionInitialized?.Invoke(this, EventArgs.Empty);

        _comicStoreService.BookmarksChanged += OnBookmarksChanged;
    }

    protected override string GetPageKey() => nameof(ComicPage);

    public async Task InitializePageAsync(ComicNavigationArgs args)
    {
        CancelAll();
        ResetViewportRequested?.Invoke(this, EventArgs.Empty);

        _comicId = args.ComicId;
        _localEntry = args.LocalEntry;
        IsLocalMode = args.LocalEntry is not null;
        IsIncognito = args.IsIncognito;
        ComicTitle = args.Title;
        ChapterTitle = string.Empty;
        IndicatorText = string.Empty;
        BottomIndicatorText = string.Empty;
        ProgressValue = 0;
        SliderImageNumber = 1;
        SliderImageMax = 1;
        CurrentChapterIndex = 0;
        _currentImageIndex = 0;
        _currentImageCount = 0;
        _currentChapterProgressPercent = 0;
        _isDirtyForSync = false;
        _details = null;
        _bookmarks = [];
        IsCurrentChapterBookmarked = false;
        IsPageLoadFailed = false;
        IsPageLoading = true;
        DetailSection.Reset();
        DetailSection.IsLocalMode = IsLocalMode;
        DetailSection.CanSwitchToOnlineReading =
            IsLocalMode && !string.IsNullOrWhiteSpace(_comicId);
        RecommendedSection.Clear();
        RelatedNovelSection.Clear();
        UpdateSectionTabs(IsLocalMode);
        SelectedSection = CatalogSection;

        _pageCts = new CancellationTokenSource();
        CancellationToken ct = _pageCts.Token;

        try
        {
            await SettingsVm.LoadForComicAsync(_comicId, ct);

            ComicDetails details;
            if (_localEntry is not null)
            {
                details = _comicDownloadService.BuildLocalDetails(_localEntry);
            }
            else
            {
                details = await _comicService.GetComicDetailsAsync(_comicId, false, ct);
            }

            if (ct.IsCancellationRequested)
            {
                return;
            }

            _details = details;
            ComicTitle = !string.IsNullOrWhiteSpace(details.Comic.Title)
                ? details.Comic.Title
                : args.Title;
            DetailSection.ApplyComic(details.Comic);
            DetailSection.DownloadDetails = details;
            DetailSection.IsLocalMode = IsLocalMode;
            DetailSection.CanSwitchToOnlineReading =
                IsLocalMode && !string.IsNullOrWhiteSpace(_comicId);
            RecommendedSection.SetComics(details.RecommendedComics);
            RelatedNovelSection.SetNovels(details.RelatedNovels);

            await LoadBookmarksAsync(ct);

            (int startChapterIdx, int startImageIdx, bool restored) =
                await ResolveStartPositionAsync(args, details, ct);

            string currentId =
                details.Chapters.Count > 0
                && startChapterIdx >= 0
                && startChapterIdx < details.Chapters.Count
                    ? details.Chapters[startChapterIdx].Id
                    : string.Empty;

            CatalogSection.SetChapters(
                details.Chapters,
                currentId,
                !IsLocalMode && SettingsVm.ActiveSettings.ShowCatalogThumbnails
            );
            CurrentChapterIndex = startChapterIdx;
            _currentImageIndex = startImageIdx;

            if (!IsLocalMode)
            {
                _ = LoadFavoriteStateAsync(ct);
                _ = LoadChapterThumbnailsAsync(details.Chapters);
            }

            IsPageLoading = false;

            if (details.Chapters.Count > 0)
            {
                UpdateCurrentChapterDisplay(startChapterIdx, startImageIdx, 0);
                _pendingJumpTarget = (startChapterIdx, startImageIdx);
                JumpToChapterRequested?.Invoke(this, (startChapterIdx, startImageIdx));
                if (restored)
                {
                    _notificationService.ShowInAppNotification(
                        string.Format(Resources.ComicRestoredProgressFormat, ChapterTitle),
                        NotificationType.Information
                    );
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"加载漫画详情失败: comicId={_comicId}");
            IsPageLoadFailed = true;
            IsPageLoading = false;
        }
    }

    /// <summary>
    /// 按话次索引加载该话次的全部图片切片槽位（离线优先，否则走解密与缓存管线）.
    /// </summary>
    public async Task<ComicChapterPayload?> LoadChapterPayloadAsync(
        int chapterIndex,
        CancellationToken cancellationToken
    )
    {
        if (_details is null || chapterIndex < 0 || chapterIndex >= _details.Chapters.Count)
        {
            return null;
        }

        ComicChapter chapter = _details.Chapters[chapterIndex];
        string displayTitle = NovelContentParser.FormatChapterDisplayTitle(
            chapter.ChapterNumber,
            chapter.Title
        );

        if (_localEntry is not null)
        {
            ComicChapterLocalManifest? manifest =
                await _comicDownloadService.TryLoadLocalChapterManifestAsync(
                    _localEntry,
                    chapter.Id,
                    cancellationToken
                );
            if (manifest is null || manifest.Images.Count == 0)
            {
                return null;
            }

            List<ComicReaderSlotViewModel> localSlices = [with(manifest.Images.Count)];
            for (int i = 0; i < manifest.Images.Count; i++)
            {
                ComicLocalImageEntry img = manifest.Images[i];
                localSlices.Add(
                    new ComicReaderSlotViewModel
                    {
                        ChapterIndex = chapterIndex,
                        ChapterId = chapter.Id,
                        ChapterNumber = chapter.ChapterNumber,
                        ChapterTitle = displayTitle,
                        ImageIndex = i,
                        ImageCount = manifest.Images.Count,
                        RawWidth = img.Width > 0 ? img.Width : 800,
                        RawHeight = img.Height > 0 ? img.Height : 1422,
                        LocalImagePath = _comicDownloadService.ResolveLocalImagePath(
                            _localEntry,
                            chapter.ChapterNumber,
                            img.FileName
                        ),
                    }
                );
            }

            return new ComicChapterPayload(chapterIndex, chapter, localSlices);
        }

        ComicChapterContent content = await _comicService.GetChapterContentAsync(
            _comicId,
            chapter.Id,
            cancellationToken
        );
        if (content.Images.Count == 0)
        {
            return null;
        }

        List<ComicReaderSlotViewModel> onlineSlices = [with(content.Images.Count)];
        for (int i = 0; i < content.Images.Count; i++)
        {
            ComicImage full = content.Images[i];
            onlineSlices.Add(
                new ComicReaderSlotViewModel
                {
                    ChapterIndex = chapterIndex,
                    ChapterId = chapter.Id,
                    ChapterNumber = chapter.ChapterNumber,
                    ChapterTitle = displayTitle,
                    ImageIndex = i,
                    ImageCount = content.Images.Count,
                    RawWidth = full.Width > 0 ? full.Width : 800,
                    RawHeight = full.Height > 0 ? full.Height : 1422,
                    OnlineChapter = content,
                    OnlineImage = full,
                }
            );
        }

        SchedulePrefetchAround(chapterIndex);
        return new ComicChapterPayload(chapterIndex, chapter, onlineSlices);
    }

    public void OnVisibleSliceChanged(
        int chapterIndex,
        int imageIndex,
        int imageCount,
        double chapterProgressPercent
    )
    {
        if (_details is null || chapterIndex < 0 || chapterIndex >= _details.Chapters.Count)
        {
            return;
        }

        bool chapterChanged = chapterIndex != CurrentChapterIndex;
        CurrentChapterIndex = chapterIndex;
        _currentImageIndex = Math.Max(0, imageIndex);
        _currentImageCount = Math.Max(0, imageCount);
        _currentChapterProgressPercent = Math.Clamp(chapterProgressPercent, 0d, 100d);

        UpdateCurrentChapterDisplay(chapterIndex, _currentImageIndex, _currentImageCount);

        if (chapterChanged)
        {
            CatalogSection.UpdateCurrentChapter(_details.Chapters[chapterIndex].Id);
            DetailSection.CurrentDownloadChapter = _details.Chapters[chapterIndex];
            UpdateBookmarkFlag();
        }

        if (!IsIncognito)
        {
            _isDirtyForSync = true;
            _ = _localProgressDebouncer.RunAsync(SaveLocalProgressAsync);
            TrySyncProgressOnlineThrottled();
        }
    }

    public (int ChapterIndex, int ImageIndex)? ConsumePendingJumpTarget()
    {
        (int ChapterIndex, int ImageIndex)? target = _pendingJumpTarget;
        _pendingJumpTarget = null;
        return target;
    }

    /// <summary>
    /// 消费云端回退进度中的页内比例并换算为当前章节的目标图片索引.
    /// </summary>
    public int ResolvePendingCloudImageIndex(int sliceCount, int fallbackImageIndex)
    {
        float? rate = _pendingCloudPageRate;
        _pendingCloudPageRate = null;
        if (rate is not > 0f || sliceCount <= 0)
        {
            return Math.Clamp(fallbackImageIndex, 0, Math.Max(0, sliceCount - 1));
        }

        int estimated = (int)Math.Round(Math.Clamp(rate.Value, 0f, 1f) * sliceCount) - 1;
        return Math.Clamp(estimated, 0, sliceCount - 1);
    }

    public void SelectSection(IComicSectionViewModel section)
    {
        SelectedSection = section;
    }

    public void JumpToImageFromSlider(int oneBasedImageNumber)
    {
        int targetIndex = Math.Clamp(
            oneBasedImageNumber - 1,
            0,
            Math.Max(0, _currentImageCount - 1)
        );
        JumpToImageInCurrentChapterRequested?.Invoke(this, targetIndex);
    }

    [RelayCommand]
    private async Task RetryLoadPageAsync()
    {
        if (string.IsNullOrWhiteSpace(_comicId))
        {
            return;
        }

        await InitializePageAsync(
            new ComicNavigationArgs(
                _comicId,
                ComicTitle,
                DetailSection.CoverUri,
                IsIncognito: IsIncognito,
                LocalEntry: _localEntry
            )
        );
    }

    [RelayCommand]
    private void ScrollPreviousScreen() => ScrollByViewportRequested?.Invoke(this, -0.85d);

    [RelayCommand]
    private void ScrollNextScreen() => ScrollByViewportRequested?.Invoke(this, 0.85d);

    [RelayCommand]
    private void PreviousChapter()
    {
        if (_details is null || _details.Chapters.Count == 0)
        {
            return;
        }

        if (CurrentChapterIndex <= 0)
        {
            _notificationService.ShowInAppNotification(
                Resources.ComicFirstChapterTip,
                NotificationType.Information
            );
            return;
        }

        JumpToChapterRequested?.Invoke(this, (CurrentChapterIndex - 1, 0));
    }

    [RelayCommand]
    private void NextChapter()
    {
        if (_details is null || _details.Chapters.Count == 0)
        {
            return;
        }

        if (CurrentChapterIndex >= _details.Chapters.Count - 1)
        {
            _notificationService.ShowInAppNotification(
                Resources.ComicLastChapterTip,
                NotificationType.Information
            );
            return;
        }

        JumpToChapterRequested?.Invoke(this, (CurrentChapterIndex + 1, 0));
    }

    [RelayCommand]
    private async Task ToggleBookmarkAsync()
    {
        if (_details is null || _details.Chapters.Count == 0)
        {
            return;
        }

        ComicChapter ch = _details.Chapters[CurrentChapterIndex];
        ComicBookmark? existing = _bookmarks.FirstOrDefault(b =>
            string.Equals(b.ChapterId, ch.Id, StringComparison.Ordinal)
        );
        if (existing is not null)
        {
            await _comicStoreService.RemoveBookmarkAsync(_comicId, existing.Id);
            _notificationService.ShowInAppNotification(
                Resources.ComicBookmarkRemoved,
                NotificationType.Information
            );
            return;
        }

        ComicBookmark bookmark = new()
        {
            Id = Guid.NewGuid().ToString("N"),
            ComicId = _comicId,
            ChapterId = ch.Id,
            ChapterNumber = ch.ChapterNumber,
            ChapterTitle = NovelContentParser.FormatChapterDisplayTitle(ch.ChapterNumber, ch.Title),
            ImageIndex = _currentImageIndex,
            ImageCount = _currentImageCount,
            CreatedAtUnixMilliseconds = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        };
        await _comicStoreService.AddBookmarkAsync(bookmark);
        _notificationService.ShowInAppNotification(
            Resources.ComicBookmarkAdded,
            NotificationType.Success
        );
    }

    [RelayCommand]
    private async Task PinAsync()
    {
        if (string.IsNullOrWhiteSpace(_comicId))
        {
            return;
        }

        await _pinService.PinAsync(
            new PhoenixReadCopilot.Core.Models.Pin.PinItem(
                _comicId,
                ComicTitle,
                DetailSection.CoverUri?.ToString() ?? string.Empty,
                PinType.Book
            )
        );
        _notificationService.ShowInAppNotification(Resources.Fixed, NotificationType.Success);
    }

    [RelayCommand]
    private void CopyComicTitle() => CopyText(ComicTitle);

    [RelayCommand]
    private void CopyChapterTitle() => CopyText(ChapterTitle);

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (string.IsNullOrWhiteSpace(_comicId))
        {
            return;
        }

        StandaloneWindow.OpenComic(
            new ComicNavigationArgs(
                _comicId,
                ComicTitle,
                DetailSection.CoverUri,
                _details?.Comic,
                InitialChapterId: _details is not null
                && CurrentChapterIndex < _details.Chapters.Count
                    ? _details.Chapters[CurrentChapterIndex].Id
                    : null,
                IsIncognito: IsIncognito,
                LocalEntry: _localEntry
            )
        );
    }

    [RelayCommand]
    private void ToggleFullScreen()
    {
        if (IsFullScreen)
        {
            ExitCurrentWindowMode();
        }
        else
        {
            if (IsFullWindow)
            {
                _windowService.ExitOverlap();
                IsFullWindow = false;
            }
            if (IsCompactOverlay)
            {
                _windowService.ExitCompactOverlay();
                IsCompactOverlay = false;
            }

            IsFullScreen = true;
            _windowService.EnterFullScreen();
        }
    }

    [RelayCommand]
    private void ToggleFullWindow()
    {
        if (IsFullWindow)
        {
            ExitCurrentWindowMode();
        }
        else
        {
            if (IsFullScreen)
            {
                _windowService.ExitFullScreen();
                IsFullScreen = false;
            }
            if (IsCompactOverlay)
            {
                _windowService.ExitCompactOverlay();
                IsCompactOverlay = false;
            }

            IsFullWindow = true;
            _windowService.EnterOverlap();
        }
    }

    [RelayCommand]
    private void ToggleCompactOverlay()
    {
        if (IsCompactOverlay)
        {
            ExitCurrentWindowMode();
        }
        else
        {
            if (IsFullScreen)
            {
                _windowService.ExitFullScreen();
                IsFullScreen = false;
            }
            if (IsFullWindow)
            {
                _windowService.ExitOverlap();
                IsFullWindow = false;
            }

            IsCompactOverlay = true;
            _windowService.EnterCompactOverlay();
        }
    }

    public void ExitCurrentWindowMode()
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
        else if (IsCompactOverlay)
        {
            IsCompactOverlay = false;
            _windowService.ExitCompactOverlay();
        }
    }

    public void Clean()
    {
        if (_isCleaned)
        {
            return;
        }

        _isCleaned = true;
        if (!IsIncognito && _isDirtyForSync)
        {
            _ = SaveLocalProgressAsync();
            _ = SyncProgressOnlineAsync();
        }

        ExitCurrentWindowMode();
        CancelAll();
        _comicStoreService.BookmarksChanged -= OnBookmarksChanged;
        SettingsVm.CatalogThumbnailChanged -= OnCatalogThumbnailSettingChanged;
        SettingsVm.Dispose();
        _localProgressDebouncer.Dispose();
    }

    private async Task<(int ChapterIndex, int ImageIndex, bool Restored)> ResolveStartPositionAsync(
        ComicNavigationArgs args,
        ComicDetails details,
        CancellationToken ct
    )
    {
        if (details.Chapters.Count == 0)
        {
            return (0, 0, false);
        }

        _pendingCloudPageRate = null;
        if (!args.PreferSavedProgress)
        {
            int explicitIdx = FindInitialChapterIndex(details.Chapters, args);
            if (explicitIdx >= 0)
            {
                return (explicitIdx, 0, false);
            }
        }

        ComicReadingProgress? local = await _comicStoreService.GetProgressAsync(_comicId, ct);
        ProgressRecord? cloud = !IsLocalMode
            ? await _historyService.GetComicProgressAsync(_comicId, ct)
            : null;

        bool preferCloud =
            cloud is not null
            && !string.IsNullOrWhiteSpace(cloud.ChapterId)
            && (local is null || cloud.UpdatedAtUnixMilliseconds > local.UpdatedAtUnixMilliseconds);

        if (preferCloud)
        {
            int cloudIdx = FindChapterIndexById(details.Chapters, cloud!.ChapterId);
            if (cloudIdx >= 0)
            {
                _pendingCloudPageRate =
                    cloud.PageProgressRate > 0f ? Math.Clamp(cloud.PageProgressRate, 0f, 1f) : null;
                return (cloudIdx, 0, cloudIdx > 0 || cloud.PageProgressRate > 0f);
            }
        }

        if (local is not null && !string.IsNullOrWhiteSpace(local.ChapterId))
        {
            int localIdx = FindChapterIndexById(details.Chapters, local.ChapterId);
            if (localIdx >= 0)
            {
                return (
                    localIdx,
                    Math.Max(0, local.ImageIndex),
                    localIdx > 0 || local.ImageIndex > 0
                );
            }
        }

        if (cloud is not null && !string.IsNullOrWhiteSpace(cloud.ChapterId))
        {
            int cloudIdx = FindChapterIndexById(details.Chapters, cloud.ChapterId);
            if (cloudIdx >= 0)
            {
                _pendingCloudPageRate =
                    cloud.PageProgressRate > 0f ? Math.Clamp(cloud.PageProgressRate, 0f, 1f) : null;
                return (cloudIdx, 0, cloudIdx > 0 || cloud.PageProgressRate > 0f);
            }
        }

        int fallbackIdx = FindInitialChapterIndex(details.Chapters, args);
        if (fallbackIdx >= 0)
        {
            return (fallbackIdx, 0, false);
        }

        return (0, 0, false);
    }

    private static int FindInitialChapterIndex(
        IReadOnlyList<ComicChapter> chapters,
        ComicNavigationArgs args
    )
    {
        if (!string.IsNullOrWhiteSpace(args.InitialChapterId))
        {
            int byId = FindChapterIndexById(chapters, args.InitialChapterId);
            if (byId >= 0)
            {
                return byId;
            }
        }

        if (args.InitialChapterNumber is > 0)
        {
            for (int i = 0; i < chapters.Count; i++)
            {
                if (chapters[i].ChapterNumber == args.InitialChapterNumber.Value)
                {
                    return i;
                }
            }
        }

        return -1;
    }

    private static int FindChapterIndexById(IReadOnlyList<ComicChapter> chapters, string chapterId)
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

    private void UpdateCurrentChapterDisplay(int chapterIndex, int imageIndex, int imageCount)
    {
        if (_details is null || chapterIndex < 0 || chapterIndex >= _details.Chapters.Count)
        {
            return;
        }

        ComicChapter ch = _details.Chapters[chapterIndex];
        ChapterTitle = NovelContentParser.FormatChapterDisplayTitle(ch.ChapterNumber, ch.Title);
        DetailSection.CurrentDownloadChapter = ch;

        if (imageCount > 0)
        {
            IndicatorText = string.Format(
                Resources.ComicIndicatorFormat,
                ch.ChapterNumber,
                Math.Clamp(imageIndex + 1, 1, imageCount),
                imageCount
            );
            BottomIndicatorText =
                $"{ChapterTitle} · {string.Format(Resources.ComicPageIndexFormat, Math.Clamp(imageIndex + 1, 1, imageCount), imageCount)}";
            ProgressValue = Math.Clamp((imageIndex + 1d) * 100d / imageCount, 0d, 100d);
            SliderImageMax = imageCount;
            SliderImageNumber = Math.Clamp(imageIndex + 1, 1, imageCount);
        }
        else
        {
            IndicatorText = string.Format(
                Resources.ComicChapterOnlyIndicatorFormat,
                ch.ChapterNumber
            );
            BottomIndicatorText = ChapterTitle;
            ProgressValue = 0;
            SliderImageMax = 1;
            SliderImageNumber = 1;
        }
    }

    private async Task LoadChapterThumbnailsAsync(IReadOnlyList<ComicChapter> chapters)
    {
        _thumbnailCts?.Cancel();
        _thumbnailCts?.Dispose();
        _thumbnailCts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        CancellationToken ct = _thumbnailCts.Token;

        try
        {
            IReadOnlyDictionary<string, string> thumbs =
                await _comicService.GetChapterThumbnailsAsync(chapters, ct);
            if (ct.IsCancellationRequested || thumbs.Count == 0)
            {
                return;
            }

            _dispatcherQueue.TryEnqueue(() => CatalogSection.ApplyThumbnails(thumbs));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"加载漫画话次缩略图失败: comicId={_comicId}");
        }
    }

    private void SchedulePrefetchAround(int chapterIndex)
    {
        if (_details is null || IsLocalMode)
        {
            return;
        }

        _prefetchCts?.Cancel();
        _prefetchCts?.Dispose();
        _prefetchCts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        CancellationToken ct = _prefetchCts.Token;

        List<string> ids = [];
        for (
            int i = chapterIndex + 1;
            i <= Math.Min(_details.Chapters.Count - 1, chapterIndex + 4);
            i++
        )
        {
            ids.Add(_details.Chapters[i].Id);
        }

        if (ids.Count > 0)
        {
            _ = _comicService.PrefetchChaptersAsync(_comicId, ids, ct);
        }
    }

    private async Task LoadBookmarksAsync(CancellationToken ct)
    {
        IReadOnlyList<ComicBookmark> list = await _comicStoreService.GetBookmarksAsync(
            _comicId,
            ct
        );
        _bookmarks = [.. list];
        BookmarkSection.SetBookmarks(_bookmarks);
        UpdateBookmarkFlag();
    }

    private async Task LoadFavoriteStateAsync(CancellationToken ct)
    {
        try
        {
            bool fav = await _favoriteService.IsFavoritedAsync(
                _comicId,
                PhoenixContentType.Book,
                ct
            );
            _dispatcherQueue.TryEnqueue(() => DetailSection.IsFavorited = fav);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"查询漫画书架状态失败: comicId={_comicId}");
        }
    }

    private async Task ToggleFavoriteAsync()
    {
        if (string.IsNullOrWhiteSpace(_comicId) || IsLocalMode)
        {
            return;
        }

        bool next = !DetailSection.IsFavorited;
        await _favoriteService.SetFavoriteAsync(
            new FavoriteTarget { ContentType = PhoenixContentType.Book, TargetId = _comicId },
            next,
            _details?.Comic
        );
        DetailSection.IsFavorited = next;
    }

    private void UpdateSectionTabs(bool isLocalMode)
    {
        List<IComicSectionViewModel> desired =
        [
            CatalogSection,
            DetailSection,
            BookmarkSection,
        ];
        if (!isLocalMode)
        {
            desired.Add(RecommendedSection);
            desired.Add(RelatedNovelSection);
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
        foreach (IComicSectionViewModel section in desired)
        {
            Sections.Add(section);
        }

        SectionInitialized?.Invoke(this, EventArgs.Empty);
    }

    private async Task SwitchToOnlineReadingAsync()
    {
        if (string.IsNullOrWhiteSpace(_comicId))
        {
            return;
        }

        try
        {
            ComicDetails online = await _comicService.GetComicDetailsAsync(_comicId, true);
            if (online.Chapters.Count == 0)
            {
                _notificationService.ShowInAppNotification(
                    Resources.ComicOnlineReadingUnavailable,
                    NotificationType.Warning
                );
                return;
            }

            string? currentChId =
                _details is not null && CurrentChapterIndex < _details.Chapters.Count
                    ? _details.Chapters[CurrentChapterIndex].Id
                    : null;
            await InitializePageAsync(
                ComicNavigationArgs.FromComic(
                    online.Comic,
                    initialChapterId: currentChId,
                    isIncognito: IsIncognito
                )
            );
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"切换在线漫画阅读失败: comicId={_comicId}");
            _notificationService.ShowInAppNotification(
                Resources.ComicOnlineReadingUnavailable,
                NotificationType.Error
            );
        }
    }

    private void OpenAnotherComic(Comic comic)
    {
        if (string.IsNullOrWhiteSpace(comic.Id))
        {
            return;
        }

        _navigationService.NavigateToOver(typeof(ComicPage), ComicNavigationArgs.FromComic(comic));
    }

    private void OpenRelatedNovel(Novel novel)
    {
        if (string.IsNullOrWhiteSpace(novel.Id))
        {
            return;
        }

        _navigationService.NavigateToOver(
            typeof(Pages.Overlay.NovelPage),
            NovelNavigationArgs.FromNovel(novel)
        );
    }

    private void JumpToBookmark(ComicBookmark bookmark)
    {
        if (_details is null)
        {
            return;
        }

        for (int i = 0; i < _details.Chapters.Count; i++)
        {
            if (
                string.Equals(_details.Chapters[i].Id, bookmark.ChapterId, StringComparison.Ordinal)
            )
            {
                JumpToChapterRequested?.Invoke(this, (i, Math.Max(0, bookmark.ImageIndex)));
                return;
            }
        }
    }

    private Task DeleteBookmarkAsync(ComicBookmark bookmark) =>
        _comicStoreService.RemoveBookmarkAsync(_comicId, bookmark.Id);

    private void OnBookmarksChanged(object? sender, string comicId)
    {
        if (!string.Equals(comicId, _comicId, StringComparison.Ordinal))
        {
            return;
        }

        _dispatcherQueue.TryEnqueue(() => _ = LoadBookmarksAsync(CancellationToken.None));
    }

    private void OnCatalogThumbnailSettingChanged(object? sender, EventArgs e) =>
        CatalogSection.SetShowThumbnails(
            !IsLocalMode && SettingsVm.ActiveSettings.ShowCatalogThumbnails
        );

    private void UpdateBookmarkFlag()
    {
        if (_details is null || _details.Chapters.Count == 0)
        {
            IsCurrentChapterBookmarked = false;
            return;
        }

        string chId = _details.Chapters[CurrentChapterIndex].Id;
        IsCurrentChapterBookmarked = _bookmarks.Any(b =>
            string.Equals(b.ChapterId, chId, StringComparison.Ordinal)
        );
    }

    private Task SaveLocalProgressAsync()
    {
        if (
            _details is null
            || _details.Chapters.Count == 0
            || string.IsNullOrWhiteSpace(_comicId)
            || IsIncognito
        )
        {
            return Task.CompletedTask;
        }

        ComicChapter ch = _details.Chapters[CurrentChapterIndex];
        double overallProgressRate =
            _details.Chapters.Count > 0
                ? (CurrentChapterIndex + _currentChapterProgressPercent / 100d)
                    / _details.Chapters.Count
                : 0d;

        return _comicStoreService.SaveProgressAsync(
            new ComicReadingProgress
            {
                ComicId = _comicId,
                ChapterId = ch.Id,
                ChapterNumber = ch.ChapterNumber,
                ChapterTitle = NovelContentParser.FormatChapterDisplayTitle(
                    ch.ChapterNumber,
                    ch.Title
                ),
                ImageIndex = _currentImageIndex,
                ImageCount = _currentImageCount,
                ChapterProgressPercent = _currentChapterProgressPercent,
                OverallProgressRate = Math.Clamp(overallProgressRate, 0d, 1d),
                UpdatedAtUnixMilliseconds = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            }
        );
    }

    private void TrySyncProgressOnlineThrottled()
    {
        long now = Environment.TickCount64;
        if (now - _lastOnlineSyncTicks < (long)OnlineSyncInterval.TotalMilliseconds)
        {
            return;
        }

        _lastOnlineSyncTicks = now;
        _ = SyncProgressOnlineAsync();
    }

    private async Task SyncProgressOnlineAsync()
    {
        if (
            _details is null
            || _details.Chapters.Count == 0
            || string.IsNullOrWhiteSpace(_comicId)
            || IsIncognito
        )
        {
            return;
        }

        ComicChapter ch = _details.Chapters[CurrentChapterIndex];
        double overallProgressRate =
            _details.Chapters.Count > 0
                ? (CurrentChapterIndex + _currentChapterProgressPercent / 100d)
                    / _details.Chapters.Count
                : 0d;
        _isDirtyForSync = false;

        try
        {
            await _historyService.ReportComicHistoryAsync(
                comicId: _comicId,
                chapterId: ch.Id,
                chapterIndex: CurrentChapterIndex,
                imageIndex: _currentImageIndex,
                chapterProgressPercent: _currentChapterProgressPercent,
                overallProgressRate: Math.Clamp(overallProgressRate, 0d, 1d),
                comic: _details.Comic,
                reportOnline: !IsLocalMode
            );
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"同步漫画阅读历史失败: comicId={_comicId}");
        }
    }

    private void CopyText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        DataPackage pkg = new();
        pkg.SetText(text);
        Clipboard.SetContent(pkg);
        _notificationService.ShowInAppNotification(Resources.ComicCopied, NotificationType.Success);
    }

    private void CancelAll()
    {
        _pageCts?.Cancel();
        _pageCts?.Dispose();
        _pageCts = null;
        _thumbnailCts?.Cancel();
        _thumbnailCts?.Dispose();
        _thumbnailCts = null;
        _prefetchCts?.Cancel();
        _prefetchCts?.Dispose();
        _prefetchCts = null;
    }
}
