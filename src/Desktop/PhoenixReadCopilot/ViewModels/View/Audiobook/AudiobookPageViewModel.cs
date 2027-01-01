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
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Services;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;
using PhoenixReadCopilot.Windows;
using Windows.ApplicationModel.DataTransfer;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 有声听书页面协调器视图模型（无顶栏；所有播放状态委托给全局单例 IAudiobookPlaybackService）.
/// </summary>
internal sealed partial class AudiobookPageViewModel : LayoutPageViewModelBase
{
    private readonly IAudiobookPlaybackService _playback;
    private readonly IAudiobookService _audiobookService;
    private readonly IAudiobookDownloadService _downloadService;
    private readonly IFavoriteService _favoriteService;
    private readonly IPinService _pinService;
    private readonly INavigationService _navigationService;
    private readonly INotificationService _notificationService;
    private readonly IWindowService _windowService;
    private readonly ISettingsService _settingsService;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly ILogger<AudiobookPageViewModel> _logger;

    private CancellationTokenSource? _pageCts;
    private bool _isAttached;
    private bool _isDraggingSlider;
    private string _loadedBookId = string.Empty;

    public IAudiobookPlaybackService Playback => _playback;
    public AudiobookCatalogSectionViewModel CatalogSection { get; }
    public AudiobookInfoSectionViewModel InfoSection { get; }
    public AudiobookToneSectionViewModel ToneSection { get; }
    public AudiobookListSectionViewModel NarratorOthersSection { get; }
    public AudiobookListSectionViewModel RecommendedSection { get; }

    public ObservableCollection<AudiobookSectionViewModelBase> Sections { get; } = [];

    public static List<AudiobookBackgroundMode> BackgroundModes { get; } =
    [
        AudiobookBackgroundMode.System,
        AudiobookBackgroundMode.Gradient,
        AudiobookBackgroundMode.Blur,
    ];

    public AudiobookReaderSettings ReaderSettings =>
        _settingsService.Settings.GlobalAudiobookReaderSettings;

    [ObservableProperty]
    public partial AudiobookSectionViewModelBase? SelectedSection { get; set; }

    [ObservableProperty]
    public partial bool IsSeparateWindow { get; set; }

    [ObservableProperty]
    public partial bool IsPageLoading { get; set; }

    [ObservableProperty]
    public partial bool IsPageLoadFailed { get; set; }

    [ObservableProperty]
    public partial bool IsFullScreen { get; set; }

    [ObservableProperty]
    public partial bool IsFullWindow { get; set; }

    [ObservableProperty]
    public partial bool IsCompactOverlay { get; set; }

    public bool IsAnySpecialWindowMode => IsFullScreen || IsFullWindow || IsCompactOverlay;

    [ObservableProperty]
    public partial string BookTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AuthorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ChapterTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ToneTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Uri? CoverUri { get; set; }

    [ObservableProperty]
    public partial bool IsIncognito { get; set; }

    [ObservableProperty]
    public partial bool IsPlaying { get; set; }

    [ObservableProperty]
    public partial bool IsBuffering { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingChapter { get; set; }

    [ObservableProperty]
    public partial bool CanPreviousChapter { get; set; }

    [ObservableProperty]
    public partial bool CanNextChapter { get; set; }

    [ObservableProperty]
    public partial bool HasTimepoints { get; set; }

    [ObservableProperty]
    public partial bool CanReadAlong { get; set; }

    [ObservableProperty]
    public partial TimeSpan Position { get; set; }

    [ObservableProperty]
    public partial TimeSpan Duration { get; set; }

    [ObservableProperty]
    public partial double SliderPositionSeconds { get; set; }

    [ObservableProperty]
    public partial double SliderMaximumSeconds { get; set; } = 1d;

    [ObservableProperty]
    public partial double Speed { get; set; } = 1.0d;

    [ObservableProperty]
    public partial int Volume { get; set; } = 100;

    [ObservableProperty]
    public partial bool IsMuted { get; set; }

    [ObservableProperty]
    public partial bool AutoPlayNextChapter { get; set; } = true;

    [ObservableProperty]
    public partial AudiobookBackgroundMode BackgroundMode { get; set; } =
        AudiobookBackgroundMode.System;

    [ObservableProperty]
    public partial double SubtitleFontSize { get; set; } = 22d;

    [ObservableProperty]
    public partial bool AutoScrollSubtitle { get; set; } = true;

    [ObservableProperty]
    public partial NovelChapterDocument? CurrentDocument { get; set; }

    [ObservableProperty]
    public partial AudiobookHighlightState? CurrentHighlight { get; set; }

    public event EventHandler<AudiobookBackgroundMode>? BackgroundModeChanged;
    public event EventHandler? StageContentChanged;

    public AudiobookPageViewModel(
        IAudiobookPlaybackService playback,
        IAudiobookService audiobookService,
        IAudiobookDownloadService downloadService,
        IFavoriteService favoriteService,
        IPinService pinService,
        INavigationService navigationService,
        INotificationService notificationService,
        IWindowService windowService,
        ISettingsService settingsService,
        DispatcherQueue dispatcherQueue,
        ILogger<AudiobookPageViewModel> logger
    )
        : base(settingsService)
    {
        _playback = playback;
        _audiobookService = audiobookService;
        _downloadService = downloadService;
        _favoriteService = favoriteService;
        _pinService = pinService;
        _navigationService = navigationService;
        _notificationService = notificationService;
        _windowService = windowService;
        _settingsService = settingsService;
        _dispatcherQueue = dispatcherQueue;
        _logger = logger;

        CatalogSection = new AudiobookCatalogSectionViewModel(OnSelectChapter, () => { });
        InfoSection = new AudiobookInfoSectionViewModel(this);
        ToneSection = new AudiobookToneSectionViewModel(OnSelectTone);
        NarratorOthersSection = new AudiobookListSectionViewModel(
            AudiobookSectionType.NarratorOthers,
            Resources.AudiobookTabNarratorOthers,
            Resources.AudiobookNoNarratorOthers,
            OnOpenRelatedAudiobook
        );
        RecommendedSection = new AudiobookListSectionViewModel(
            AudiobookSectionType.Recommended,
            Resources.AudiobookTabRecommended,
            Resources.AudiobookNoRecommendations,
            OnOpenRelatedAudiobook
        );

        Sections.Add(CatalogSection);
        Sections.Add(InfoSection);
        Sections.Add(ToneSection);
        Sections.Add(RecommendedSection);
        SelectedSection = CatalogSection;

        SyncSettingsFromModel();
    }

    protected override string GetPageKey() => nameof(AudiobookPage);

    partial void OnBackgroundModeChanged(AudiobookBackgroundMode value)
    {
        if (ReaderSettings.BackgroundMode != value)
        {
            ReaderSettings.BackgroundMode = value;
            _ = _settingsService.SaveToDiskAsync();
        }

        BackgroundModeChanged?.Invoke(this, value);
    }

    partial void OnSubtitleFontSizeChanged(double value)
    {
        double clamped = Math.Clamp(value, 14d, 36d);
        if (Math.Abs(ReaderSettings.SubtitleFontSize - clamped) > 0.01)
        {
            ReaderSettings.SubtitleFontSize = clamped;
            _ = _settingsService.SaveToDiskAsync();
        }
    }

    partial void OnAutoScrollSubtitleChanged(bool value)
    {
        if (ReaderSettings.AutoScrollSubtitle != value)
        {
            ReaderSettings.AutoScrollSubtitle = value;
            _ = _settingsService.SaveToDiskAsync();
        }
    }

    partial void OnAutoPlayNextChapterChanged(bool value)
    {
        if (_playback.AutoPlayNextChapter != value)
        {
            _playback.SetAutoPlayNextChapter(value);
        }
    }

    partial void OnSpeedChanged(double value)
    {
        double clamped = Math.Round(Math.Clamp(value, 0.5d, 3.0d), 2);
        if (Math.Abs(_playback.Speed - clamped) > 0.01)
        {
            _ = _playback.SetSpeedAsync(clamped);
        }
    }

    partial void OnVolumeChanged(int value)
    {
        int clamped = Math.Clamp(value, 0, 100);
        if (_playback.Volume != clamped)
        {
            _ = _playback.SetVolumeAsync(clamped);
        }
    }

    partial void OnSelectedSectionChanged(AudiobookSectionViewModelBase? value)
    {
        if (value is not null && !string.IsNullOrEmpty(value.Title))
        {
            _settingsService.Settings.AudiobookPageLastSelectedSectionId =
                value.SectionType.ToString();
            _ = _settingsService.SaveToDiskAsync();
        }
    }

    public void BeginSeekDrag() => _isDraggingSlider = true;

    public void UpdateSeekDragPreview(double seconds)
    {
        SliderPositionSeconds = seconds;
        Position = TimeSpan.FromSeconds(Math.Max(0d, seconds));
    }

    public async Task EndSeekDragAsync(double seconds)
    {
        _isDraggingSlider = false;
        await _playback.SeekAsync(TimeSpan.FromSeconds(Math.Max(0d, seconds)));
    }

    public async Task InitializePageAsync(AudiobookNavigationArgs args)
    {
        AttachPlaybackEvents();
        CancelPageTasks();
        CancellationTokenSource cts = new();
        _pageCts = cts;
        CancellationToken ct = cts.Token;

        IsPageLoadFailed = false;
        bool alreadyShowingSame =
            _playback.HasActiveSession
            && string.Equals(
                _playback.SourceAudiobookId,
                args.AudiobookId,
                StringComparison.Ordinal
            )
            && _playback.IsLocalMode == (args.LocalEntry is not null)
            && string.IsNullOrWhiteSpace(args.InitialChapterId)
            && args.InitialChapterNumber is null
            && args.InitialToneId is null;

        if (!alreadyShowingSame)
        {
            IsPageLoading = true;
        }

        UpdateOnlineSectionTabs(args.LocalEntry is not null);
        BookTitle = !string.IsNullOrWhiteSpace(args.Title) ? args.Title : _playback.BookTitle;
        CoverUri = args.CoverUri ?? _playback.CoverUri;
        _loadedBookId = args.AudiobookId;

        try
        {
            await _playback.OpenSessionAsync(args, ct);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            UpdateOnlineSectionTabs(_playback.IsLocalMode);
            SyncAllFromPlayback();
            if (!_playback.HasActiveSession && !string.IsNullOrWhiteSpace(_playback.ErrorMessage))
            {
                IsPageLoadFailed = true;
            }

            // 恢复上次选择的右栏 Tab
            string lastId = _settingsService.Settings.AudiobookPageLastSelectedSectionId;
            if (Enum.TryParse(lastId, out AudiobookSectionType secType))
            {
                AudiobookSectionViewModelBase? match = Sections.FirstOrDefault(s =>
                    s.SectionType == secType
                );
                if (match is not null)
                {
                    SelectedSection = match;
                }
            }

            if (!_playback.IsLocalMode)
            {
                _ = LoadFavoriteStateAsync(_playback.SourceAudiobookId, ct);
                _ = LoadRecommendationsAsync(_playback.SourceAudiobookId, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"初始化有声听书页失败: id={args.AudiobookId}");
            IsPageLoadFailed = true;
        }
        finally
        {
            IsPageLoading = false;
        }
    }

    public void Clean()
    {
        DetachPlaybackEvents();
        CancelPageTasks();
        // 注意：绝不在此停止 _playback，离开页面/关闭独立窗口后音频在后台持续播放！
    }

    public void ExitCurrentWindowMode()
    {
        Window? win = ResolveHostWindow();
        if (IsFullScreen)
        {
            _windowService.ExitFullScreen(win);
            IsFullScreen = false;
            (win as IPlayerHostWindow)?.ExitPlayerHostMode();
        }
        else if (IsFullWindow)
        {
            _windowService.ExitOverlap(win);
            IsFullWindow = false;
            (win as IPlayerHostWindow)?.ExitPlayerHostMode();
        }
        else if (IsCompactOverlay)
        {
            _windowService.ExitCompactOverlay(win);
            IsCompactOverlay = false;
            (win as IPlayerHostWindow)?.ExitPlayerHostMode();
        }

        OnPropertyChanged(nameof(IsAnySpecialWindowMode));
    }

    [RelayCommand]
    private Task TogglePlayPauseAsync() => _playback.TogglePlayPauseAsync();

    [RelayCommand]
    private Task SeekBack15Async() => _playback.SeekRelativeAsync(-15);

    [RelayCommand]
    private Task SeekForward15Async() => _playback.SeekRelativeAsync(15);

    [RelayCommand]
    private Task PreviousChapterAsync() => _playback.PreviousChapterAsync();

    [RelayCommand]
    private Task NextChapterAsync() => _playback.NextChapterAsync();

    [RelayCommand]
    private Task ToggleMuteAsync() => _playback.ToggleMuteAsync();

    [RelayCommand]
    public void OpenReadAlong()
    {
        if (!_playback.CanReadAlong || string.IsNullOrWhiteSpace(_playback.ReadAlongNovelId))
        {
            return;
        }

        string novelId = _playback.ReadAlongNovelId;
        // 防套娃：若 OverlayFrame 返回栈顶前一项已经是同一本 NovelPage，直接 GoBack
        if (
            !IsSeparateWindow
            && _navigationService is NavigationService navService
            && navService.OverlayFrame?.BackStack.LastOrDefault() is { } prev
            && prev.SourcePageType == typeof(Pages.Overlay.NovelPage)
            && prev.Parameter is NovelNavigationArgs prevArgs
            && string.Equals(prevArgs.NovelId, novelId, StringComparison.Ordinal)
        )
        {
            _navigationService.GoBack();
            return;
        }

        NovelNavigationArgs navArgs = new(
            novelId,
            _playback.BookTitle,
            _playback.CoverUri,
            Novel: null,
            InitialChapterId: _playback.CurrentChapterId,
            InitialChapterNumber: _playback.CurrentChapterNumber,
            IsIncognito: _playback.IsIncognito
        );
        if (IsSeparateWindow)
        {
            StandaloneWindow.OpenNovel(navArgs);
        }
        else
        {
            _navigationService.NavigateToOver(typeof(Pages.Overlay.NovelPage), navArgs);
        }
    }

    [RelayCommand]
    private void ToggleNavColumn()
    {
        IsNavColumnHidden = !IsNavColumnHidden;
    }

    [RelayCommand]
    private void ToggleFullScreen()
    {
        Window? win = ResolveHostWindow();
        if (IsFullScreen)
        {
            ExitCurrentWindowMode();
            return;
        }

        ClearOtherWindowModes(win, keepFullScreen: true);
        IsFullScreen = true;
        _windowService.EnterFullScreen(win);
        (win as IPlayerHostWindow)?.EnterPlayerHostMode(PlayerDisplayMode.FullScreen);
        OnPropertyChanged(nameof(IsAnySpecialWindowMode));
    }

    [RelayCommand]
    private void ToggleFullWindow()
    {
        Window? win = ResolveHostWindow();
        if (IsFullWindow)
        {
            ExitCurrentWindowMode();
            return;
        }

        ClearOtherWindowModes(win, keepFullWindow: true);
        IsFullWindow = true;
        _windowService.EnterOverlap(win);
        (win as IPlayerHostWindow)?.EnterPlayerHostMode(PlayerDisplayMode.FullWindow);
        OnPropertyChanged(nameof(IsAnySpecialWindowMode));
    }

    [RelayCommand]
    private void ToggleCompactOverlay()
    {
        Window? win = ResolveHostWindow();
        if (IsCompactOverlay)
        {
            ExitCurrentWindowMode();
            return;
        }

        ClearOtherWindowModes(win, keepCompact: true);
        IsCompactOverlay = true;
        _windowService.EnterCompactOverlay(win);
        (win as IPlayerHostWindow)?.EnterPlayerHostMode(PlayerDisplayMode.CompactOverlay);
        OnPropertyChanged(nameof(IsAnySpecialWindowMode));
    }

    [RelayCommand]
    private async Task PinAsync()
    {
        if (string.IsNullOrWhiteSpace(_playback.SourceAudiobookId))
        {
            return;
        }

        await _pinService.PinAsync(
            new PhoenixReadCopilot.Core.Models.Pin.PinItem(
                _playback.SourceAudiobookId,
                _playback.BookTitle,
                _playback.CoverUri?.ToString() ?? string.Empty,
                PinType.Audiobook
            )
        );
        _notificationService.ShowInAppNotification(Resources.Pinned, NotificationType.Success);
    }

    [RelayCommand]
    private void CopyBookTitle() => CopyText(BookTitle);

    [RelayCommand]
    private void CopyChapterTitle() => CopyText(ChapterTitle);

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (string.IsNullOrWhiteSpace(_playback.SourceAudiobookId))
        {
            return;
        }

        AudiobookNavigationArgs args = new(
            _playback.SourceAudiobookId,
            _playback.BookTitle,
            _playback.CoverUri,
            _playback.Details?.Audiobook,
            _playback.SourceNovelId,
            _playback.CurrentChapterId,
            _playback.CurrentChapterNumber,
            _playback.CurrentToneId,
            (long)_playback.Position.TotalMilliseconds,
            _playback.IsIncognito,
            PreferAiMode: false,
            AutoStartPlayback: true,
            LocalEntry: _playback.LocalEntry
        );
        StandaloneWindow.OpenAudiobook(args);
        if (!IsSeparateWindow)
        {
            _navigationService.GoBack();
        }
    }

    [RelayCommand]
    private Task RetryLoadPageAsync() =>
        InitializePageAsync(
            new AudiobookNavigationArgs(
                !string.IsNullOrWhiteSpace(_loadedBookId)
                    ? _loadedBookId
                    : _playback.SourceAudiobookId,
                BookTitle,
                CoverUri
            )
        );

    public async Task ToggleFavoriteAsync()
    {
        if (
            InfoSection.IsFavoriteBusy
            || _playback.IsLocalMode
            || string.IsNullOrWhiteSpace(_playback.SourceAudiobookId)
        )
        {
            return;
        }

        InfoSection.IsFavoriteBusy = true;
        try
        {
            bool next = !InfoSection.IsFavorited;
            await _favoriteService.SetFavoriteAsync(
                FavoriteTarget.FromAudiobook(_playback.SourceAudiobookId),
                next
            );
            InfoSection.IsFavorited = next;
            if (next)
            {
                InfoSection.FavoriteCount++;
            }
            else if (InfoSection.FavoriteCount > 0)
            {
                InfoSection.FavoriteCount--;
            }

            _notificationService.ShowInAppNotification(
                next ? Resources.AddFavoriteSucceed : Resources.CancelFavoriteSucceed,
                NotificationType.Success
            );
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"切换有声书收藏失败: id={_playback.SourceAudiobookId}");
            _notificationService.ShowInAppNotification(
                Resources.OperationFailed,
                NotificationType.Error
            );
        }
        finally
        {
            InfoSection.IsFavoriteBusy = false;
        }
    }

    public void SearchByTag(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
        {
            return;
        }

        if (IsSeparateWindow)
        {
            _windowService.ActivateMainWindow();
        }

        _navigationService.NavigateToOver(typeof(SearchPage), tag.Trim());
    }

    public async Task DownloadCurrentChapterAsync()
    {
        if (
            _playback.Details is not { } details
            || _playback.CurrentChapterIndex < 0
            || _playback.CurrentChapterIndex >= _playback.Chapters.Count
        )
        {
            return;
        }

        AudiobookChapter chapter = _playback.Chapters[_playback.CurrentChapterIndex];
        string bookId = !string.IsNullOrWhiteSpace(_playback.PlaybackBookId)
            ? _playback.PlaybackBookId
            : _playback.SourceAudiobookId;
        await _downloadService.DownloadSingleChapterAsync(
            details,
            chapter,
            bookId,
            _playback.CurrentToneId,
            _playback.CurrentToneTitle
        );
    }

    public async Task DownloadAllChaptersAsync()
    {
        if (_playback.Details is not { } details || _playback.Chapters.Count == 0)
        {
            return;
        }

        string bookId = !string.IsNullOrWhiteSpace(_playback.PlaybackBookId)
            ? _playback.PlaybackBookId
            : _playback.SourceAudiobookId;
        await _downloadService.DownloadChaptersAsync(
            details,
            _playback.Chapters,
            bookId,
            _playback.CurrentToneId,
            _playback.CurrentToneTitle
        );
    }

    public async Task DownloadSelectedRangeAsync(string? rangeText)
    {
        if (_playback.Details is not { } details || _playback.Chapters.Count == 0)
        {
            return;
        }

        IReadOnlyList<AudiobookChapter> selected = ResolveChaptersBySelection(
            _playback.Chapters,
            rangeText
        );
        if (selected.Count == 0)
        {
            _notificationService.ShowInAppNotification(
                Resources.AudiobookInvalidDownloadSelection,
                NotificationType.Warning
            );
            return;
        }

        string bookId = !string.IsNullOrWhiteSpace(_playback.PlaybackBookId)
            ? _playback.PlaybackBookId
            : _playback.SourceAudiobookId;
        await _downloadService.DownloadChaptersAsync(
            details,
            selected,
            bookId,
            _playback.CurrentToneId,
            _playback.CurrentToneTitle
        );
    }

    public async Task DownloadCoverAsync()
    {
        if (_playback.Details is { } details)
        {
            await _downloadService.DownloadCoverAsync(details);
        }
    }

    private void OnSelectChapter(AudiobookChapterItemViewModel item)
    {
        _ = _playback.PlayChapterAsync(item.ChapterIndex, 0, autoPlay: true);
    }

    private void OnSelectTone(AudiobookToneItemViewModel item)
    {
        _ = _playback.SwitchToneAsync(item.Option);
    }

    private void OnOpenRelatedAudiobook(AudiobookRelatedCardItemViewModel item)
    {
        AudiobookNavigationArgs args = AudiobookNavigationArgs.FromAudiobook(
            item.Audiobook,
            isIncognito: IsIncognito
        );
        _ = InitializePageAsync(args);
    }

    public async Task SwitchToOnlinePlaybackAsync()
    {
        string audiobookId = _playback.SourceAudiobookId;
        if (!_playback.IsLocalMode || string.IsNullOrWhiteSpace(audiobookId))
        {
            return;
        }

        try
        {
            AudiobookDetails online = await _audiobookService.GetAudiobookDetailsAsync(
                audiobookId,
                forceRefresh: true
            );
            if (online.Chapters.Count == 0)
            {
                _notificationService.ShowInAppNotification(
                    Resources.AudiobookOnlinePlaybackUnavailable,
                    NotificationType.Warning
                );
                return;
            }

            AudiobookNavigationArgs args = new(
                online.Audiobook.Id,
                !string.IsNullOrWhiteSpace(online.Audiobook.Title)
                    ? online.Audiobook.Title
                    : _playback.BookTitle,
                Uri.TryCreate(online.Audiobook.CoverUrl, UriKind.Absolute, out Uri? coverUri)
                    ? coverUri
                    : _playback.CoverUri,
                Audiobook: online.Audiobook,
                SourceNovelId: !string.IsNullOrWhiteSpace(online.Audiobook.SourceNovelId)
                    ? online.Audiobook.SourceNovelId
                    : _playback.SourceNovelId,
                InitialChapterId: !string.IsNullOrWhiteSpace(_playback.CurrentChapterId)
                    ? _playback.CurrentChapterId
                    : null,
                InitialChapterNumber: _playback.CurrentChapterNumber > 0
                    ? _playback.CurrentChapterNumber
                    : null,
                InitialToneId: _playback.CurrentToneId >= 0 ? _playback.CurrentToneId : null,
                InitialPositionMs: _playback.Position > TimeSpan.Zero
                    ? (long)_playback.Position.TotalMilliseconds
                    : null,
                IsIncognito: IsIncognito,
                PreferAiMode: false,
                AutoStartPlayback: true,
                LocalEntry: null
            );
            await InitializePageAsync(args);
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"切换在线听书播放失败: id={audiobookId}");
            _notificationService.ShowInAppNotification(
                Resources.AudiobookOnlinePlaybackUnavailable,
                NotificationType.Error
            );
        }
    }

    private void UpdateOnlineSectionTabs(bool isLocalMode)
    {
        if (isLocalMode)
        {
            if (SelectedSection == NarratorOthersSection || SelectedSection == RecommendedSection)
            {
                SelectedSection = CatalogSection;
            }

            Sections.Remove(NarratorOthersSection);
            Sections.Remove(RecommendedSection);
            return;
        }

        if (!Sections.Contains(RecommendedSection))
        {
            Sections.Add(RecommendedSection);
        }
    }

    private async Task LoadFavoriteStateAsync(string audiobookId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(audiobookId))
        {
            return;
        }

        try
        {
            bool fav = await _favoriteService.IsFavoritedAsync(
                audiobookId,
                PhoenixContentType.Audiobook,
                ct
            );
            if (!ct.IsCancellationRequested)
            {
                InfoSection.IsFavorited = fav;
            }
        }
        catch { }
    }

    private async Task LoadRecommendationsAsync(string audiobookId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(audiobookId))
        {
            return;
        }

        RecommendedSection.IsLoading = true;
        NarratorOthersSection.IsLoading = true;
        try
        {
            AudiobookRecommendations recs = await _audiobookService.GetRecommendationsAsync(
                audiobookId,
                ct
            );
            if (ct.IsCancellationRequested)
            {
                return;
            }

            NarratorOthersSection.SetItems(recs.NarratorOtherAudiobooks);
            if (recs.NarratorOtherAudiobooks.Count > 0 && !Sections.Contains(NarratorOthersSection))
            {
                Sections.Insert(Math.Min(3, Sections.Count), NarratorOthersSection);
            }
            else if (
                recs.NarratorOtherAudiobooks.Count == 0
                && Sections.Contains(NarratorOthersSection)
            )
            {
                Sections.Remove(NarratorOthersSection);
            }

            RecommendedSection.SetItems(recs.RecommendedAudiobooks);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"加载有声书推荐失败: id={audiobookId}");
            RecommendedSection.SetItems([]);
        }
        finally
        {
            RecommendedSection.IsLoading = false;
            NarratorOthersSection.IsLoading = false;
        }
    }

    private void AttachPlaybackEvents()
    {
        if (_isAttached)
        {
            return;
        }

        _isAttached = true;
        _playback.StateChanged += OnPlaybackStateChanged;
        _playback.PositionChanged += OnPlaybackPositionChanged;
        _playback.HighlightChanged += OnPlaybackHighlightChanged;
        _playback.TonesChanged += OnPlaybackTonesChanged;
        _playback.ChapterChanged += OnPlaybackChapterChanged;
    }

    private void DetachPlaybackEvents()
    {
        if (!_isAttached)
        {
            return;
        }

        _isAttached = false;
        _playback.StateChanged -= OnPlaybackStateChanged;
        _playback.PositionChanged -= OnPlaybackPositionChanged;
        _playback.HighlightChanged -= OnPlaybackHighlightChanged;
        _playback.TonesChanged -= OnPlaybackTonesChanged;
        _playback.ChapterChanged -= OnPlaybackChapterChanged;
    }

    private void OnPlaybackStateChanged(object? sender, EventArgs e) => SyncAllFromPlayback();

    private void OnPlaybackPositionChanged(object? sender, EventArgs e)
    {
        if (!_isDraggingSlider)
        {
            Position = _playback.Position;
            SliderPositionSeconds = _playback.Position.TotalSeconds;
        }

        double durSec = _playback.Duration.TotalSeconds;
        if (durSec > 0)
        {
            Duration = _playback.Duration;
            SliderMaximumSeconds = durSec;
        }
    }

    private void OnPlaybackHighlightChanged(object? sender, AudiobookHighlightState? state)
    {
        CurrentHighlight = state;
    }

    private void OnPlaybackTonesChanged(object? sender, EventArgs e)
    {
        ToneSection.SetTones(_playback.AvailableTones, _playback.CurrentToneId);
        ToneTitle = _playback.CurrentToneTitle;
        InfoSection.DownloadToneLabel = _playback.CurrentToneTitle;
    }

    private void OnPlaybackChapterChanged(object? sender, EventArgs e)
    {
        CatalogSection.SetChapters(
            _playback.Chapters,
            _playback.CurrentChapterId,
            GetDownloadedChapterIdsForCurrentTone()
        );
        ChapterTitle = _playback.CurrentChapterTitle;
        CurrentDocument = _playback.CurrentDocument;
        HasTimepoints = _playback.HasTimepoints;
        CanReadAlong = _playback.CanReadAlong;
        InfoSection.CanReadAlong = _playback.CanReadAlong;
        StageContentChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SyncAllFromPlayback()
    {
        BookTitle = _playback.BookTitle;
        AuthorName = _playback.AuthorName;
        ChapterTitle = _playback.CurrentChapterTitle;
        ToneTitle = _playback.CurrentToneTitle;
        CoverUri = _playback.CoverUri;
        IsIncognito = _playback.IsIncognito;
        IsPlaying = _playback.IsPlaying;
        IsBuffering = _playback.IsBuffering;
        IsLoadingChapter = _playback.IsLoadingChapter;
        CanPreviousChapter = _playback.CanPreviousChapter;
        CanNextChapter = _playback.CanNextChapter;
        HasTimepoints = _playback.HasTimepoints;
        CanReadAlong = _playback.CanReadAlong;
        InfoSection.CanReadAlong = _playback.CanReadAlong;
        InfoSection.DownloadToneLabel = _playback.CurrentToneTitle;

        if (!_isDraggingSlider)
        {
            Position = _playback.Position;
            SliderPositionSeconds = _playback.Position.TotalSeconds;
        }

        Duration = _playback.Duration;
        SliderMaximumSeconds =
            _playback.Duration.TotalSeconds > 0 ? _playback.Duration.TotalSeconds : 1d;
        Speed = _playback.Speed;
        Volume = _playback.Volume;
        IsMuted = _playback.IsMuted;
        AutoPlayNextChapter = _playback.AutoPlayNextChapter;

        if (_playback.Details is { } details)
        {
            InfoSection.ApplyAudiobook(
                details.Audiobook,
                _playback.CoverUri,
                _playback.IsLocalMode
            );
        }

        InfoSection.IsLocalMode = _playback.IsLocalMode;
        InfoSection.CanSwitchToOnlinePlayback =
            _playback.IsLocalMode && !string.IsNullOrWhiteSpace(_playback.SourceAudiobookId);

        if (CatalogSection.TotalCount != _playback.Chapters.Count)
        {
            CatalogSection.SetChapters(
                _playback.Chapters,
                _playback.CurrentChapterId,
                GetDownloadedChapterIdsForCurrentTone()
            );
        }
        else
        {
            CatalogSection.UpdateCurrentChapter(_playback.CurrentChapterId);
        }

        ToneSection.SetTones(_playback.AvailableTones, _playback.CurrentToneId);

        if (!ReferenceEquals(CurrentDocument, _playback.CurrentDocument))
        {
            CurrentDocument = _playback.CurrentDocument;
            StageContentChanged?.Invoke(this, EventArgs.Empty);
        }

        CurrentHighlight = _playback.CurrentHighlight;
    }

    private void SyncSettingsFromModel()
    {
        BackgroundMode = ReaderSettings.BackgroundMode;
        SubtitleFontSize = ReaderSettings.SubtitleFontSize;
        AutoScrollSubtitle = ReaderSettings.AutoScrollSubtitle;
        AutoPlayNextChapter = ReaderSettings.AutoPlayNextChapter;
        Speed = _playback.Speed;
        Volume = _playback.Volume;
    }

    private HashSet<string> GetDownloadedChapterIdsForCurrentTone()
    {
        if (_playback.LocalEntry is not { } entry)
        {
            return [with(StringComparer.Ordinal)];
        }

        return
        [
            with(StringComparer.Ordinal),
            .. entry
                .AvailableItems.Where(e =>
                    (e.ToneId >= 0 ? e.ToneId : 0) == _playback.CurrentToneId
                    && !string.IsNullOrWhiteSpace(e.ItemId)
                )
                .Select(e => e.ItemId),
        ];
    }

    private Window? ResolveHostWindow() =>
        IsSeparateWindow
            ? _windowService.ActiveWindow
            : _windowService.GetWindow<MainWindow>() ?? _windowService.ActiveWindow;

    private void ClearOtherWindowModes(
        Window? win,
        bool keepFullScreen = false,
        bool keepFullWindow = false,
        bool keepCompact = false
    )
    {
        if (!keepFullScreen && IsFullScreen)
        {
            _windowService.ExitFullScreen(win);
            IsFullScreen = false;
        }

        if (!keepFullWindow && IsFullWindow)
        {
            _windowService.ExitOverlap(win);
            IsFullWindow = false;
        }

        if (!keepCompact && IsCompactOverlay)
        {
            _windowService.ExitCompactOverlay(win);
            IsCompactOverlay = false;
        }
    }

    private void CopyText(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        DataPackage pkg = new();
        pkg.SetText(value);
        Clipboard.SetContent(pkg);
        _notificationService.ShowInAppNotification(Resources.Copied, NotificationType.Success);
    }

    private void CancelPageTasks()
    {
        CancellationTokenSource? old = Interlocked.Exchange(ref _pageCts, null);
        if (old is not null)
        {
            try
            {
                old.Cancel();
            }
            catch { }
            old.Dispose();
        }
    }

    private static IReadOnlyList<AudiobookChapter> ResolveChaptersBySelection(
        IReadOnlyList<AudiobookChapter> chapters,
        string? raw
    )
    {
        string text = raw?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return [];
        }

        if (string.Equals(text, "ALL", StringComparison.OrdinalIgnoreCase))
        {
            return chapters;
        }

        if (string.Equals(text, "LAST", StringComparison.OrdinalIgnoreCase))
        {
            return chapters.Count > 0 ? [chapters[^1]] : [];
        }

        HashSet<int> nums = [];
        foreach (
            string token in text.Split(
                [',', '，', ';', '；'],
                StringSplitOptions.RemoveEmptyEntries
            )
        )
        {
            string part = token.Trim();
            int dash = part.IndexOf('-');
            if (dash > 0)
            {
                if (
                    int.TryParse(part[..dash].Trim(), out int start)
                    && int.TryParse(part[(dash + 1)..].Trim(), out int end)
                )
                {
                    int lo = Math.Min(start, end);
                    int hi = Math.Max(start, end);
                    for (int n = lo; n <= hi; n++)
                    {
                        nums.Add(n);
                    }
                }
            }
            else if (int.TryParse(part, out int single))
            {
                nums.Add(single);
            }
        }

        return [.. chapters.Where(c => nums.Contains(c.ChapterNumber))];
    }
}
