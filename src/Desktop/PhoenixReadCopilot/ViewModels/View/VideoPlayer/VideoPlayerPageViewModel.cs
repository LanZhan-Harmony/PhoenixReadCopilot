using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.ViewModels.Core;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 统一媒体播放器页面视图模型（顶层协调器：页面生命周期、布局自适应与子会话编排）.
/// </summary>
internal sealed partial class VideoPlayerPageViewModel : PlayerPageViewModelBase
{
    private readonly VideoPlayerSession _session;
    private readonly INotificationService _notificationService;
    private readonly ILogger<VideoPlayerPageViewModel> _logger;
    private readonly VideoPlaybackCoordinator _playbackCoordinator;
    private readonly VideoSourceLoadCoordinator _sourceLoader;

    private CancellationTokenSource? _pageLoadCancellationTokenSource;

    [ObservableProperty]
    public partial bool IsPageLoading { get; set; }

    [ObservableProperty]
    public partial bool IsPageLoadFailed { get; set; }

    [ObservableProperty]
    public partial double PlayerWidth { get; set; }

    [ObservableProperty]
    public partial double PlayerHeight { get; set; }

    /// <summary>
    /// 视图初始化完毕.
    /// </summary>
    public event EventHandler? ViewInitialized;

    public DanmakuViewModel Danmaku => _session.Danmaku;
    public SubtitleViewModel Subtitle => _session.Subtitle;
    public VideoPlayerMetadataViewModel Metadata => _session.Metadata;
    public VideoInteractionViewModel Interaction => _session.Interaction;
    public VideoPlayerPlaylistViewModel Playlist => _session.Playlist;
    public VideoPlayerMediaViewModel Media => _session.Media;
    public VideoPlayerSectionsViewModel SectionsVm => _session.SectionsVm;
    public VideoPlayerDownloadViewModel Download => _session.Download;
    public VideoPlayerHeaderViewModel Header { get; }

    public VideoPlayerPageViewModel(
        VideoPlayerSession session,
        ISettingsService settingsService,
        IWindowService windowService,
        INotificationService notificationService,
        DispatcherQueue dispatcherQueue,
        ILoggerFactory loggerFactory
    )
        : base(settingsService, windowService)
    {
        _session = session;
        _notificationService = notificationService;
        _logger = loggerFactory.CreateLogger<VideoPlayerPageViewModel>();

        Header = _session.CreateHeader(this, BuildPlayableSnapshot, BeforeOpenInNewWindow);

        _playbackCoordinator = new VideoPlaybackCoordinator(
            _session,
            Player,
            settingsService,
            notificationService,
            dispatcherQueue,
            loggerFactory.CreateLogger<VideoPlaybackCoordinator>(),
            () => _pageLoadCancellationTokenSource?.Token ?? CancellationToken.None,
            InitializePageAsync,
            (vid, token) => _sourceLoader!.RefreshShortVideoDetailsAsync(vid, token),
            (entry, ep) => _sourceLoader!.LoadLocalEpisodeAsync(entry, ep)
        );
        _sourceLoader = new VideoSourceLoadCoordinator(
            _session,
            Player,
            dispatcherQueue,
            loggerFactory.CreateLogger<VideoSourceLoadCoordinator>(),
            part => _playbackCoordinator.ChangePart(part, "Init"),
            _playbackCoordinator.InitializeLoops,
            SyncPlayerTitleAndHeight,
            () => ViewInitialized?.Invoke(this, EventArgs.Empty)
        );

        _playbackCoordinator.Attach();
    }

    /// <inheritdoc/>
    protected override string GetPageKey() => nameof(VideoPlayerPage);

    /// <inheritdoc/>
    protected override double GetDefaultNavColumnWidth() => 360d;

    /// <inheritdoc/>
    protected override double GetAutoHideWidthThreshold() => 900d;

    /// <inheritdoc/>
    protected override double GetAutoShowWidthThreshold() => 980d;

    partial void OnPlayerWidthChanged(double value) => CalcPlayerHeight();

    public async Task InitializePageAsync(PlayableMedia playable)
    {
        if (playable is null || string.IsNullOrWhiteSpace(playable.MediaId))
        {
            return;
        }

        CancelPageLoad();
        _playbackCoordinator.StopStallMonitor();
        Media.CancelDashLoad();
        Media.CancelPreload();

        // 切换不同媒体时，先快照旧进度并在后台异步上报
        if (
            !string.IsNullOrEmpty(Metadata.DramaId)
            && (Metadata.DramaId != playable.MediaId || Metadata.CurrentMediaType != playable.Type)
            && !string.IsNullOrEmpty(Metadata.CurrentVideoId)
            && Player is { Position: > 0, IsPlayerDataLoading: false }
        )
        {
            _ = _session.ProgressReporter.ReportSnapshotAsync(
                Metadata,
                Playlist.CurrentPart,
                Player.Position
            );
        }

        await _session.StatisticsTracker.EndCurrentPartAsync();
        _session.StatisticsTracker.EnsureFlusherRegistered();
        Player.ReleaseCurrentSource();
        ClearView();
        Player.CancelNotification();
        Player.IsSeparatorWindowPlayer = IsSeparatorWindowPlayer;

        _pageLoadCancellationTokenSource = new CancellationTokenSource();
        CancellationToken pageToken = _pageLoadCancellationTokenSource.Token;
        Metadata.BeginMediaContext(playable);
        Player.IsIncognito = playable.IsIncognito;
        Interaction.SyncRelatedDramaReservationState();
        IsPageLoading = true;
        Player.IsPlayerDataLoading = true;

        Metadata.ApplyInitialPlayableData(playable);
        _session.StatisticsTracker.SyncPlayableMetadata(playable);
        _logger.ZLogInformation(
            $"打开媒体 type={playable.Type} id={playable.MediaId} title={playable.Title} local={playable.LocalEntry is not null} initialEp={playable.InitialEpisodeId ?? "<none>"}"
        );
        SyncPlayerTitleAndHeight();
        Media.InitialProgress = playable.InitialPositionMs is > 0
            ? (int)(playable.InitialPositionMs.Value / 1000L)
            : 0;

        VideoPlayerInfoSectionDetailViewModel infoSection = new(
            Metadata,
            Interaction,
            Download,
            SwitchToOnlinePlaybackAsync
        );
        SectionsVm.InitializeBaseSections(infoSection, playable.InitialEpisodeId);
        _playbackCoordinator.InitializeLoops();

        string? initialEpisodeId = playable.InitialEpisodeId;
        if (
            Metadata.CurrentMediaType == MediaType.ShortVideo
            && string.IsNullOrEmpty(initialEpisodeId)
        )
        {
            initialEpisodeId = playable.MediaId;
        }

        if (!Metadata.IsLocalMode)
        {
            _ = Interaction.RefreshFavoriteStateAsync(
                Metadata.CurrentMediaType == MediaType.ShortVideo
                    ? initialEpisodeId!
                    : Metadata.DramaId,
                Interaction.GetFavoriteContentType(),
                pageToken
            );
        }

        try
        {
            await _sourceLoader.LoadAsync(playable, initialEpisodeId, pageToken);
        }
        catch (Exception ex)
            when (ex is not TaskCanceledException and not OperationCanceledException)
        {
            IsPageLoadFailed = true;
            Player.IsPlayerDataLoading = false;
            _logger.ZLogError(
                ex,
                $"尝试加载媒体 {playable.MediaId} ({Metadata.CurrentMediaType}) 时失败."
            );
        }
        finally
        {
            IsPageLoading = false;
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

    [RelayCommand]
    public async Task CleanAsync()
    {
        CancelPageLoad();
        _playbackCoordinator.StopStallMonitor();
        Media.CancelDashLoad();
        Media.CancelPreload();

        if (
            !string.IsNullOrEmpty(Metadata.DramaId)
            && !string.IsNullOrEmpty(Metadata.CurrentVideoId)
            && Player is { Position: > 0, IsPlayerDataLoading: false }
        )
        {
            _ = _session.ProgressReporter.ReportSnapshotAsync(
                Metadata,
                Playlist.CurrentPart,
                Player.Position
            );
        }

        if (Player is not null)
        {
            await Player.CloseAsync();
        }

        await _session.StatisticsTracker.CloseAsync();
        Player?.IsIncognito = false;
        ClearView();
        Subtitle?.ClearAll();
        Danmaku.ClearAll();
    }

    public void Clean() => _ = CleanAsync();

    private async Task SwitchToOnlinePlaybackAsync()
    {
        if (!Metadata.IsLocalMode)
        {
            return;
        }

        CancellationToken pageToken = _pageLoadCancellationTokenSource?.Token
            ?? CancellationToken.None;
        long? currentPositionMs = Player.Position > 0 ? Player.Position * 1000L : null;
        PlayableMedia? onlinePlayable = await Media.TryResolveOnlinePlayableAsync(
            currentPositionMs,
            pageToken
        );

        if (pageToken.IsCancellationRequested)
        {
            return;
        }

        if (onlinePlayable is null)
        {
            _notificationService.ShowInAppNotification(
                Strings.Resources.OnlinePlaybackUnavailable,
                NotificationType.Warning
            );
            return;
        }

        await InitializePageAsync(onlinePlayable with { IsIncognito = Metadata.IsIncognito });
    }

    private void SyncPlayerTitleAndHeight()
    {
        Player.Title = Metadata.Title;
        CalcPlayerHeight();
    }

    private void CalcPlayerHeight()
    {
        if (PlayerWidth <= 0 || Player.IsFullScreen || Player.IsCompactOverlay)
        {
            return;
        }

        double ratioWidth = 9.0;
        double ratioHeight = 16.0;
        if (Playlist.CurrentPart is { IsVertical: false })
        {
            ratioWidth = 16.0;
            ratioHeight = 9.0;
        }

        PlayerHeight = PlayerWidth * ratioHeight / ratioWidth;
    }

    private void ClearView()
    {
        IsPageLoadFailed = false;
        _session.ResetAll();
    }

    private void BeforeOpenInNewWindow()
    {
        _session.StatisticsTracker.OnPartChanging();
        if (Player.Position > 0)
        {
            _ = _playbackCoordinator.ReportProgressIfValidAsync(Player.Position);
        }

        if (!Player.IsPaused)
        {
            Player.TogglePlayPause();
        }
    }

    /// <summary>
    /// 构建当前播放状态的可播放导航参数快照.
    /// </summary>
    public PlayableMedia BuildPlayableSnapshot() =>
        new(
            Metadata.DramaId,
            Metadata.DramaTitle,
            Metadata.CoverUri,
            Type: Metadata.CurrentMediaType,
            InitialEpisodeId: Metadata.CurrentVideoId,
            InitialPositionMs: Player.Position > 0 ? Player.Position * 1000L : null,
            Drama: Metadata.DramaDetails?.Drama,
            VideoAlbum: Metadata.AlbumDetails?.Album,
            ShortVideo: Metadata.CurrentShortVideo,
            IsIncognito: Metadata.IsIncognito
        );
}
