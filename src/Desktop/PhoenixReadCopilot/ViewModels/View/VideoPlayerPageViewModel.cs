using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Humanizer;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Contracts.ViewModels;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Core.Models.Pin;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Pages;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.ViewModels.Components;
using PhoenixReadCopilot.ViewModels.Core;
using PhoenixReadCopilot.ViewModels.Items;
using PhoenixReadCopilot.Windows;
using Windows.ApplicationModel.DataTransfer;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 统一媒体播放器页面视图模型（支持短剧、视频合集与独立短视频）.
/// </summary>
internal sealed partial class VideoPlayerPageViewModel : PlayerPageViewModelBase
{
    private readonly INotificationService _notificationService;
    private readonly INavigationService _navigationService;
    private readonly PinnerViewModel _pinnerViewModel;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly ILogger<VideoPlayerPageViewModel> _logger;
    private readonly CommentMainViewModel _comments;
    private readonly IDramaService _dramaService;
    private readonly DramaReviewSectionDetailViewModel _dramaReviews;
    private readonly IHistoryService _historyService;
    private readonly IPlaybackMediaService _playbackMediaService;
    private readonly IFavoriteService _favoriteService;
    private readonly ILikeService _likeService;
    private readonly IFollowService _followService;

    private MediaType _mediaType = MediaType.Drama;
    private string _mediaId = string.Empty;
    private string _currentVideoId = string.Empty;
    private DramaDetails? _dramaDetails;
    private VideoAlbumDetails? _albumDetails;
    private ShortVideo? _currentShortVideo;
    private User? _albumAuthor;
    private IReadOnlyList<PlaybackMedia>? _currentMediaList;
    private IReadOnlyList<PlayerPartItem>? _parts;
    private PlayerPartItem? _currentPart;
    private LocalLibraryEntry? _localEntry;
    private Drama? _endRecommendedDrama;
    private Task<Drama?>? _endRecommendTask;

    private CancellationTokenSource? _pageLoadCancellationTokenSource;
    private CancellationTokenSource? _dashLoadCancellationTokenSource;
    private CancellationTokenSource? _preloadCancellationTokenSource;
    private VideoPlayerRelatedWorksSectionViewModel? _relatedWorksSection;
    private VideoPlayerGuessYouLikeSectionViewModel? _guessYouLikeSection;
    private bool _hasManualSectionSelection;
    private string? _preloadedEpisodeVideoId;
    private IReadOnlyList<PlaybackMedia>? _preloadedMediaList;

    private int _initialProgress;
    private bool _isFormatChanging;

    [ObservableProperty]
    public partial bool IsPageLoading { get; set; }

    [ObservableProperty]
    public partial bool IsPageLoadFailed { get; set; }

    [ObservableProperty]
    public partial bool IsMediaLoading { get; set; }

    [ObservableProperty]
    public partial bool IsMediaLoadFailed { get; set; }

    [ObservableProperty]
    public partial Uri? CoverUri { get; set; }

    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Description { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PublishRelativeTime { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsFollow { get; set; }

    [ObservableProperty]
    public partial bool IsMyVideo { get; set; }

    [ObservableProperty]
    public partial double PlayerWidth { get; set; }

    [ObservableProperty]
    public partial double PlayerHeight { get; set; }

    [ObservableProperty]
    public partial double PlayCount { get; set; }

    [ObservableProperty]
    public partial double CommentCount { get; set; }

    [ObservableProperty]
    public partial double LikeCount { get; set; }

    [ObservableProperty]
    public partial double FavoriteCount { get; set; }

    [ObservableProperty]
    public partial string HeatCountText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsLiked { get; set; }

    [ObservableProperty]
    public partial bool IsFavorited { get; set; }

    [ObservableProperty]
    public partial bool HasNextVideo { get; set; }

    [ObservableProperty]
    public partial string NextVideoTip { get; set; } = string.Empty;

    [ObservableProperty]
    public partial VideoLoopType CurrentLoop { get; set; }

    [ObservableProperty]
    public partial PlayerFormatItemViewModel? SelectedFormat { get; set; }

    [ObservableProperty]
    public partial IPlayerSectionDetailViewModel? SelectedSection { get; set; }

    [ObservableProperty]
    public partial List<PlayerFormatItemViewModel>? Formats { get; set; }

    [ObservableProperty]
    public partial List<string>? Tags { get; set; }

    [ObservableProperty]
    public partial List<PlayerFavoriteFolderViewModel>? FavoriteFolders { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCredits))]
    public partial List<DramaCreditItemViewModel>? Credits { get; set; }

    public bool HasCredits => Credits is { Count: > 0 };

    [ObservableProperty]
    public partial List<IPlayerSectionDetailViewModel>? Sections { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAuthor))]
    public partial string AuthorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Uri? AuthorAvatar { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AuthorFollowText))]
    public partial bool IsAuthorFollowed { get; set; }

    public bool HasAuthor => !IsLocalMode && !string.IsNullOrEmpty(AuthorName);
    public string AuthorFollowText =>
        IsAuthorFollowed ? Strings.Resources.Following : Strings.Resources.Follow;

    /// <summary>
    /// 视图初始化完毕.
    /// </summary>
    public event EventHandler? ViewInitialized;

    /// <summary>
    /// 分区列表已初始化.
    /// </summary>
    public event EventHandler? SectionInitialized;

    /// <summary>
    /// 弹幕视图模型.
    /// </summary>
    public DanmakuViewModel Danmaku { get; }

    /// <summary>
    /// 字幕视图模型.
    /// </summary>
    public SubtitleViewModel Subtitle { get; }

    public MediaType CurrentMediaType => _mediaType;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOnlineMode))]
    public partial bool IsLocalMode { get; set; }

    public bool IsOnlineMode => !IsLocalMode;

    public string DramaId => _mediaId;
    public string DramaTitle =>
        _dramaDetails?.Drama?.Title
        ?? _albumDetails?.Album?.Title
        ?? _currentShortVideo?.Title
        ?? Title;
    public IReadOnlyList<PlayerPartItem>? Parts => _parts;
    public PlayerPartItem? CurrentPart => _currentPart;
    public IReadOnlyList<Episode>? Episodes => _dramaDetails?.Episodes;
    public Episode? CurrentEpisode => _currentPart?.Episode;

    public VideoPlayerPageViewModel(
        ILogger<VideoPlayerPageViewModel> logger,
        DanmakuViewModel danmaku,
        SubtitleViewModel subtitle,
        CommentMainViewModel comments,
        ISettingsService settingsService,
        IWindowService windowService,
        INotificationService notificationService,
        INavigationService navigationService,
        PinnerViewModel pinnerViewModel,
        DispatcherQueue dispatcherQueue,
        IDramaService dramaService,
        DramaReviewSectionDetailViewModel dramaReviews,
        IHistoryService historyService,
        IPlaybackMediaService playbackMediaService,
        IFavoriteService favoriteService,
        ILikeService likeService,
        IFollowService followService
    )
        : base(settingsService, windowService)
    {
        _notificationService = notificationService;
        _navigationService = navigationService;
        _pinnerViewModel = pinnerViewModel;
        _dispatcherQueue = dispatcherQueue;
        _logger = logger;
        _comments = comments;
        _dramaService = dramaService;
        _dramaReviews = dramaReviews;
        _historyService = historyService;
        _playbackMediaService = playbackMediaService;
        _favoriteService = favoriteService;
        _likeService = likeService;
        _followService = followService;
        Danmaku = danmaku;
        Subtitle = subtitle;
        CurrentLoop = VideoLoopType.None;
        Player.SetProgressAction(PlayerProgressChanged);
        Player.SetStateAction(PlayerStateChanged);
        Player.SetEndAction(PlayerMediaEnded);
        Player.SetReloadAction(ReloadPart);
        Player.SetSpeedAction(PlayerSpeedChanged);
        Player.SetLoopTypeAction(value => CurrentLoop = value);
        Player.SetPlayNextAction(() => _ = PlayNextVideoAsync());
        Player.SetPlayPreviousAction(() => _ = PlayPreviousVideoAsync());

        _favoriteService.FavoriteChanged += OnFavoriteChanged;
        _likeService.LikeChanged += OnLikeChanged;
    }

    private void OnLikeChanged(object? sender, EventArgs e)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (string.IsNullOrEmpty(_mediaId) || string.IsNullOrEmpty(_currentVideoId))
            {
                return;
            }

            IsLiked =
                _mediaType == MediaType.Drama
                    ? _likeService.IsLiked(_mediaId, _currentVideoId)
                    : _likeService.IsLiked(_currentVideoId, LikeType.ShortVideo);
        });
    }

    private void OnFavoriteChanged(object? sender, EventArgs e)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (string.IsNullOrEmpty(_mediaId))
            {
                return;
            }

            HistoryContentType favType = GetFavoriteContentType();
            string favId = _mediaType == MediaType.ShortVideo ? _currentVideoId : _mediaId;
            if (!string.IsNullOrEmpty(favId))
            {
                IsFavorited = _favoriteService.IsFavorited(favId, favType);
            }
        });
    }

    private HistoryContentType GetFavoriteContentType() =>
        _mediaType switch
        {
            MediaType.VideoAlbum => HistoryContentType.VideoAlbum,
            MediaType.ShortVideo => HistoryContentType.ShortVideo,
            _ => HistoryContentType.Drama,
        };

    /// <inheritdoc/>
    protected override string GetPageKey() => nameof(VideoPlayerPage);

    /// <inheritdoc/>
    protected override double GetDefaultNavColumnWidth() => 360d;

    public async Task InitializePageAsync(PlayableMedia playable)
    {
        if (playable is null || string.IsNullOrWhiteSpace(playable.MediaId))
        {
            return;
        }

        CancelPageLoad();
        CancelDashLoad();
        CancelPreload();

        // 切换不同媒体时，先快照旧进度并在后台异步上报
        if (
            !string.IsNullOrEmpty(_mediaId)
            && (_mediaId != playable.MediaId || _mediaType != playable.Type)
            && !string.IsNullOrEmpty(_currentVideoId)
            && Player.Position > 0
            && !Player.IsPlayerDataLoading
        )
        {
            _ = ReportProgressSnapshotAsync(Player.Position);
        }

        Player.ReleaseCurrentSource();
        ClearView();
        Player.CancelNotification();
        Player.IsSeparatorWindowPlayer = IsSeparatorWindowPlayer;

        _pageLoadCancellationTokenSource = new CancellationTokenSource();
        CancellationToken pageToken = _pageLoadCancellationTokenSource.Token;
        _mediaType = playable.Type;
        _mediaId = playable.MediaId;
        _localEntry = playable.LocalEntry;
        IsLocalMode = _localEntry is not null;
        IsPageLoading = true;
        Player.IsPlayerDataLoading = true;

        ApplyInitialPlayableData(playable);
        LoadInitialProgress(playable.InitialPositionMs);
        InitializeBaseSections(playable.InitialEpisodeId);
        InitializeLoops();

        string? initialEpisodeId = playable.InitialEpisodeId;
        if (_mediaType == MediaType.ShortVideo && string.IsNullOrEmpty(initialEpisodeId))
        {
            initialEpisodeId = playable.MediaId;
        }

        if (!IsLocalMode)
        {
            _ = RefreshFavoriteStateAsync(
                _mediaType == MediaType.ShortVideo ? initialEpisodeId! : _mediaId,
                GetFavoriteContentType(),
                pageToken
            );
        }

        try
        {
            if (playable.LocalEntry is { } localEntry)
            {
                await InitializeLocalPageAsync(localEntry, initialEpisodeId);
                return;
            }

            switch (_mediaType)
            {
                case MediaType.Drama:
                    await InitializeDramaPageAsync(playable.MediaId, initialEpisodeId, pageToken);
                    break;
                case MediaType.VideoAlbum:
                    await InitializeVideoAlbumPageAsync(
                        playable.MediaId,
                        initialEpisodeId,
                        pageToken
                    );
                    break;
                case MediaType.ShortVideo:
                    await InitializeShortVideoPageAsync(initialEpisodeId!, pageToken);
                    break;
            }
        }
        catch (Exception ex)
            when (ex is not TaskCanceledException and not OperationCanceledException)
        {
            IsPageLoadFailed = true;
            Player.IsPlayerDataLoading = false;
            _logger.ZLogError(ex, $"尝试加载媒体 {playable.MediaId} ({_mediaType}) 时失败.");
        }
        finally
        {
            IsPageLoading = false;
        }
    }

    private async Task InitializeDramaPageAsync(
        string dramaId,
        string? initialEpisodeId,
        CancellationToken pageToken
    )
    {
        bool hasPrelaunched = false;
        if (!string.IsNullOrEmpty(initialEpisodeId))
        {
            hasPrelaunched = true;
            _currentVideoId = initialEpisodeId;
            IsLiked = _likeService.IsLiked(dramaId, initialEpisodeId);
            Danmaku?.ResetData(dramaId, initialEpisodeId);
            _ = Danmaku?.LoadDanmakusAsync(0);
            Subtitle?.ResetData(dramaId, initialEpisodeId);
            _ = Subtitle?.InitializeAsync();
            _ = InitializeMediaByVideoIdAsync(dramaId, initialEpisodeId, forceRefresh: false);
        }

        _relatedWorksSection?.StartBackgroundLoad(pageToken);
        _guessYouLikeSection?.StartBackgroundLoad(pageToken);

        DramaDetails details = await _dramaService.GetDramaDetailsAsync(
            dramaId,
            cancellationToken: pageToken
        );

        if (pageToken.IsCancellationRequested || _mediaId != dramaId)
        {
            return;
        }

        _dramaDetails = details;
        _parts =
        [
            .. details.Episodes.Select(ep => new PlayerPartItem(
                ep.VideoId,
                ep.Number,
                string.IsNullOrWhiteSpace(ep.Title)
                    ? string.Format(Strings.Resources.EpisodeNumberFormat, ep.Number)
                    : ep.Title,
                ep.Duration,
                ep.IsVertical,
                Episode: ep
            )),
        ];

        InitializeDramaView(details);
        PlayerPartItem initialPart = FindInitialPart(initialEpisodeId)
            ?? throw new InvalidOperationException("无法找到短剧的分集信息.");
        _currentPart = initialPart;

        _dramaReviews.Initialize(dramaId);
        InsertPartSectionIfNeeded();
        InitializeLoops();

        if (hasPrelaunched && initialPart.VideoId == initialEpisodeId)
        {
            ApplyDramaEpisodeStats(initialPart.Episode!);
            InitializeNextVideo();
            UpdateSelectedPartInSection(initialPart);
            Player.InitializeSmtc(
                CoverUri,
                string.Format(Strings.Resources.TitleWithEpisodeFormat, Title, initialPart.Number)
            );
            if (_currentMediaList is { Count: > 0 })
            {
                PreloadNextEpisodeMedia();
            }
        }
        else
        {
            ChangePart(initialPart);
        }

        ViewInitialized?.Invoke(this, EventArgs.Empty);
    }

    private async Task InitializeVideoAlbumPageAsync(
        string albumId,
        string? initialVideoId,
        CancellationToken pageToken
    )
    {
        bool hasPrelaunched = false;
        if (!string.IsNullOrEmpty(initialVideoId))
        {
            hasPrelaunched = true;
            _currentVideoId = initialVideoId;
            IsLiked = _likeService.IsLiked(initialVideoId, LikeType.ShortVideo);
            Danmaku?.ResetShortVideoData(initialVideoId);
            _ = Danmaku?.LoadDanmakusAsync(0);
            _ = InitializeMediaByVideoIdAsync(albumId, initialVideoId, forceRefresh: false);
        }

        VideoAlbumDetails details = await _dramaService.GetVideoAlbumDetailsAsync(
            albumId,
            cancellationToken: pageToken
        );

        if (pageToken.IsCancellationRequested || _mediaId != albumId)
        {
            return;
        }

        _albumDetails = details;
        InitializeVideoAlbumView(details.Album);
        _parts =
        [
            .. details.Videos.Select(
                (v, i) =>
                {
                    string vid = !string.IsNullOrEmpty(v.VideoId) ? v.VideoId : v.Id;
                    return new PlayerPartItem(
                        vid,
                        i + 1,
                        string.IsNullOrWhiteSpace(v.Title)
                            ? string.Format(Strings.Resources.EpisodeNumberFormat, i + 1)
                            : v.Title,
                        TimeSpan.FromSeconds(Math.Max(0, v.DurationSeconds)),
                        IsVertical: true,
                        ShortVideo: v
                    );
                }
            ),
        ];

        PlayerPartItem initialPart = FindInitialPart(initialVideoId)
            ?? throw new InvalidOperationException("该视频合集暂无可播放视频.");
        _currentPart = initialPart;

        InsertPartSectionIfNeeded();
        InitializeLoops();

        if (hasPrelaunched && initialPart.VideoId == initialVideoId)
        {
            ApplyShortVideoStats(initialPart.ShortVideo!);
            _ = RefreshShortVideoDetailsAsync(initialPart.VideoId, pageToken);
            InitializeNextVideo();
            UpdateSelectedPartInSection(initialPart);
            Player.InitializeSmtc(
                CoverUri,
                string.Format(Strings.Resources.TitleWithEpisodeFormat, Title, initialPart.Number)
            );
            if (_currentMediaList is { Count: > 0 })
            {
                PreloadNextEpisodeMedia();
            }
        }
        else
        {
            ChangePart(initialPart);
        }

        ViewInitialized?.Invoke(this, EventArgs.Empty);
    }

    private async Task InitializeShortVideoPageAsync(string videoId, CancellationToken pageToken)
    {
        _currentVideoId = videoId;
        _parts = null;
        _currentPart = new PlayerPartItem(
            videoId,
            1,
            Title,
            _currentShortVideo is not null
                ? TimeSpan.FromSeconds(Math.Max(0, _currentShortVideo.DurationSeconds))
                : TimeSpan.Zero,
            IsVertical: true,
            ShortVideo: _currentShortVideo
        );

        IsLiked = _likeService.IsLiked(videoId, LikeType.ShortVideo);
        Danmaku?.ResetShortVideoData(videoId);
        _ = Danmaku?.LoadDanmakusAsync(_currentShortVideo?.DurationSeconds ?? 0);
        _comments.Initialize(
            CommentTarget.FromShortVideo(videoId),
            CommentSortOrder.Hot,
            Strings.Resources.Comments
        );
        _ = InitializeMediaByVideoIdAsync(videoId, videoId, forceRefresh: false);

        ShortVideo details = await _dramaService.GetShortVideoDetailsAsync(
            videoId,
            forceRefresh: false,
            cancellationToken: pageToken
        );
        if (pageToken.IsCancellationRequested || _currentVideoId != videoId)
        {
            return;
        }

        _currentShortVideo = details;
        _currentPart = _currentPart with
        {
            Title = details.Title,
            Duration = TimeSpan.FromSeconds(Math.Max(0, details.DurationSeconds)),
            ShortVideo = details,
        };
        ApplyShortVideoView(details);
        Player.InitializeSmtc(CoverUri, Title);
        InitializeNextVideo();
        ViewInitialized?.Invoke(this, EventArgs.Empty);
    }

    private async Task RefreshShortVideoDetailsAsync(string videoId, CancellationToken pageToken)
    {
        try
        {
            ShortVideo details = await _dramaService.GetShortVideoDetailsAsync(
                videoId,
                forceRefresh: false,
                cancellationToken: pageToken
            );
            if (pageToken.IsCancellationRequested || _currentVideoId != videoId)
            {
                return;
            }

            _dispatcherQueue.TryEnqueue(() =>
            {
                if (pageToken.IsCancellationRequested || _currentVideoId != videoId)
                {
                    return;
                }

                _currentShortVideo = details;
                ApplyShortVideoStats(details);

                if (details.Author is { } author && !string.IsNullOrEmpty(author.Name))
                {
                    _albumAuthor = author;
                    SetAuthorInfo(author);
                }

                if (details.Credits is { Count: > 0 })
                {
                    Credits =
                    [
                        .. details.Credits.Select(c => new DramaCreditItemViewModel(
                            c,
                            _notificationService
                        )),
                    ];
                }
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"获取子视频 {videoId} 详情失败.");
        }
    }

    private async Task InitializeMediaByVideoIdAsync(
        string mediaId,
        string videoId,
        bool forceRefresh = false
    )
    {
        if (
            string.IsNullOrEmpty(videoId)
            || (_mediaType == MediaType.Drama && string.IsNullOrEmpty(mediaId))
        )
        {
            Player.IsPlayerDataLoading = false;
            return;
        }

        if (IsMediaLoading)
        {
            CancelDashLoad();
        }

        bool isPreloadHit =
            !forceRefresh
            && _preloadedEpisodeVideoId == videoId
            && _preloadedMediaList is { Count: > 0 };
        if (!isPreloadHit)
        {
            IsMediaLoading = true;
        }

        try
        {
            _dashLoadCancellationTokenSource = new CancellationTokenSource();
            CancellationToken token = _dashLoadCancellationTokenSource.Token;
            _currentVideoId = videoId;

            IReadOnlyList<PlaybackMedia>? mediaList;
            if (isPreloadHit)
            {
                mediaList = _preloadedMediaList;
                _preloadedEpisodeVideoId = null;
                _preloadedMediaList = null;
            }
            else if (_mediaType == MediaType.Drama)
            {
                mediaList = await _playbackMediaService.ResolveDramaMediaAsync(
                    mediaId,
                    videoId,
                    forceRefresh: forceRefresh,
                    token
                );
            }
            else
            {
                mediaList = await _playbackMediaService.ResolveShortVideoMediaAsync(
                    videoId,
                    forceRefresh: forceRefresh,
                    token
                );
            }

            if (token.IsCancellationRequested || _mediaId != mediaId || _currentVideoId != videoId)
            {
                return;
            }

            if (mediaList is null || mediaList.Count == 0)
            {
                IsMediaLoading = false;
                Player.IsPlayerDataLoading = false;
                return;
            }

            _currentMediaList = mediaList;
            InitializePlaybackMedias(mediaList);
            IsMediaLoading = false;
        }
        catch (Exception ex)
            when (ex is not TaskCanceledException and not OperationCanceledException)
        {
            IsMediaLoadFailed = true;
            Player.IsPlayerDataLoading = false;
            _logger.ZLogError(ex, $"尝试解析视频 {mediaId} | {videoId} 媒体源失败.");
        }
        finally
        {
            IsMediaLoading = false;
        }
    }

    public void CancelPageLoad()
    {
        if (_pageLoadCancellationTokenSource is not null)
        {
            _pageLoadCancellationTokenSource.Cancel();
            _pageLoadCancellationTokenSource.Dispose();
            _pageLoadCancellationTokenSource = null;
            IsPageLoading = false;
        }
    }

    public void CancelDashLoad()
    {
        if (_dashLoadCancellationTokenSource is not null)
        {
            _dashLoadCancellationTokenSource.Cancel();
            _dashLoadCancellationTokenSource.Dispose();
            _dashLoadCancellationTokenSource = null;
            IsMediaLoading = false;
        }
    }

    private void CancelPreload()
    {
        if (_preloadCancellationTokenSource is not null)
        {
            _preloadCancellationTokenSource.Cancel();
            _preloadCancellationTokenSource.Dispose();
            _preloadCancellationTokenSource = null;
        }
    }

    public async Task ChangeFormatAsync(PlayerFormatItemViewModel vm)
    {
        if (
            vm is null
            || Equals(vm, SelectedFormat)
            || (
                SelectedFormat is not null
                && vm.Data.Quality == SelectedFormat.Data.Quality
                && vm.PlaybackMedia?.Url == SelectedFormat.PlaybackMedia?.Url
            )
        )
        {
            return;
        }

        _isFormatChanging = true;
        bool isFirstSet = SelectedFormat is null;
        SelectedFormat = vm;
        PlaybackMedia? media = vm.PlaybackMedia ?? _currentMediaList?.FirstOrDefault();
        if (media is null)
        {
            _isFormatChanging = false;
            return;
        }

        string videoUrl = media.Url;
        bool isAutoPlay = !isFirstSet || _settings.ShouldAutoPlay;

        if (_initialProgress == 0 && Player.Position != 0)
        {
            _initialProgress = Player.Position;
        }

        Player.DecryptionKey = media.DecryptionKey;
        Player.CustomReferer = !string.IsNullOrEmpty(media.Referer)
            ? media.Referer
            : "https://novel.snssdk.com";

        await Player.SetPlayDataAsync(
            videoUrl,
            null,
            isAutoPlay,
            _initialProgress < 0 ? 0 : _initialProgress,
            extraOptions: _currentPart?.VideoId ?? _currentVideoId
        );

        string smtcTitle =
            _currentPart is not null && _parts is { Count: > 1 }
                ? string.Format(
                    Strings.Resources.TitleWithEpisodeFormat,
                    Title,
                    _currentPart.Number
                )
                : Title;
        Player.InitializeSmtc(CoverUri, smtcTitle);

        _initialProgress = 0;
        _isFormatChanging = false;

        PreloadNextEpisodeMedia();
    }

    [RelayCommand]
    public async Task CleanAsync()
    {
        CancelPageLoad();
        CancelDashLoad();
        CancelPreload();

        if (
            !string.IsNullOrEmpty(_mediaId)
            && !string.IsNullOrEmpty(_currentVideoId)
            && Player.Position > 0
            && !Player.IsPlayerDataLoading
        )
        {
            _ = ReportProgressSnapshotAsync(Player.Position);
        }

        ClearView();
        Subtitle?.ClearAll();
        Danmaku.ClearAll();
        if (Player is not null)
        {
            await Player.CloseAsync();
        }
    }

    public void Clean() => _ = CleanAsync();

    public void SelectSection(IPlayerSectionDetailViewModel section) =>
        SelectSectionInternal(section, isUserAction: true);

    private void SelectSectionInternal(IPlayerSectionDetailViewModel? section, bool isUserAction)
    {
        if (section is null || section == SelectedSection)
        {
            return;
        }

        SelectedSection = section;
        if (isUserAction)
        {
            _hasManualSectionSelection = true;
            _settings.VideoPlayerPageLastSelectedSectionId = section.GetType().Name;
        }

        _ = SelectedSection.TryFirstLoadAsync();
    }

    private Task ReportProgressAsync(int progress)
    {
        if (
            string.IsNullOrEmpty(_mediaId)
            || string.IsNullOrEmpty(_currentVideoId)
            || progress == 0
            || Player.IsPlayerDataLoading
        )
        {
            return Task.CompletedTask;
        }

        return ReportProgressSnapshotAsync(progress);
    }

    private async Task ReportProgressSnapshotAsync(int progress)
    {
        if (
            !_settings.ShouldReportProgress
            || string.IsNullOrEmpty(_mediaId)
            || string.IsNullOrEmpty(_currentVideoId)
            || progress <= 0
        )
        {
            return;
        }

        MediaType mediaType = _mediaType;
        string mediaId = _mediaId;
        string videoId = _currentVideoId;
        int epNumber = _currentPart?.Number ?? 1;
        long posMs = progress * 1000L;
        long durMs = _currentPart is not null ? (long)_currentPart.Duration.TotalMilliseconds : 0;
        bool reportOnline = !IsLocalMode;
        Drama? drama = IsLocalMode
            ? new Drama
            {
                Id = mediaId,
                Title = _localEntry!.Metadata.Title,
                CoverUrl = _localEntry.CoverPath ?? string.Empty,
                EpisodeCount =
                    _localEntry.Metadata.TotalEpisodeCount > 0
                        ? _localEntry.Metadata.TotalEpisodeCount
                        : _localEntry.AvailableEpisodes.Count,
                Remark = _localEntry.Metadata.Description,
            }
            : _dramaDetails?.Drama;
        VideoAlbum? album = IsLocalMode
            ? new VideoAlbum
            {
                Id = mediaId,
                Title = _localEntry!.Metadata.Title,
                CoverUrl = _localEntry.CoverPath ?? string.Empty,
                Description = _localEntry.Metadata.Description,
                VideoCount =
                    _localEntry.Metadata.TotalEpisodeCount > 0
                        ? _localEntry.Metadata.TotalEpisodeCount
                        : _localEntry.AvailableEpisodes.Count,
            }
            : _albumDetails?.Album;
        ShortVideo? shortVideo = IsLocalMode
            ? new ShortVideo
            {
                Id = mediaId,
                VideoId = videoId,
                Title = _localEntry!.Metadata.Title,
                CoverUrl = _localEntry.CoverPath ?? string.Empty,
                DurationSeconds = durMs > 0 ? (int)(durMs / 1000) : 0,
                Author = new User { Name = _localEntry.Metadata.Author },
            }
            : (_currentShortVideo ?? _currentPart?.ShortVideo);

        try
        {
            using CancellationTokenSource cts = new(TimeSpan.FromSeconds(2));
            switch (mediaType)
            {
                case MediaType.Drama:
                    await _historyService.ReportDramaHistoryAsync(
                        mediaId,
                        videoId,
                        epNumber,
                        posMs,
                        durMs,
                        drama,
                        reportOnline,
                        cts.Token
                    );
                    break;
                case MediaType.VideoAlbum:
                    await _historyService.ReportVideoAlbumHistoryAsync(
                        mediaId,
                        videoId,
                        epNumber,
                        posMs,
                        durMs,
                        album,
                        reportOnline,
                        cts.Token
                    );
                    break;
                case MediaType.ShortVideo:
                    await _historyService.ReportShortVideoHistoryAsync(
                        videoId,
                        posMs,
                        durMs,
                        shortVideo,
                        reportOnline,
                        cts.Token
                    );
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"尝试上报播放历史与进度时失败.");
        }
    }

    partial void OnPlayerWidthChanged(double value) => CalcPlayerHeight();

    partial void OnCurrentLoopChanged(VideoLoopType value)
    {
        if (Player.LoopType != value)
        {
            Player.LoopType = value;
        }

        InitializeNextVideo();
    }

    [RelayCommand]
    private async Task ToggleLikeAsync()
    {
        try
        {
            string targetVideoId = _currentPart?.VideoId ?? _currentVideoId;
            if (string.IsNullOrEmpty(_mediaId) || string.IsNullOrEmpty(targetVideoId))
            {
                return;
            }

            bool state = !IsLiked;
            PhoenixOperationResult res =
                _mediaType == MediaType.Drama
                    ? await _likeService.SetDramaEpisodeLikeAsync(
                        _mediaId,
                        targetVideoId,
                        state,
                        drama: _dramaDetails?.Drama
                    )
                    : await _likeService.SetLikeAsync(
                        targetVideoId,
                        state,
                        LikeType.ShortVideo,
                        _currentShortVideo
                    );

            if (res.Succeeded)
            {
                IsLiked = state;
                LikeCount = Math.Max(0, LikeCount + (state ? 1 : -1));
            }
            else
            {
                _notificationService.ShowInAppNotification(
                    res.Message ?? Strings.Resources.LikeOperationFailed,
                    NotificationType.Warning
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"尝试点赞/取消点赞失败.");
        }
    }

    [RelayCommand]
    private async Task ToggleFavoriteAsync()
    {
        try
        {
            FavoriteTarget? target = BuildFavoriteTarget(out object? metadata);
            if (target is null)
            {
                return;
            }

            bool targetState = !IsFavorited;
            bool success = await _favoriteService.SetFavoriteAsync(target, targetState, metadata);

            if (success)
            {
                IsFavorited = targetState;
                FavoriteCount = Math.Max(0, FavoriteCount + (targetState ? 1 : -1));
                string tip = targetState
                    ? Strings.Resources.AddFavoriteSucceed
                    : Strings.Resources.CancelFavoriteSucceed;
                _notificationService.ShowInAppNotification(tip, NotificationType.Success);
            }
            else
            {
                _notificationService.ShowInAppNotification(
                    Strings.Resources.FavoriteFailed,
                    NotificationType.Warning
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"尝试收藏/取消收藏失败.");
            _notificationService.ShowInAppNotification(
                Strings.Resources.FavoriteFailed,
                NotificationType.Error
            );
        }
    }

    private FavoriteTarget? BuildFavoriteTarget(out object? metadata)
    {
        switch (_mediaType)
        {
            case MediaType.Drama:
                string dramaVid = _currentPart?.VideoId ?? _currentVideoId;
                if (string.IsNullOrEmpty(_mediaId) || string.IsNullOrEmpty(dramaVid))
                {
                    metadata = null;
                    return null;
                }
                metadata = _dramaDetails?.Drama;
                return FavoriteTarget.FromDrama(_mediaId, dramaVid);

            case MediaType.VideoAlbum:
                if (string.IsNullOrEmpty(_mediaId))
                {
                    metadata = null;
                    return null;
                }
                metadata = _albumDetails?.Album;
                return FavoriteTarget.FromVideoAlbum(_mediaId);

            case MediaType.ShortVideo:
                string shortVid = !string.IsNullOrEmpty(_currentVideoId)
                    ? _currentVideoId
                    : _mediaId;
                if (string.IsNullOrEmpty(shortVid))
                {
                    metadata = null;
                    return null;
                }
                metadata = _currentShortVideo;
                return FavoriteTarget.FromShortVideo(shortVid);

            default:
                metadata = null;
                return null;
        }
    }

    [RelayCommand]
    private async Task ToggleAuthorFollowAsync()
    {
        User? author = _currentShortVideo?.Author is { Id.Length: > 0 }
            ? _currentShortVideo.Author
            : _albumAuthor;
        if (author is null || string.IsNullOrWhiteSpace(author.Id))
        {
            return;
        }

        try
        {
            bool next = !IsAuthorFollowed;
            PhoenixOperationResult res = await _followService.SetFollowAsync(
                author.Id,
                next,
                author
            );
            if (res.Succeeded)
            {
                IsAuthorFollowed = next;
                _notificationService.ShowInAppNotification(
                    next ? Strings.Resources.FollowSucceed : Strings.Resources.Unfollowed,
                    NotificationType.Success
                );
            }
            else
            {
                _notificationService.ShowInAppNotification(
                    res.Message ?? Strings.Resources.OperationFailed,
                    NotificationType.Warning
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"关注作者操作失败.");
        }
    }

    [RelayCommand]
    private void OpenAuthorSpace()
    {
        User? author = _currentShortVideo?.Author is { Id.Length: > 0 }
            ? _currentShortVideo.Author
            : _albumAuthor;
        if (author is null || string.IsNullOrWhiteSpace(author.Id))
        {
            return;
        }

        _navigationService.NavigateToOver(typeof(UserSpacePage), author);
    }

    [RelayCommand]
    private async Task ShareAsync()
    {
        try
        {
            if (_mediaType != MediaType.Drama)
            {
                DataPackage textPkg = new();
                textPkg.SetText(Title);
                Clipboard.SetContent(textPkg);
                _notificationService.ShowInAppNotification(
                    Strings.Resources.Copied,
                    NotificationType.Success
                );
                return;
            }

            string targetVideoId = _currentPart?.VideoId ?? _currentVideoId;
            ShareLink shareInfo = await _dramaService.CreateShareLinkAsync(_mediaId, targetVideoId);
            string url = !string.IsNullOrEmpty(shareInfo.Url) ? shareInfo.Url : shareInfo.ShortUrl;

            DataPackage package = new();
            package.SetText(url);
            if (Uri.TryCreate(url, UriKind.Absolute, out Uri? shareUri))
            {
                package.SetWebLink(shareUri);
            }
            Clipboard.SetContent(package);
            _notificationService.ShowInAppNotification(
                Strings.Resources.Copied,
                NotificationType.Success
            );
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"分享链接失败.");
        }
    }

    [RelayCommand]
    private async Task AddToViewLaterAsync()
    {
        try
        {
            FavoriteTarget? target = BuildFavoriteTarget(out object? metadata);
            if (target is null)
            {
                return;
            }

            bool success = await _favoriteService.SetFavoriteAsync(target, true, metadata);
            if (success)
            {
                IsFavorited = true;
                _notificationService.ShowInAppNotification(
                    Strings.Resources.AddFavoriteSucceed,
                    NotificationType.Success
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"加入收藏列表失败");
            _notificationService.ShowInAppNotification(
                Strings.Resources.FavoriteFailed,
                NotificationType.Error
            );
        }
    }

    [RelayCommand]
    public async Task PlayNextVideoAsync()
    {
        if (Player.IsPlayerDataLoading)
        {
            return;
        }

        object? nextPart = await ResolveNextPlayTargetAsync();
        if (nextPart is null)
        {
            _notificationService.ShowInAppNotification(
                Strings.Resources.AlreadyLastEpisode,
                NotificationType.Information
            );
            Player.BackToDefaultMode();
            return;
        }

        _initialProgress = 0;

        if (nextPart is PlayerPartItem part)
        {
            ChangePart(part);
        }
        else if (nextPart is Drama rec)
        {
            _ = InitializePageAsync(
                new PlayableMedia(
                    rec.Id,
                    rec.Title,
                    UriHelper.TryCreateAbsolute(rec.CoverUrl),
                    MediaType.Drama,
                    Drama: rec
                )
            );
        }
        else
        {
            Player.BackToDefaultMode();
        }
    }

    public async Task PlayPreviousVideoAsync()
    {
        if (_parts is null || Player.IsPlayerDataLoading)
        {
            return;
        }

        PlayerPartItem? prevPart = FindPreviousVideo();
        if (prevPart is null)
        {
            _notificationService.ShowInAppNotification(
                Strings.Resources.AlreadyFirstEpisode,
                NotificationType.Information
            );
            return;
        }

        _initialProgress = 0;
        ChangePart(prevPart);
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (Player.Position > 0)
        {
            _ = ReportProgressAsync(Player.Position);
        }

        if (!Player.IsPaused)
        {
            Player.TogglePlayPause();
        }

        new PlayerWindow().OpenPlayable(
            new PlayableMedia(
                _mediaId,
                DramaTitle,
                CoverUri,
                Type: _mediaType,
                InitialEpisodeId: _currentPart?.VideoId ?? _currentVideoId,
                InitialPositionMs: Player.Position > 0 ? Player.Position * 1000L : null,
                Drama: _dramaDetails?.Drama,
                VideoAlbum: _albumDetails?.Album,
                ShortVideo: _currentShortVideo
            )
        );
    }

    [RelayCommand]
    private void Pin()
    {
        PinType pinType = _mediaType == MediaType.Drama ? PinType.Drama : PinType.Video;
        PinItem pinItem = new(_mediaId, Title, CoverUri?.AbsoluteUri ?? string.Empty, pinType);
        _pinnerViewModel.AddItem(pinItem);
    }

    [RelayCommand]
    private void CopyTitle()
    {
        DataPackage dp = new();
        dp.SetText(Title);
        Clipboard.SetContent(dp);
        _notificationService.ShowInAppNotification(
            Strings.Resources.Copied,
            NotificationType.Success
        );
    }

    private void ChangePart(PlayerPartItem part)
    {
        if (part is null)
        {
            return;
        }

        if (Player is FFmpegPlayerViewModel ffmpegVm)
        {
            byte[]? framePixels = ffmpegVm.CaptureCurrentFrame(out int frameW, out int frameH);
            if (framePixels is not null && frameW > 0 && frameH > 0)
            {
                Danmaku?.ShowFrozenFrame(framePixels, frameW, frameH);
            }
        }

        Player.ReleaseCurrentSource();

        if (_initialProgress == 0)
        {
            _initialProgress = -1;
        }

        _currentPart = part;
        _currentVideoId = part.VideoId;
        Player.CancelNotification();

        if (IsLocalMode)
        {
            LocalEpisodeMetadata? localEp = _localEntry!.AvailableEpisodes.FirstOrDefault(e =>
                e.Index == part.Number
                || (!string.IsNullOrEmpty(part.VideoId) && e.VideoId == part.VideoId)
            );
            if (localEp is not null)
            {
                _ = LoadLocalEpisodeAsync(localEp);
            }
            UpdateSelectedPartInSection(part);
            return;
        }

        if (_mediaType == MediaType.Drama && part.Episode is Episode ep)
        {
            IsLiked = _likeService.IsLiked(_mediaId, ep.VideoId);
            ApplyDramaEpisodeStats(ep);
            Danmaku?.ResetData(_mediaId, ep.VideoId);
            Subtitle?.ResetData(_mediaId, ep.VideoId);
            _comments.Initialize(
                CommentTarget.FromEpisode(_mediaId, ep.VideoId),
                CommentSortOrder.Hot,
                Strings.Resources.EpisodeComments
            );
            _ = Subtitle?.InitializeAsync();
        }
        else if (part.ShortVideo is ShortVideo sv)
        {
            _currentShortVideo = sv;
            IsLiked = _likeService.IsLiked(part.VideoId, LikeType.ShortVideo) || sv.IsLiked;
            ApplyShortVideoStats(sv);
            Danmaku?.ResetShortVideoData(part.VideoId);
            _comments.Initialize(
                CommentTarget.FromShortVideo(part.VideoId),
                CommentSortOrder.Hot,
                _mediaType == MediaType.VideoAlbum
                    ? Strings.Resources.EpisodeComments
                    : Strings.Resources.Comments
            );
            if (_pageLoadCancellationTokenSource is { } pageCts)
            {
                _ = RefreshShortVideoDetailsAsync(part.VideoId, pageCts.Token);
            }
        }

        int partDuration = (int)part.Duration.TotalSeconds;
        _ = Danmaku?.LoadDanmakusAsync(partDuration);
        _ = InitializeMediaByVideoIdAsync(_mediaId, part.VideoId);

        if (SelectedSection == _comments)
        {
            _ = _comments.TryFirstLoadAsync();
        }

        InitializeNextVideo();
        UpdateSelectedPartInSection(part);
    }

    private void PlayerProgressChanged(int progress, int duration)
    {
        if (
            Danmaku is not null
            && Danmaku is { HasLoaded: false, IsLoading: false }
            && !Danmaku.IsEmpty()
        )
        {
            _ = Danmaku.LoadDanmakusAsync(duration);
        }

        Danmaku?.UpdatePosition(progress);
        Subtitle?.UpdatePosition(progress);
    }

    private void PlayerStateChanged(PlayerState state)
    {
        if (string.IsNullOrEmpty(_mediaId) && string.IsNullOrEmpty(_currentVideoId))
        {
            return;
        }

        if (state == PlayerState.Playing)
        {
            Danmaku?.Resume();
        }
        else
        {
            if (state == PlayerState.Paused)
            {
                _ = ReportProgressAsync(Player.Position);
            }
            else if (state == PlayerState.Failed && !string.IsNullOrEmpty(_currentVideoId))
            {
                _ =
                    _mediaType == MediaType.Drama
                        ? _playbackMediaService.InvalidateDramaCacheAsync(_mediaId, _currentVideoId)
                        : _playbackMediaService.InvalidateShortVideoCacheAsync(_currentVideoId);
            }

            Danmaku?.Pause();
        }
    }

    private void PlayerSpeedChanged(double speed)
    {
        Danmaku?.ExtraSpeed = speed;
    }

    private void PlayerMediaEnded()
    {
        _dispatcherQueue.TryEnqueue(async () =>
        {
            if (Player is FFmpegPlayerViewModel ffmpegVm)
            {
                byte[]? framePixels = ffmpegVm.CaptureCurrentFrame(out int frameW, out int frameH);
                if (framePixels is not null && frameW > 0 && frameH > 0)
                {
                    Danmaku?.ShowFrozenFrame(framePixels, frameW, frameH);
                }
            }

            Subtitle.ClearSubtitle();
            _ = ReportProgressAsync(Player.Duration);

            if (CurrentLoop == VideoLoopType.Single)
            {
                Danmaku?.UpdatePosition(0);
                Player.Restart();
                return;
            }

            // 独立短视频放完即停
            if (_mediaType == MediaType.ShortVideo)
            {
                if (!_isFormatChanging)
                {
                    Player.BackToDefaultMode();
                }
                return;
            }

            PlayerPartItem? nextEpisode = FindNextEpisodePart();
            if (nextEpisode is not null)
            {
                if (!_settings.AutoPlayNextEpisode)
                {
                    if (!_isFormatChanging)
                    {
                        Player.BackToDefaultMode();
                    }
                    return;
                }

                await PlayNextVideoAsync();
                return;
            }

            if (!IsLocalMode && _settings.AutoPlayNextRecommendDrama)
            {
                Drama? rec = await GetOrFetchEndRecommendationAsync();
                if (rec is not null)
                {
                    _ = InitializePageAsync(
                        new PlayableMedia(
                            rec.Id,
                            rec.Title,
                            UriHelper.TryCreateAbsolute(rec.CoverUrl),
                            MediaType.Drama,
                            Drama: rec
                        )
                    );
                    return;
                }
            }

            if (!_isFormatChanging)
            {
                Player.BackToDefaultMode();
            }
        });
    }

    private void ApplyInitialPlayableData(PlayableMedia playable)
    {
        if (playable.Drama is Drama drama)
        {
            InitializeDramaView(drama);
            return;
        }

        if (playable.VideoAlbum is VideoAlbum album)
        {
            InitializeVideoAlbumView(album);
            return;
        }

        if (playable.ShortVideo is ShortVideo sv)
        {
            _currentShortVideo = sv;
            ApplyShortVideoView(sv);
            return;
        }

        Title = playable.Title;
        CoverUri = playable.CoverUri;
        Player.Title = Title;
        CalcPlayerHeight();
    }

    private async Task RefreshFavoriteStateAsync(
        string id,
        HistoryContentType contentType,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrEmpty(id))
        {
            return;
        }

        try
        {
            bool favorited = await _favoriteService.IsFavoritedAsync(
                id,
                contentType,
                cancellationToken: cancellationToken
            );
            if (!cancellationToken.IsCancellationRequested)
            {
                _dispatcherQueue.TryEnqueue(() =>
                {
                    if (!cancellationToken.IsCancellationRequested)
                    {
                        IsFavorited = favorited;
                    }
                });
            }
        }
        catch (OperationCanceledException) { }
    }

    private void InitializeDramaView(DramaDetails details) => InitializeDramaView(details.Drama);

    private void InitializeDramaView(Drama drama)
    {
        _mediaId = drama.Id;
        Title = drama.Title;
        Description = drama.Description;
        CoverUri = UriHelper.TryCreateAbsolute(drama.CoverUrl);
        PlayCount = drama.PlayCount;
        // 短剧整体无 LikeCount，单集赞数在分集加载/切换时从 Episode.LikeCount 填入
        FavoriteCount = drama.FavoriteCount;
        HeatCountText = FormatHelper.FormatCount(drama.Heat);

        PublishRelativeTime = DateTimeOffset
            .FromUnixTimeSeconds(drama.CreatedAtUnixSeconds)
            .ToLocalTime()
            .Humanize();

        Credits = drama
            .Credits?.Select(c => new DramaCreditItemViewModel(c, _notificationService))
            .ToList()
            ?? [];
        Tags = drama.Tags?.ToList() ?? [];

        Player.Title = Title;
        CalcPlayerHeight();
    }

    private void InitializeVideoAlbumView(VideoAlbum album)
    {
        _mediaId = album.Id;
        Title = album.Title;
        Description = album.Description;
        CoverUri = UriHelper.TryCreateAbsolute(album.CoverUrl);
        HeatCountText = FormatHelper.FormatCount(album.Heat);
        PublishRelativeTime = DateTimeOffset
            .FromUnixTimeSeconds(album.CreatedAtUnixSeconds)
            .ToLocalTime()
            .Humanize();
        Player.Title = Title;
        CalcPlayerHeight();
    }

    private void ApplyShortVideoView(ShortVideo video)
    {
        Title = video.Title;
        Description = video.Description;
        CoverUri = UriHelper.TryCreateAbsolute(video.CoverUrl);
        HeatCountText = string.Empty;
        PublishRelativeTime = DateTimeOffset
            .FromUnixTimeSeconds(video.CreatedAtUnixSeconds)
            .ToLocalTime()
            .Humanize();
        if (video.Author is { Name.Length: > 0 } author)
        {
            SetAuthorInfo(author);
        }

        // 合集和短视频不显示演职人员，仅展示作者栏
        Credits = null;
        ApplyShortVideoStats(video);
        Player.Title = Title;
        CalcPlayerHeight();
    }

    private void ApplyDramaEpisodeStats(Episode episode)
    {
        LikeCount = episode.LikeCount;
        if (episode.CommentCount > 0)
        {
            CommentCount = episode.CommentCount;
        }
    }

    private void ApplyShortVideoStats(ShortVideo video)
    {
        LikeCount = video.LikeCount;
        CommentCount = video.CommentCount;
        if (video.PlayCount > 0)
        {
            PlayCount = video.PlayCount;
        }

        if (_mediaType == MediaType.ShortVideo)
        {
            FavoriteCount = video.FavoriteCount;
            IsFavorited =
                _favoriteService.IsFavorited(video.VideoId, HistoryContentType.ShortVideo)
                || video.IsCollected;
            if (video.IsCollected)
            {
                _favoriteService.SyncFavoritedState(
                    video.VideoId,
                    HistoryContentType.ShortVideo,
                    true,
                    video
                );
            }
        }

        if (video.IsLiked)
        {
            IsLiked = true;
            _likeService.SyncLikedState(video.VideoId, LikeType.ShortVideo, true);
        }
    }

    private void SetAuthorInfo(User author)
    {
        AuthorName = author.Name;
        AuthorAvatar = UriHelper.TryCreateAbsolute(author.AvatarUrl);
        IsAuthorFollowed =
            !string.IsNullOrEmpty(author.Id) && _followService.IsFollowing(author.Id);
    }

    private void InitializePlaybackMedias(IReadOnlyList<PlaybackMedia> mediaList)
    {
        List<PlaybackMedia> distinctMedias =
        [
            .. mediaList
                .GroupBy(PlayerFormatItemViewModel.GetFormatKey)
                .Select(g =>
                    g.OrderByDescending(m => !string.IsNullOrEmpty(m.DecryptionKey))
                        .ThenByDescending(m => m.Bitrate)
                        .First()
                )
                .OrderByDescending(PlayerFormatItemViewModel.GetQualityScore),
        ];

        Formats = [.. distinctMedias.Select(m => new PlayerFormatItemViewModel(m))];

        PlaybackMedia? preferred = MediaQualityHelper.SelectBestMedia(
            distinctMedias,
            _settings.PlaybackPreferQuality
        );
        PlayerFormatItemViewModel? selectedFormat = (
            preferred is not null ? Formats.Find(p => p.PlaybackMedia?.Url == preferred.Url) : null
        ) ?? Formats.FirstOrDefault();

        if (selectedFormat is not null)
        {
            _ = ChangeFormatAsync(selectedFormat);
        }
    }

    private void InitializeBaseSections(string? initialEpisodeId)
    {
        _hasManualSectionSelection = false;
        List<IPlayerSectionDetailViewModel> sections =
        [
            new VideoPlayerInfoSectionDetailViewModel(this),
        ];

        if (IsLocalMode)
        {
            Sections = sections;
            SelectSectionInternal(ResolveInitialSection(sections), isUserAction: false);
            SectionInitialized?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (_mediaType == MediaType.Drama)
        {
            _dramaReviews.Initialize(_mediaId);
            if (!string.IsNullOrEmpty(initialEpisodeId))
            {
                _comments.Initialize(
                    CommentTarget.FromEpisode(_mediaId, initialEpisodeId),
                    CommentSortOrder.Hot,
                    Strings.Resources.EpisodeComments
                );
            }

            _relatedWorksSection = new VideoPlayerRelatedWorksSectionViewModel(
                _dramaService,
                _logger
            );
            _relatedWorksSection.Initialize(_mediaId);

            _guessYouLikeSection = new VideoPlayerGuessYouLikeSectionViewModel(
                _dramaService,
                _logger
            );
            _guessYouLikeSection.Initialize(_mediaId);

            sections.Add(_dramaReviews);
            sections.Add(_comments);
            sections.Add(_relatedWorksSection);
            sections.Add(_guessYouLikeSection);
        }
        else if (_mediaType == MediaType.VideoAlbum)
        {
            if (!string.IsNullOrEmpty(initialEpisodeId))
            {
                _comments.Initialize(
                    CommentTarget.FromShortVideo(initialEpisodeId),
                    CommentSortOrder.Hot,
                    Strings.Resources.EpisodeComments
                );
            }

            sections.Add(_comments);
        }
        else
        {
            string vid = !string.IsNullOrEmpty(initialEpisodeId) ? initialEpisodeId : _mediaId;
            _comments.Initialize(
                CommentTarget.FromShortVideo(vid),
                CommentSortOrder.Hot,
                Strings.Resources.Comments
            );
            sections.Add(_comments);
        }

        Sections = sections;
        SelectSectionInternal(ResolveInitialSection(sections), isUserAction: false);
        InitializeNextVideo();
        SectionInitialized?.Invoke(this, EventArgs.Empty);
    }

    private IPlayerSectionDetailViewModel ResolveInitialSection(
        IReadOnlyList<IPlayerSectionDetailViewModel> sections
    )
    {
        if (!string.IsNullOrEmpty(_settings.VideoPlayerPageLastSelectedSectionId))
        {
            IPlayerSectionDetailViewModel? matched = sections.FirstOrDefault(s =>
                string.Equals(
                    s.GetType().Name,
                    _settings.VideoPlayerPageLastSelectedSectionId,
                    StringComparison.Ordinal
                )
            );
            if (matched is not null)
            {
                return matched;
            }
        }

        return sections[0];
    }

    private void InsertPartSectionIfNeeded()
    {
        bool hasParts = IsLocalMode
            ? (_mediaType is MediaType.Drama or MediaType.VideoAlbum) && _parts is { Count: > 0 }
            : _parts is { Count: > 1 };

        if (
            Sections is null
            || _parts is null
            || !hasParts
            || Sections.OfType<VideoPlayerPartSectionDetailViewModel>().Any()
        )
        {
            return;
        }

        VideoPlayerPartSectionDetailViewModel partSection = new(
            _parts,
            _currentPart?.VideoId ?? string.Empty,
            ChangePart,
            _settingsService
        );
        Sections.Insert(1, partSection);
        if (
            !_hasManualSectionSelection
            && string.Equals(
                _settings.VideoPlayerPageLastSelectedSectionId,
                nameof(VideoPlayerPartSectionDetailViewModel),
                StringComparison.Ordinal
            )
        )
        {
            SelectSectionInternal(partSection, isUserAction: false);
        }

        SectionInitialized?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateSelectedPartInSection(PlayerPartItem part)
    {
        VideoPlayerPartSectionDetailViewModel? partSection = Sections
            ?.OfType<VideoPlayerPartSectionDetailViewModel>()
            .FirstOrDefault();
        partSection?.UpdateSelectedPart(part);
    }

    private void ClearView()
    {
        IsPageLoadFailed = false;
        _mediaId = string.Empty;
        _currentVideoId = string.Empty;
        _parts = null;
        _currentPart = null;
        _localEntry = null;
        IsLocalMode = false;
        _dramaDetails = null;
        _albumDetails = null;
        _currentShortVideo = null;
        _albumAuthor = null;
        _currentMediaList = null;
        _preloadedEpisodeVideoId = null;
        _preloadedMediaList = null;
        _endRecommendedDrama = null;
        _endRecommendTask = null;
        _relatedWorksSection = null;
        _guessYouLikeSection = null;
        _initialProgress = -1;
        Title = string.Empty;
        Description = string.Empty;
        CoverUri = null;
        HeatCountText = string.Empty;
        PublishRelativeTime = string.Empty;
        AuthorName = string.Empty;
        AuthorAvatar = null;
        IsAuthorFollowed = false;
        Credits = null;
        Tags = null;
        IsFollow = false;
        IsMyVideo = false;
        PlayCount = 0;
        CommentCount = 0;
        LikeCount = 0;
        FavoriteCount = 0;
        IsLiked = false;
        IsFavorited = false;
        FavoriteFolders = null;
        SelectedFormat = null;
        Formats = null;
        SelectedSection = null;
        Sections?.Clear();
        Sections = null;
    }

    private void CalcPlayerHeight()
    {
        if (PlayerWidth <= 0 || Player.IsFullScreen || Player.IsCompactOverlay)
        {
            return;
        }

        double ratioWidth = 9.0;
        double ratioHeight = 16.0;
        if (_currentPart is { IsVertical: false })
        {
            ratioWidth = 16.0;
            ratioHeight = 9.0;
        }

        PlayerHeight = PlayerWidth * ratioHeight / ratioWidth;
    }

    private PlayerPartItem? FindInitialPart(string? initialVideoId = null)
    {
        if (_parts?.Count == 1)
        {
            return _parts[0];
        }

        PlayerPartItem? part = null;
        if (!string.IsNullOrEmpty(initialVideoId) && _parts is not null)
        {
            part = _parts.FirstOrDefault(p => p.VideoId == initialVideoId);
        }

        return part ?? _parts?.FirstOrDefault();
    }

    private void LoadInitialProgress(long? initialPositionMs = null)
    {
        _initialProgress = initialPositionMs is > 0 ? (int)(initialPositionMs.Value / 1000L) : 0;
    }

    private PlayerPartItem? FindNextEpisodePart()
    {
        if (_parts is null || _currentPart is null)
        {
            return null;
        }

        List<PlayerPartItem> list = [.. _parts];
        int index = list.FindIndex(e => e.VideoId == _currentPart.VideoId);
        if (index >= 0 && index < list.Count - 1)
        {
            return list[index + 1];
        }

        if (CurrentLoop == VideoLoopType.List && list.Count > 0)
        {
            return list[0];
        }

        return null;
    }

    private object? FindCachedNextVideo()
    {
        if (_mediaType == MediaType.ShortVideo)
        {
            return null;
        }

        PlayerPartItem? nextEpisode = FindNextEpisodePart();
        if (nextEpisode is not null)
        {
            return nextEpisode;
        }

        if (_settings.AutoPlayNextRecommendDrama)
        {
            return _endRecommendedDrama;
        }

        return null;
    }

    private async Task<object?> ResolveNextPlayTargetAsync()
    {
        if (_mediaType == MediaType.ShortVideo)
        {
            return null;
        }

        PlayerPartItem? nextPart = FindNextEpisodePart();
        if (nextPart is not null)
        {
            return nextPart;
        }

        if (_settings.AutoPlayNextRecommendDrama)
        {
            return await GetOrFetchEndRecommendationAsync();
        }

        return null;
    }

    private PlayerPartItem? FindPreviousVideo()
    {
        if (_parts is null || _currentPart is null)
        {
            return null;
        }

        bool isListLoop = CurrentLoop == VideoLoopType.List;
        List<PlayerPartItem> list = [.. _parts];
        int index = list.FindIndex(e => e.VideoId == _currentPart.VideoId);
        if (index > 0)
        {
            return list[index - 1];
        }

        if (isListLoop && list.Count > 0)
        {
            return list[^1];
        }

        return null;
    }

    private Task<Drama?> GetOrFetchEndRecommendationAsync()
    {
        if (
            _mediaType is not (MediaType.Drama or MediaType.VideoAlbum)
            || string.IsNullOrEmpty(_mediaId)
        )
        {
            return Task.FromResult<Drama?>(null);
        }

        if (_endRecommendedDrama is not null)
        {
            return Task.FromResult<Drama?>(_endRecommendedDrama);
        }

        CancellationToken token = _pageLoadCancellationTokenSource?.Token ?? CancellationToken.None;
        return _endRecommendTask ??= FetchEndRecommendationCoreAsync(
            _mediaId,
            _mediaType == MediaType.VideoAlbum,
            token
        );
    }

    private async Task<Drama?> FetchEndRecommendationCoreAsync(
        string mediaId,
        bool isVideoAlbum,
        CancellationToken cancellationToken
    )
    {
        try
        {
            Drama? drama = await _dramaService.GetPlaybackEndRecommendationAsync(
                mediaId,
                isVideoAlbum,
                cancellationToken
            );
            if (
                !cancellationToken.IsCancellationRequested
                && _mediaId == mediaId
                && drama is not null
            )
            {
                _endRecommendedDrama = drama;
                _dispatcherQueue.TryEnqueue(InitializeNextVideo);
            }

            return drama;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"获取播完推荐下一部短剧失败: {mediaId}");
            return null;
        }
    }

    /// <summary>
    /// 后台预加载下一集媒体元数据（并在最后一集且允许连播时预取播完推荐短剧）.
    /// </summary>
    private void PreloadNextEpisodeMedia()
    {
        if (_mediaType == MediaType.ShortVideo || string.IsNullOrEmpty(_mediaId))
        {
            return;
        }

        PlayerPartItem? nextEpisode = FindNextEpisodePart();
        if (nextEpisode is null)
        {
            if (!IsLocalMode && _settings.AutoPlayNextRecommendDrama)
            {
                _ = GetOrFetchEndRecommendationAsync();
            }
            return;
        }

        if (
            string.IsNullOrEmpty(nextEpisode.VideoId)
            || (
                _preloadedEpisodeVideoId == nextEpisode.VideoId
                && _preloadedMediaList is { Count: > 0 }
            )
        )
        {
            return;
        }

        _preloadCancellationTokenSource?.Cancel();
        _preloadCancellationTokenSource?.Dispose();
        _preloadCancellationTokenSource = new CancellationTokenSource();
        CancellationToken token = _preloadCancellationTokenSource.Token;
        MediaType mediaType = _mediaType;
        string mediaId = _mediaId;
        string nextVideoId = nextEpisode.VideoId;

        _ = Task.Run(
            async () =>
            {
                try
                {
                    await Task.Delay(1000, token);
                    if (token.IsCancellationRequested)
                    {
                        return;
                    }

                    IReadOnlyList<PlaybackMedia> mediaList =
                        mediaType == MediaType.Drama
                            ? await _playbackMediaService.ResolveDramaMediaAsync(
                                mediaId,
                                nextVideoId,
                                forceRefresh: false,
                                token
                            )
                            : await _playbackMediaService.ResolveShortVideoMediaAsync(
                                nextVideoId,
                                forceRefresh: false,
                                token
                            );

                    if (mediaList is { Count: > 0 } && !token.IsCancellationRequested)
                    {
                        _preloadedEpisodeVideoId = nextVideoId;
                        _preloadedMediaList = mediaList;

                        PlaybackMedia? matchedMedia = MediaQualityHelper.SelectBestMedia(
                            mediaList,
                            _settings.PlaybackPreferQuality
                        );

                        if (
                            matchedMedia is not null
                            && !string.IsNullOrEmpty(matchedMedia.Url)
                            && Player is FFmpegPlayerViewModel ffmpegVm
                        )
                        {
                            await ffmpegVm.PreloadSourceAsync(
                                matchedMedia.Url,
                                matchedMedia.DecryptionKey,
                                matchedMedia.Referer
                            );
                        }
                    }
                }
                catch { }
            },
            token
        );
    }

    private void InitializeNextVideo()
    {
        if (IsLocalMode)
        {
            HasNextVideo = FindCachedNextVideo() is not null;
            return;
        }

        object? next = FindCachedNextVideo();
        HasNextVideo =
            next is not null
            || (
                _mediaType is MediaType.Drama or MediaType.VideoAlbum
                && _settings.AutoPlayNextRecommendDrama
            );
        if (next is PlayerPartItem part)
        {
            NextVideoTip = string.Format(
                Strings.Resources.PlayNextPartTipFormat,
                string.Format(Strings.Resources.EpisodeNumberFormat, part.Number)
            );
        }
        else if (next is Drama rec)
        {
            NextVideoTip = string.Format(Strings.Resources.PlayNextVideoTipFormat, rec.Title);
        }
        else if (
            _mediaType is MediaType.Drama or MediaType.VideoAlbum
            && _settings.AutoPlayNextRecommendDrama
        )
        {
            NextVideoTip = Strings.Resources.GuessYouLike;
        }
        else
        {
            NextVideoTip = string.Empty;
        }
    }

    private void ReloadPart()
    {
        if (string.IsNullOrEmpty(_currentVideoId))
        {
            return;
        }

        if (Player.Position > 0)
        {
            _initialProgress = Player.Position;
        }

        _ = InitializeMediaByVideoIdAsync(_mediaId, _currentVideoId, forceRefresh: true);
    }

    private void InitializeLoops()
    {
        VideoLoopType currentType = CurrentLoop;
        List<VideoLoopType> loops = [VideoLoopType.None, VideoLoopType.Single];
        if (_parts?.Count > 1)
        {
            loops.Add(VideoLoopType.List);
        }

        Player.AvailableLoopTypes = loops;
        if (!loops.Contains(currentType))
        {
            currentType = VideoLoopType.None;
        }

        CurrentLoop = VideoLoopType.None;
        CurrentLoop = currentType;
        Player.LoopType = currentType;
    }

    private async Task InitializeLocalPageAsync(LocalLibraryEntry entry, string? initialEpisodeId)
    {
        LocalMediaMetadata meta = entry.Metadata;
        Title = meta.Title;
        Description = meta.Description;
        AuthorName = meta.Author;

        List<PlayerPartItem> parts =
        [
            .. entry.AvailableEpisodes.Select(ep => new PlayerPartItem(
                VideoId: !string.IsNullOrEmpty(ep.VideoId) ? ep.VideoId : ep.Index.ToString(),
                Number: ep.Index,
                Title: string.IsNullOrWhiteSpace(ep.Title)
                    ? string.Format(Strings.Resources.EpisodeNumberFormat, ep.Index)
                    : ep.Title,
                Duration: TimeSpan.FromMilliseconds(Math.Max(0, ep.DurationMs)),
                IsVertical: true
            )),
        ];

        _parts = parts;
        PlayerPartItem? targetPart = (
            !string.IsNullOrEmpty(initialEpisodeId)
                ? parts.FirstOrDefault(p => p.VideoId == initialEpisodeId)
                : null
        ) ?? parts.FirstOrDefault();

        _currentPart = targetPart;
        _currentVideoId = targetPart?.VideoId ?? string.Empty;

        InsertPartSectionIfNeeded();
        InitializeLoops();

        if (targetPart is not null)
        {
            LocalEpisodeMetadata? ep = entry.AvailableEpisodes.FirstOrDefault(e =>
                e.Index == targetPart.Number
            );
            if (ep is not null)
            {
                await LoadLocalEpisodeAsync(ep);
            }
        }
        else
        {
            Player.IsPlayerDataLoading = false;
        }
    }

    private async Task LoadLocalEpisodeAsync(LocalEpisodeMetadata ep)
    {
        if (_localEntry is null)
        {
            return;
        }

        string filePath = Path.Combine(_localEntry.FolderPath, ep.FileName);
        if (!File.Exists(filePath))
        {
            IsMediaLoadFailed = true;
            Player.IsPlayerDataLoading = false;
            return;
        }

        PlaybackMedia localMedia = new()
        {
            Url = new Uri(Path.GetFullPath(filePath)).AbsoluteUri,
            Quality = ep.Quality,
            Height = ep.Quality,
            Width = ep.Quality,
        };

        _currentMediaList = [localMedia];
        InitializePlaybackMedias([localMedia]);

        if (_mediaType == MediaType.Drama)
        {
            Danmaku?.ResetData(_mediaId, _currentVideoId);
        }
        else
        {
            Danmaku?.ResetShortVideoData(_currentVideoId);
        }

        string? xmlFileName = !string.IsNullOrWhiteSpace(ep.DanmakuFileName)
            ? ep.DanmakuFileName
            : $"{ep.Index:D3}.xml";
        string xmlPath = Path.Combine(_localEntry.FolderPath, xmlFileName);
        if (File.Exists(xmlPath) && Danmaku is not null)
        {
            await Danmaku.LoadLocalDanmakuAsync(xmlPath);
        }

        InitializeNextVideo();
    }
}
