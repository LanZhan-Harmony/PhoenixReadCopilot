using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.ViewModels.Core;
using PhoenixReadCopilot.ViewModels.Items;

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
    private readonly Func<CancellationToken> _getPageToken = getPageToken;
    private readonly Func<PlayableMedia, Task> _initializePageAsync = initializePageAsync;
    private readonly Func<string, CancellationToken, Task> _refreshShortVideoDetailsAsync =
        refreshShortVideoDetailsAsync;
    private readonly Func<LocalLibraryEntry, LocalEpisodeMetadata, Task> _loadLocalEpisodeAsync =
        loadLocalEpisodeAsync;

    /// <summary>
    /// 绑定播放器核心回调与播放列表事件.
    /// </summary>
    public void Attach()
    {
        _session.Media.Player = _player;
        _session.Playlist.PlayNextRequested = () => PlayNextVideoAsync();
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
        _player.SetPlayNextAction(() => _ = PlayNextVideoAsync());
        _player.SetPlayPreviousAction(() => _ = PlayPreviousVideoAsync());
    }

    /// <summary>
    /// 切换当前分集.
    /// </summary>
    public void ChangePart(PlayerPartItem part, bool captureFrozenFrame = true)
    {
        if (part is null)
        {
            return;
        }

        _session.StatisticsTracker.OnPartChanging();
        if (captureFrozenFrame)
        {
            CaptureFrozenFrameForDanmaku();
        }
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
    public async Task PlayNextVideoAsync(bool captureFrozenFrame = true)
    {
        if (_player.IsPlayerDataLoading)
        {
            return;
        }

        object? nextPart = await _session.Playlist.ResolveNextPlayTargetAsync(_getPageToken());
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
            ChangePart(part, captureFrozenFrame);
        }
        else if (nextPart is Drama rec)
        {
            _ = _initializePageAsync(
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
            _player.BackToDefaultMode();
        }
    }

    /// <summary>
    /// 播放上一集.
    /// </summary>
    public Task PlayPreviousVideoAsync()
    {
        if (_session.Playlist.Parts is null || _player.IsPlayerDataLoading)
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
        ChangePart(prevPart);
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
            _session.Danmaku?.Resume();
            _session.StatisticsTracker.OnStateChanged(state);
            return;
        }

        _session.StatisticsTracker.OnStateChanged(state);

        if (state == PlayerState.Paused)
        {
            _ = ReportProgressIfValidAsync(_player.Position);
        }
        else if (state == PlayerState.Failed)
        {
            _ = _session.Media.InvalidateCurrentCacheAsync();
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
        _dispatcherQueue.TryEnqueue(async () =>
        {
            _session.StatisticsTracker.OnMediaEnded();
            CaptureFrozenFrameForDanmaku();
            _session.Subtitle.ClearSubtitle();
            _ = ReportProgressIfValidAsync(_player.Duration);

            if (_session.Playlist.CurrentLoop == VideoLoopType.Single)
            {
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
                    await PlayNextVideoAsync(captureFrozenFrame: false);
                    return;
                }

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
                    if (!_session.Media.IsFormatChanging)
                    {
                        _player.BackToDefaultMode();
                    }
                    return;
                }

                await PlayNextVideoAsync(captureFrozenFrame: false);
                return;
            }

            if (!_session.Metadata.IsLocalMode && _settingsService.Settings.AutoPlayNextRecommend)
            {
                Drama? rec = await _session.Playlist.GetOrFetchEndRecommendationAsync(
                    _getPageToken()
                );
                if (rec is not null)
                {
                    _ = _initializePageAsync(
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

            if (!_session.Media.IsFormatChanging)
            {
                _player.BackToDefaultMode();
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

    private void CaptureFrozenFrameForDanmaku()
    {
        /*if (_player is FFmpegPlayerViewModel ffmpegVm)
        {
            byte[]? framePixels = ffmpegVm.CaptureCurrentFrame(out int frameW, out int frameH);
            if (framePixels is not null && frameW > 0 && frameH > 0)
            {
                _session.Danmaku?.ShowFrozenFrame(framePixels, frameW, frameH);
            }
        }*/
    }
}
