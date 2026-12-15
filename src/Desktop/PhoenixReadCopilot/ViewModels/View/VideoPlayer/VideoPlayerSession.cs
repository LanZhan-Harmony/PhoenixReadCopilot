using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.ViewModels.Components;
using PhoenixReadCopilot.ViewModels.Core;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 播放器页面组件会话（统一创建并共享同一份页面级子视图模型与协调器）.
/// </summary>
internal sealed class VideoPlayerSession
{
    public VideoPlayerMetadataViewModel Metadata { get; }
    public VideoInteractionViewModel Interaction { get; }
    public VideoPlayerPlaylistViewModel Playlist { get; }
    public VideoPlayerMediaViewModel Media { get; }
    public VideoPlayerSectionsViewModel SectionsVm { get; }
    public VideoPlayerDownloadViewModel Download { get; }
    public PlaybackProgressReporter ProgressReporter { get; }
    public PlaybackStatisticsTracker StatisticsTracker { get; }
    public DanmakuViewModel Danmaku { get; }
    public SubtitleViewModel Subtitle { get; }
    public IContentService ContentService { get; }

    private readonly PinnerViewModel _pinnerViewModel;
    private readonly INotificationService _notificationService;

    public VideoPlayerSession(
        ILoggerFactory loggerFactory,
        DanmakuViewModel danmaku,
        SubtitleViewModel subtitle,
        CommentMainViewModel comments,
        DramaReviewSectionDetailViewModel dramaReviews,
        ISettingsService settingsService,
        INotificationService notificationService,
        INavigationService navigationService,
        PinnerViewModel pinnerViewModel,
        DispatcherQueue dispatcherQueue,
        IContentService contentService,
        IHistoryService historyService,
        IPlaybackMediaService playbackMediaService,
        IFavoriteService favoriteService,
        ILikeService likeService,
        IFollowService followService,
        IShareService shareService,
        IReservationService reservationService,
        IStatisticsService statisticsService,
        IViewLaterService viewLaterService
    )
    {
        ContentService = contentService;
        _pinnerViewModel = pinnerViewModel;
        _notificationService = notificationService;
        Danmaku = danmaku;
        Subtitle = subtitle;

        Metadata = new VideoPlayerMetadataViewModel(notificationService, followService);
        Interaction = new VideoInteractionViewModel(
            Metadata,
            likeService,
            favoriteService,
            followService,
            shareService,
            reservationService,
            viewLaterService,
            navigationService,
            notificationService,
            dispatcherQueue,
            loggerFactory.CreateLogger<VideoInteractionViewModel>()
        );
        Playlist = new VideoPlayerPlaylistViewModel(
            Metadata,
            contentService,
            settingsService,
            dispatcherQueue,
            loggerFactory.CreateLogger<VideoPlayerPlaylistViewModel>()
        );
        Media = new VideoPlayerMediaViewModel(
            Metadata,
            Playlist,
            playbackMediaService,
            contentService,
            settingsService,
            loggerFactory.CreateLogger<VideoPlayerMediaViewModel>()
        );
        SectionsVm = new VideoPlayerSectionsViewModel(
            Metadata,
            Playlist,
            comments,
            dramaReviews,
            contentService,
            settingsService,
            loggerFactory.CreateLogger<VideoPlayerSectionsViewModel>()
        );
        Download = new VideoPlayerDownloadViewModel(Metadata, Playlist);
        ProgressReporter = new PlaybackProgressReporter(
            historyService,
            settingsService,
            loggerFactory.CreateLogger<PlaybackProgressReporter>()
        );
        StatisticsTracker = new PlaybackStatisticsTracker(
            Metadata,
            Playlist,
            Media,
            danmaku,
            statisticsService
        );
    }

    /// <summary>
    /// 创建绑定到页面布局与窗口动作的顶部标题栏视图模型.
    /// </summary>
    public VideoPlayerHeaderViewModel CreateHeader(
        LayoutPageViewModelBase layout,
        Func<PlayableMedia> buildPlayableSnapshot,
        Action beforeOpenInNewWindow
    ) =>
        new(
            layout,
            Metadata,
            Interaction,
            _pinnerViewModel,
            _notificationService,
            buildPlayableSnapshot,
            beforeOpenInNewWindow
        );

    /// <summary>
    /// 重置全部子视图模型状态.
    /// </summary>
    public void ResetAll()
    {
        Metadata.Reset();
        Interaction.Reset();
        Playlist.Reset();
        Media.Reset();
        SectionsVm.Reset();
    }
}
