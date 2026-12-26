using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.ViewModels.Core;
using PhoenixReadCopilot.ViewModels.Items;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 播放器事件桥接与分集切换协调器.
/// </summary>
internal sealed class VideoPlaybackCoordinator(
    VideoPlayerSession session,
    PlayerViewModelBase player,
    ISettingsService settingsService,
    INotificationService notificationService,
    DispatcherQueue dispatcherQueue,
    ILogger<VideoPlaybackCoordinator> logger,
    Func<CancellationToken> getPageToken,
    Func<PlayableMedia, Task> initializePageAsync,
    Func<string, CancellationToken, Task> refreshShortVideoDetailsAsync,
    Func<LocalLibraryEntry, LocalEpisodeMetadata, Task> loadLocalEpisodeAsync
)
{
    private readonly VideoPlayerSession _session = session;
    private readonly PlayerViewModelBase _player = player;
    private readonly ISettingsService _settingsService = settingsService;
    private readonly INotificationService _notificationService = notificationService;
    private readonly DispatcherQueue _dispatcherQueue = dispatcherQueue;
    private readonly ILogger<VideoPlaybackCoordinator> _logger = logger;
    private readonly Func<CancellationToken> _getPageToken = getPageToken;
    private readonly Func<PlayableMedia, Task> _initializePageAsync = initializePageAsync;
    private readonly Func<string, CancellationToken, Task> _refreshShortVideoDetailsAsync =
        refreshShortVideoDetailsAsync;
    private readonly Func<LocalLibraryEntry, LocalEpisodeMetadata, Task> _loadLocalEpisodeAsync =
        loadLocalEpisodeAsync;

    private static readonly TimeSpan OpeningTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan BufferingTimeout = TimeSpan.FromSeconds(12);

    private bool _isAdvancingEpisode;
    private bool _hasStartedPlayingCurrentLoad;
    private bool _isRecoveringPlayback;
    private DispatcherTimer? _stallTimer;

    /// <summary>
    /// 绑定播放器核心回调与播放列表事件.
    /// </summary>
    public void Attach()
    {
        _session.Media.Player = _player;
        _session.Playlist.PlayNextRequested = () => PlayNextVideoAsync("ManualNext");
        _session.Playlist.PlayPreviousRequested = PlayPreviousVideoAsync;
        _session.Playlist.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(VideoPlayerPlaylistViewModel.CurrentLoop))
            {
                if (_player.LoopType != _session.Playlist.CurrentLoop)
                {
                    _player.LoopType = _session.Playlist.CurrentLoop;
                }
                _session.Playlist.UpdateNextVideoState();
                SyncSmtcNavigationState();
            }
        };

        _session.StatisticsTracker.Attach(_player);
        _player.SetProgressAction(OnProgressChanged);
        _player.SetStateAction(OnStateChanged);
        _player.SetEndAction(OnMediaEnded);
        _player.SetReloadAction(ReloadPart);
        _player.SetSpeedAction(OnSpeedChanged);
        _player.SetWindowStateChangeAction(() => _session.StatisticsTracker.OnConfigChanged());
        _player.SetLoopTypeAction(value => _session.Playlist.CurrentLoop = value);
        _player.SetPlayNextAction(() => _ = PlayNextVideoAsync("ManualNext"));
        _player.SetPlayPreviousAction(() => _ = PlayPreviousVideoAsync());
    }

    /// <summary>
    /// 切换当前分集.
    /// </summary>
    public void ChangePart(PlayerPartItem part, string reason = "Manual")
    {
        if (part is null)
        {
            return;
        }

        PlayerPartItem? previousPart = _session.Playlist.CurrentPart;
        _logger.ZLogInformation(
            $"切换分集 reason={reason} type={_session.Metadata.CurrentMediaType} id={_session.Metadata.DramaId} title={_session.Metadata.DramaTitle} from=#{previousPart?.Number ?? 0}/{previousPart?.VideoId ?? "<none>"} to=#{part.Number}/{part.VideoId} initialPos={_session.Media.InitialProgress}"
        );

        _session.StatisticsTracker.OnPartChanging();
        StopStallMonitor();
        _hasStartedPlayingCurrentLoad = false;
        _player.ReleaseCurrentSource(clearSource: false);

        if (_session.Media.InitialProgress == 0)
        {
            _session.Media.InitialProgress = -1;
        }

        _session.Playlist.SetCurrentPart(part);
        _player.CancelNotification();

        if (_session.Metadata is { IsLocalMode: true, LocalEntry: { } localEntry })
        {
            LocalEpisodeMetadata? localEp = localEntry.AvailableEpisodes.FirstOrDefault(e =>
                e.Index == part.Number
                || (!string.IsNullOrEmpty(part.VideoId) && e.VideoId == part.VideoId)
            );
            if (localEp is not null)
            {
                _ = _loadLocalEpisodeAsync(localEntry, localEp);
            }
            _session.Metadata.UpdateDisplayTitle(part.Title, part.Number);
            _session.Playlist.UpdateNextVideoState();
            SyncSmtcNavigationState();
            _session.SectionsVm.UpdateSelectedPartInSection(part);
            return;
        }

        if (_session.Metadata.CurrentMediaType == MediaType.Drama && part.Episode is { } ep)
        {
            _session.Interaction.SyncLikeState(ep.VideoId);
            _session.Metadata.ApplyDramaEpisodeStats(ep);
            _session.Metadata.UpdateDisplayTitle(part.Title, part.Number);
            _session.Danmaku?.ResetData(_session.Metadata.DramaId, ep.VideoId);
            _session.Subtitle?.ResetData(_session.Metadata.DramaId, ep.VideoId);
            _session.SectionsVm.UpdateComments(
                CommentTarget.FromEpisode(_session.Metadata.DramaId, ep.VideoId),
                Strings.Resources.EpisodeComments
            );
            _ = _session.Subtitle?.InitializeAsync();
        }
        else if (part.ShortVideo is { } sv)
        {
            _session.Metadata.CurrentShortVideo = sv;
            if (_session.Metadata.CurrentMediaType == MediaType.ShortVideo)
            {
                _session.Metadata.ApplyShortVideoView(sv);
            }
            else
            {
                _session.Metadata.ApplyShortVideoStats(sv);
            }
            _session.Metadata.UpdateDisplayTitle(part.Title, part.Number);
            _session.Interaction.SyncLikeState(sv.Id, sv);
            _session.Interaction.SyncShortVideoFavoriteState(sv);
            _session.Danmaku?.ResetShortVideoData(part.VideoId);
            _session.SectionsVm.UpdateComments(
                CommentTarget.FromShortVideo(part.VideoId),
                _session.Metadata.CurrentMediaType == MediaType.VideoAlbum
                    ? Strings.Resources.EpisodeComments
                    : Strings.Resources.Comments
            );
            CancellationToken token = _getPageToken();
            if (token != CancellationToken.None)
            {
                _ = _refreshShortVideoDetailsAsync(part.VideoId, token);
            }
        }

        int partDuration = (int)part.Duration.TotalSeconds;
        _ = _session.Danmaku?.LoadDanmakusAsync(partDuration);
        _ = _session.Media.InitializeMediaByVideoIdAsync(
            _session.Metadata.DramaId,
            part.VideoId,
            _getPageToken()
        );

        _session.Playlist.UpdateNextVideoState();
        SyncSmtcNavigationState();
        _session.SectionsVm.UpdateSelectedPartInSection(part);
    }

    /// <summary>
    /// 播放下一集或播完推荐短剧.
    /// </summary>
    public async Task PlayNextVideoAsync(string reason = "ManualNext")
    {
        if (_player.IsPlayerDataLoading || _isAdvancingEpisode)
        {
            return;
        }

        _isAdvancingEpisode = true;
        string startVideoId = _session.Metadata.CurrentVideoId;
        try
        {
            object? nextPart = await _session.Playlist.ResolveNextPlayTargetAsync(_getPageToken());
            if (_session.Metadata.CurrentVideoId != startVideoId)
            {
                return;
            }

            if (nextPart is null)
            {
                _notificationService.ShowInAppNotification(
                    Strings.Resources.AlreadyLastEpisode,
                    NotificationType.Information
                );
                _player.BackToDefaultMode();
                return;
            }

            _session.Media.InitialProgress = 0;

            if (nextPart is PlayerPartItem part)
            {
                ChangePart(part, reason);
            }
            else if (nextPart is Drama rec)
            {
                _ = _initializePageAsync(
                    new PlayableMedia(
                        rec.Id,
                        rec.Title,
                        UriHelper.TryCreateAbsolute(rec.CoverUrl),
                        MediaType.Drama,
                        Drama: rec,
                        IsIncognito: _session.Metadata.IsIncognito
                    )
                );
            }
            else
            {
                _player.BackToDefaultMode();
            }
        }
        finally
        {
            _isAdvancingEpisode = false;
        }
    }

    /// <summary>
    /// 播放上一集.
    /// </summary>
    public Task PlayPreviousVideoAsync()
    {
        if (_session.Playlist.Parts is null || _player.IsPlayerDataLoading || _isAdvancingEpisode)
        {
            return Task.CompletedTask;
        }

        PlayerPartItem? prevPart = _session.Playlist.FindPreviousVideo();
        if (prevPart is null)
        {
            _notificationService.ShowInAppNotification(
                Strings.Resources.AlreadyFirstEpisode,
                NotificationType.Information
            );
            return Task.CompletedTask;
        }

        _session.Media.InitialProgress = 0;
        ChangePart(prevPart, "Previous");
        return Task.CompletedTask;
    }

    /// <summary>
    /// 初始化可用循环模式并同步至底层播放器.
    /// </summary>
    public void InitializeLoops()
    {
        List<VideoLoopType> loops = _session.Playlist.ResolveAvailableLoops();
        _player.AvailableLoopTypes = loops;
        _player.LoopType = _session.Playlist.CurrentLoop;
        SyncSmtcNavigationState();
    }

    private void SyncSmtcNavigationState() =>
        _player.UpdateSmtcNavigationState(
            _session.Playlist.FindPreviousVideo() is not null,
            _session.Playlist.HasNextVideo
        );

    /// <summary>
    /// 若状态有效则上报当前播放进度.
    /// </summary>
    public Task ReportProgressIfValidAsync(int progress)
    {
        if (
            string.IsNullOrEmpty(_session.Metadata.DramaId)
            || string.IsNullOrEmpty(_session.Metadata.CurrentVideoId)
            || progress == 0
            || _player.IsPlayerDataLoading
        )
        {
            return Task.CompletedTask;
        }

        return _session.ProgressReporter.ReportSnapshotAsync(
            _session.Metadata,
            _session.Playlist.CurrentPart,
            progress
        );
    }

    private void OnProgressChanged(int progress, int duration)
    {
        if (
            _session.Danmaku is { HasLoaded: false, IsLoading: false }
            && !_session.Danmaku.IsEmpty()
        )
        {
            _ = _session.Danmaku.LoadDanmakusAsync(duration);
        }

        _session.Danmaku?.UpdatePosition(progress);
        _session.Subtitle?.UpdatePosition(progress);
        _session.StatisticsTracker.OnProgressTick();
    }

    /// <summary>
    /// 停止加载与缓冲超时监控定时器.
    /// </summary>
    public void StopStallMonitor()
    {
        if (_stallTimer is not null)
        {
            _stallTimer.Stop();
        }
    }

    private void StartStallMonitor(TimeSpan timeout)
    {
        if (_session.Metadata.IsLocalMode)
        {
            return;
        }

        if (_stallTimer is null)
        {
            _stallTimer = new DispatcherTimer();
            _stallTimer.Tick += OnStallTimerTick;
        }

        _stallTimer.Stop();
        _stallTimer.Interval = timeout;
        _stallTimer.Start();
    }

    private void OnStallTimerTick(object? sender, object e)
    {
        StopStallMonitor();
        if (
            _session.Metadata.IsLocalMode
            || _isAdvancingEpisode
            || _isRecoveringPlayback
            || (_player.IsPaused && !_player.IsBuffering)
        )
        {
            return;
        }

        _ = TryRecoverPlaybackAsync(isFailure: false);
    }

    private async Task TryRecoverPlaybackAsync(bool isFailure)
    {
        if (
            _isRecoveringPlayback
            || _isAdvancingEpisode
            || _session.Metadata.IsLocalMode
            || string.IsNullOrEmpty(_session.Metadata.CurrentVideoId)
        )
        {
            return;
        }

        _isRecoveringPlayback = true;
        int resumePos = Math.Max(0, _player.Position);
        try
        {
            bool recovered = await _session.Media.TryFallbackCurrentFormatAsync(
                resumePos,
                _getPageToken()
            );
            if (!recovered)
            {
                _logger.ZLogWarning(
                    $"当前分集所有备用 URL 与重拉尝试均已耗尽，停止自动重试 (videoId={_session.Metadata.CurrentVideoId}, isFailure={isFailure})."
                );
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.ZLogWarning(
                ex,
                $"尝试恢复播放失败 (videoId={_session.Metadata.CurrentVideoId}, isFailure={isFailure})."
            );
        }
        finally
        {
            _isRecoveringPlayback = false;
        }
    }

    private void OnStateChanged(PlayerState state)
    {
        if (
            string.IsNullOrEmpty(_session.Metadata.DramaId)
            && string.IsNullOrEmpty(_session.Metadata.CurrentVideoId)
        )
        {
            return;
        }

        if (state == PlayerState.Playing)
        {
            _hasStartedPlayingCurrentLoad = true;
            StopStallMonitor();
            _session.Danmaku?.Resume();
            _session.StatisticsTracker.OnStateChanged(state);
            return;
        }

        if (state == PlayerState.Opening)
        {
            _hasStartedPlayingCurrentLoad = false;
            StartStallMonitor(OpeningTimeout);
        }
        else if (state == PlayerState.Buffering)
        {
            StartStallMonitor(_hasStartedPlayingCurrentLoad ? BufferingTimeout : OpeningTimeout);
        }
        else
        {
            StopStallMonitor();
        }

        _session.StatisticsTracker.OnStateChanged(state);

        if (state == PlayerState.Paused)
        {
            _ = ReportProgressIfValidAsync(_player.Position);
        }
        else if (state == PlayerState.Failed)
        {
            _ = _session.Media.InvalidateCurrentCacheAsync();
            _ = TryRecoverPlaybackAsync(isFailure: true);
        }

        _session.Danmaku?.Pause();
    }

    private void OnSpeedChanged(double speed)
    {
        _session.Danmaku?.ExtraSpeed = speed;
        _session.StatisticsTracker.OnConfigChanged();
    }

    private void OnMediaEnded()
    {
        string endedVideoId = _session.Metadata.CurrentVideoId;
        _dispatcherQueue.TryEnqueue(async () =>
        {
            try
            {
                if (
                    string.IsNullOrEmpty(endedVideoId)
                    || _session.Metadata.CurrentVideoId != endedVideoId
                    || _player.IsPlayerDataLoading
                    || _session.Media.IsMediaLoading
                    || _isAdvancingEpisode
                )
                {
                    return;
                }

                _session.StatisticsTracker.OnMediaEnded();
                StopStallMonitor();
                _session.Subtitle.ClearSubtitle();
                _ = ReportProgressIfValidAsync(_player.Duration);

                if (_session.Playlist.CurrentLoop == VideoLoopType.Single)
                {
                    _logger.ZLogInformation(
                        $"播完决策 action=SingleLoop type={_session.Metadata.CurrentMediaType} id={_session.Metadata.DramaId} videoId={endedVideoId} loop={_session.Playlist.CurrentLoop}"
                    );
                    _session.Danmaku?.UpdatePosition(0);
                    _player.Restart();
                    return;
                }

                if (_session.Metadata.CurrentMediaType == MediaType.ShortVideo)
                {
                    PlayerPartItem? nextShortVideo = _session.Playlist.FindNextEpisodePart();
                    if (
                        nextShortVideo is not null
                        && (
                            _settingsService.Settings.AutoPlayNextRecommend
                            || _session.Playlist.CurrentLoop == VideoLoopType.List
                        )
                    )
                    {
                        _logger.ZLogInformation(
                            $"播完决策 action=AutoNextShortVideo id={_session.Metadata.DramaId} from={endedVideoId} to={nextShortVideo.VideoId} loop={_session.Playlist.CurrentLoop}"
                        );
                        await PlayNextVideoAsync("AutoNext");
                        return;
                    }

                    _logger.ZLogInformation(
                        $"播完决策 action=StopShortVideo id={_session.Metadata.DramaId} videoId={endedVideoId} loop={_session.Playlist.CurrentLoop}"
                    );
                    if (!_session.Media.IsFormatChanging)
                    {
                        _player.BackToDefaultMode();
                    }
                    return;
                }

                PlayerPartItem? nextEpisode = _session.Playlist.FindNextEpisodePart();
                if (nextEpisode is not null)
                {
                    if (!_settingsService.Settings.AutoPlayNextEpisode)
                    {
                        _logger.ZLogInformation(
                            $"播完决策 action=StopAtEpisodeEnd type={_session.Metadata.CurrentMediaType} id={_session.Metadata.DramaId} videoId={endedVideoId} autoPlayNext=false"
                        );
                        if (!_session.Media.IsFormatChanging)
                        {
                            _player.BackToDefaultMode();
                        }
                        return;
                    }

                    _logger.ZLogInformation(
                        $"播完决策 action=AutoNextEpisode type={_session.Metadata.CurrentMediaType} id={_session.Metadata.DramaId} from={endedVideoId} to=#{nextEpisode.Number}/{nextEpisode.VideoId} loop={_session.Playlist.CurrentLoop}"
                    );
                    await PlayNextVideoAsync("AutoNext");
                    return;
                }

                if (
                    !_session.Metadata.IsLocalMode
                    && _settingsService.Settings.AutoPlayNextRecommend
                )
                {
                    Drama? rec = await _session.Playlist.GetOrFetchEndRecommendationAsync(
                        _getPageToken()
                    );
                    if (rec is not null)
                    {
                        _logger.ZLogInformation(
                            $"播完决策 action=PlayEndRecommend type={_session.Metadata.CurrentMediaType} id={_session.Metadata.DramaId} from={endedVideoId} recommendDramaId={rec.Id} recommendTitle={rec.Title}"
                        );
                        _ = _initializePageAsync(
                            new PlayableMedia(
                                rec.Id,
                                rec.Title,
                                UriHelper.TryCreateAbsolute(rec.CoverUrl),
                                MediaType.Drama,
                                Drama: rec,
                                IsIncognito: _session.Metadata.IsIncognito
                            )
                        );
                        return;
                    }
                }

                _logger.ZLogInformation(
                    $"播完决策 action=StopAtSeriesEnd type={_session.Metadata.CurrentMediaType} id={_session.Metadata.DramaId} videoId={endedVideoId} loop={_session.Playlist.CurrentLoop}"
                );
                if (!_session.Media.IsFormatChanging)
                {
                    _player.BackToDefaultMode();
                }
            }
            catch (Exception ex)
            {
                _logger.ZLogError(
                    ex,
                    $"处理播放结束回调失败 type={_session.Metadata.CurrentMediaType} id={_session.Metadata.DramaId} videoId={endedVideoId}"
                );
            }
        });
    }

    private void ReloadPart()
    {
        if (string.IsNullOrEmpty(_session.Metadata.CurrentVideoId))
        {
            return;
        }

        if (_player.Position > 0)
        {
            _session.Media.InitialProgress = _player.Position;
        }

        _ = _session.Media.InitializeMediaByVideoIdAsync(
            _session.Metadata.DramaId,
            _session.Metadata.CurrentVideoId,
            _getPageToken(),
            forceRefresh: true
        );
    }
}
