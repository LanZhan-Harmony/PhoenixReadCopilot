using System.ComponentModel;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Core.Models.Statistics;
using PhoenixReadCopilot.ViewModels.Core;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 播放器观看时长与播放习惯统计追踪器（基于真实播放态计时，支持心跳结算与实时查询结算）.
/// </summary>
internal sealed class PlaybackStatisticsTracker(
    VideoPlayerMetadataViewModel metadata,
    VideoPlayerPlaylistViewModel playlist,
    VideoPlayerMediaViewModel media,
    DanmakuViewModel danmaku,
    IStatisticsService statisticsService
)
{
    private const long HeartbeatIntervalMs = 15_000;
    private const long MinCommitElapsedMs = 400;

    private readonly VideoPlayerMetadataViewModel _metadata = metadata;
    private readonly VideoPlayerPlaylistViewModel _playlist = playlist;
    private readonly VideoPlayerMediaViewModel _media = media;
    private readonly DanmakuViewModel _danmaku = danmaku;
    private readonly IStatisticsService _statisticsService = statisticsService;
    private readonly Lock _gate = new();

    private PlayerViewModelBase? _player;
    private IDisposable? _flusherRegistration;
    private bool _isEventsSubscribed;

    private bool _isPlaying;
    private long _segmentStartTickMs;
    private string _recordedPlayKey = string.Empty;

    private MediaType _activeMediaType = MediaType.Drama;
    private string _activeMediaId = string.Empty;
    private string _activeEpisodeId = string.Empty;
    private bool _activeIsLocal;
    private double _activeSpeed = 1.0;
    private int _activeQuality;
    private PlayerDisplayMode _activeDisplayMode = PlayerDisplayMode.Default;
    private bool _activeDanmakuEnabled;

    /// <summary>
    /// 绑定底层播放器与状态变更监听.
    /// </summary>
    public void Attach(PlayerViewModelBase player)
    {
        _player = player;
        EnsureFlusherRegistered();

        if (!_isEventsSubscribed)
        {
            _isEventsSubscribed = true;
            _media.PropertyChanged += OnMediaPropertyChanged;
            _danmaku.PropertyChanged += OnDanmakuPropertyChanged;
        }
    }

    /// <summary>
    /// 确保活跃会话结算回调已注册（兼容页面复用场景）.
    /// </summary>
    public void EnsureFlusherRegistered()
    {
        lock (_gate)
        {
            _flusherRegistration ??= _statisticsService.RegisterActiveSessionFlusher(
                FlushActiveSegmentAsync
            );
        }
    }

    /// <summary>
    /// 处理播放器状态切换.
    /// </summary>
    public void OnStateChanged(PlayerState state)
    {
        if (state == PlayerState.Playing)
        {
            bool shouldRecordPlay = false;
            MediaType mediaType;
            string mediaId;
            string episodeId;
            bool isLocal;

            lock (_gate)
            {
                if (_metadata.IsIncognito || string.IsNullOrWhiteSpace(_metadata.DramaId))
                {
                    return;
                }

                if (!_isPlaying)
                {
                    _isPlaying = true;
                    _segmentStartTickMs = Environment.TickCount64;
                }

                CaptureActiveContextLocked();
                mediaType = _activeMediaType;
                mediaId = _activeMediaId;
                episodeId = _activeEpisodeId;
                isLocal = _activeIsLocal;

                string playKey = $"{mediaType}:{mediaId}:{episodeId}";
                if (!string.Equals(_recordedPlayKey, playKey, StringComparison.OrdinalIgnoreCase))
                {
                    _recordedPlayKey = playKey;
                    shouldRecordPlay = true;
                }
            }

            if (shouldRecordPlay)
            {
                _ = _statisticsService.RecordMediaPlayAsync(
                    mediaType,
                    mediaId,
                    episodeId,
                    isLocal,
                    BuildCurrentMediaInfo()
                );
            }
            return;
        }

        _ = CommitSegmentAsync(isCompleted: false, keepPlaying: false);
    }

    /// <summary>
    /// 进度心跳触发（每 15 秒结算一次增量，防进程异常关闭丢数据）.
    /// </summary>
    public void OnProgressTick()
    {
        bool shouldHeartbeat;
        lock (_gate)
        {
            shouldHeartbeat =
                _isPlaying && Environment.TickCount64 - _segmentStartTickMs >= HeartbeatIntervalMs;
        }

        if (shouldHeartbeat)
        {
            _ = CommitSegmentAsync(isCompleted: false, keepPlaying: true);
        }
    }

    /// <summary>
    /// 播放倍速、清晰度、显示模式或弹幕开关变化时，先结算前一段再按新配置继续.
    /// </summary>
    public void OnConfigChanged()
    {
        _ = CommitAndRefreshConfigAsync();
    }

    /// <summary>
    /// 分集或窗口切换前结算当前片段并重置单集起播计数状态.
    /// </summary>
    public void OnPartChanging()
    {
        _ = EndCurrentPartAsync();
    }

    /// <summary>
    /// 播放自然结束时结算当前片段并标记完播.
    /// </summary>
    public void OnMediaEnded()
    {
        _ = CommitSegmentAsync(isCompleted: true, keepPlaying: false);
    }

    /// <summary>
    /// 同步当前媒体的轻量元数据到统计字典.
    /// </summary>
    public void SyncPlayableMetadata(PlayableMedia playable)
    {
        if (playable.IsIncognito || string.IsNullOrWhiteSpace(playable.MediaId))
        {
            return;
        }

        StatisticsMediaInfo info = new()
        {
            Key = StatisticsMediaInfo.BuildKey(playable.Type, playable.MediaId),
            MediaType = playable.Type,
            MediaId = playable.MediaId,
            Title = playable.Title,
            CoverUrl = playable.LocalEntry?.CoverPath ?? string.Empty,
            Category = playable.Drama?.Category ?? string.Empty,
            Tags = playable.Drama?.Tags?.ToList() ?? [],
            AuthorId = playable.VideoAlbum?.Author.Id
                ?? playable.ShortVideo?.Author.Id
                ?? string.Empty,
            AuthorName = playable.VideoAlbum?.Author.Name
                ?? playable.ShortVideo?.Author.Name
                ?? string.Empty,
        };
        _ = _statisticsService.UpsertMediaInfoAsync(info);
    }

    /// <summary>
    /// 同步短剧详情元数据（补充完整分类、标签与演职员）.
    /// </summary>
    public void SyncDramaMetadata(DramaDetails details)
    {
        Drama drama = details.Drama;
        if (_metadata.IsIncognito || string.IsNullOrWhiteSpace(drama.Id))
        {
            return;
        }

        StatisticsMediaInfo info = new()
        {
            Key = StatisticsMediaInfo.BuildKey(MediaType.Drama, drama.Id),
            MediaType = MediaType.Drama,
            MediaId = drama.Id,
            Title = drama.Title,
            Category = drama.Category,
            Tags = drama.Tags?.ToList() ?? [],
            Credits =
            [
                .. (drama.Credits ?? [])
                    .Select(c => c.User?.Name ?? string.Empty)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Distinct()
                    .Take(5),
            ],
        };
        _ = _statisticsService.UpsertMediaInfoAsync(info);
    }

    /// <summary>
    /// 同步视频合集详情元数据.
    /// </summary>
    public void SyncAlbumMetadata(VideoAlbumDetails details)
    {
        VideoAlbum album = details.Album;
        if (_metadata.IsIncognito || string.IsNullOrWhiteSpace(album.Id))
        {
            return;
        }

        StatisticsMediaInfo info = new()
        {
            Key = StatisticsMediaInfo.BuildKey(MediaType.VideoAlbum, album.Id),
            MediaType = MediaType.VideoAlbum,
            MediaId = album.Id,
            Title = album.Title,
            AuthorId = album.Author.Id,
            AuthorName = album.Author.Name,
        };
        _ = _statisticsService.UpsertMediaInfoAsync(info);
    }

    /// <summary>
    /// 同步短视频详情元数据.
    /// </summary>
    public void SyncShortVideoMetadata(ShortVideo video)
    {
        if (_metadata.IsIncognito || string.IsNullOrWhiteSpace(video.Id))
        {
            return;
        }

        MediaType targetType = _metadata.CurrentMediaType;
        string targetId = targetType == MediaType.ShortVideo ? video.Id : _metadata.DramaId;
        if (string.IsNullOrWhiteSpace(targetId))
        {
            return;
        }

        StatisticsMediaInfo info = new()
        {
            Key = StatisticsMediaInfo.BuildKey(targetType, targetId),
            MediaType = targetType,
            MediaId = targetId,
            Title = targetType == MediaType.ShortVideo ? video.Title : _metadata.DramaTitle,
            CoverUrl = _metadata.IsLocalMode
                ? (_metadata.CoverUri?.ToString() ?? string.Empty)
                : string.Empty,
            AuthorId = video.Author.Id,
            AuthorName = video.Author.Name,
            Credits =
            [
                .. (video.Credits ?? [])
                    .Select(c => c.User?.Name ?? string.Empty)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Distinct()
                    .Take(5),
            ],
        };
        _ = _statisticsService.UpsertMediaInfoAsync(info);
    }

    /// <summary>
    /// 同步本地离线缓存作品元数据.
    /// </summary>
    public void SyncLocalMetadata(LocalLibraryEntry entry)
    {
        LocalMediaMetadata meta = entry.Metadata;
        if (_metadata.IsIncognito || string.IsNullOrWhiteSpace(meta.MediaId))
        {
            return;
        }

        StatisticsMediaInfo info = new()
        {
            Key = StatisticsMediaInfo.BuildKey(meta.MediaType, meta.MediaId),
            MediaType = meta.MediaType,
            MediaId = meta.MediaId,
            Title = meta.Title,
            CoverUrl = entry.CoverPath ?? string.Empty,
            AuthorName = meta.Author,
        };
        _ = _statisticsService.UpsertMediaInfoAsync(info);
    }

    /// <summary>
    /// 结束当前媒体/分集片段并结算未落盘耗时.
    /// </summary>
    public async Task EndCurrentPartAsync()
    {
        await CommitSegmentAsync(isCompleted: false, keepPlaying: false).ConfigureAwait(false);
        lock (_gate)
        {
            _recordedPlayKey = string.Empty;
        }
    }

    /// <summary>
    /// 页面退出或销毁时结算并注销实时结算回调.
    /// </summary>
    public async Task CloseAsync()
    {
        await EndCurrentPartAsync().ConfigureAwait(false);

        IDisposable? reg;
        lock (_gate)
        {
            reg = _flusherRegistration;
            _flusherRegistration = null;
        }
        reg?.Dispose();
    }

    private Task FlushActiveSegmentAsync() =>
        CommitSegmentAsync(isCompleted: false, keepPlaying: true);

    private async Task CommitAndRefreshConfigAsync()
    {
        await CommitSegmentAsync(isCompleted: false, keepPlaying: true).ConfigureAwait(false);
        lock (_gate)
        {
            if (_isPlaying)
            {
                CaptureActiveContextLocked();
            }
        }
    }

    private async Task CommitSegmentAsync(bool isCompleted, bool keepPlaying)
    {
        long elapsedMs;
        MediaType mediaType;
        string mediaId;
        string episodeId;
        bool isLocal;
        double speed;
        int quality;
        PlayerDisplayMode displayMode;
        bool isDanmakuEnabled;

        lock (_gate)
        {
            if (!_isPlaying && !isCompleted)
            {
                return;
            }

            long nowTick = Environment.TickCount64;
            elapsedMs = _isPlaying ? Math.Max(0, nowTick - _segmentStartTickMs) : 0;
            mediaType = _activeMediaType;
            mediaId = _activeMediaId;
            episodeId = _activeEpisodeId;
            isLocal = _activeIsLocal;
            speed = _activeSpeed;
            quality = _activeQuality;
            displayMode = _activeDisplayMode;
            isDanmakuEnabled = _activeDanmakuEnabled;

            if (keepPlaying && _isPlaying)
            {
                _segmentStartTickMs = nowTick;
            }
            else
            {
                _isPlaying = false;
                _segmentStartTickMs = 0;
            }
        }

        if (
            _metadata.IsIncognito
            || string.IsNullOrWhiteSpace(mediaId)
            || (elapsedMs < MinCommitElapsedMs && !isCompleted)
        )
        {
            return;
        }

        DateTimeOffset endTime = DateTimeOffset.Now;
        DateTimeOffset startTime = endTime.AddMilliseconds(-elapsedMs);

        await _statisticsService
            .RecordPlaybackSegmentAsync(
                new PlaybackSegmentRecord(
                    startTime,
                    endTime,
                    mediaType,
                    mediaId,
                    episodeId,
                    isLocal,
                    isCompleted,
                    speed,
                    quality,
                    displayMode,
                    isDanmakuEnabled,
                    BuildCurrentMediaInfo(mediaType, mediaId)
                )
            )
            .ConfigureAwait(false);
    }

    private void CaptureActiveContextLocked()
    {
        _activeMediaType = _metadata.CurrentMediaType;
        _activeMediaId = _metadata.DramaId;
        _activeEpisodeId = !string.IsNullOrWhiteSpace(_metadata.CurrentVideoId)
            ? _metadata.CurrentVideoId
            : (_playlist.CurrentPart?.VideoId ?? string.Empty);
        _activeIsLocal = _metadata.IsLocalMode;
        _activeSpeed = _player?.Speed > 0 ? _player.Speed : 1.0;
        _activeQuality = _media.SelectedFormat?.Data.Quality ?? 0;
        _activeDisplayMode = ResolveDisplayMode();
        _activeDanmakuEnabled = _danmaku.IsShowDanmaku;
    }

    private PlayerDisplayMode ResolveDisplayMode()
    {
        if (_player is null)
        {
            return PlayerDisplayMode.Default;
        }

        if (_player.IsFullScreen)
        {
            return PlayerDisplayMode.FullScreen;
        }
        if (_player.IsCompactOverlay)
        {
            return PlayerDisplayMode.CompactOverlay;
        }
        if (_player.IsFullWindow)
        {
            return PlayerDisplayMode.FullWindow;
        }
        return PlayerDisplayMode.Default;
    }

    private StatisticsMediaInfo? BuildCurrentMediaInfo(
        MediaType? overrideType = null,
        string? overrideMediaId = null
    )
    {
        MediaType mediaType = overrideType ?? _metadata.CurrentMediaType;
        string mediaId = overrideMediaId ?? _metadata.DramaId;
        if (string.IsNullOrWhiteSpace(mediaId))
        {
            return null;
        }

        Drama? drama = _metadata.DramaDetails?.Drama;
        VideoAlbum? album = _metadata.AlbumDetails?.Album;
        ShortVideo? sv = _metadata.CurrentShortVideo;

        string title = !string.IsNullOrWhiteSpace(_metadata.DramaTitle)
            ? _metadata.DramaTitle
            : _metadata.Title;

        return new StatisticsMediaInfo
        {
            Key = StatisticsMediaInfo.BuildKey(mediaType, mediaId),
            MediaType = mediaType,
            MediaId = mediaId,
            Title = title,
            CoverUrl = _metadata.IsLocalMode
                ? (_metadata.CoverUri?.ToString() ?? string.Empty)
                : string.Empty,
            Category = drama?.Category ?? string.Empty,
            Tags = _metadata.Tags?.ToList() ?? drama?.Tags?.ToList() ?? [],
            AuthorId = album?.Author.Id ?? sv?.Author.Id ?? string.Empty,
            AuthorName = !string.IsNullOrWhiteSpace(_metadata.AuthorName)
                ? _metadata.AuthorName
                : (album?.Author.Name ?? sv?.Author.Name ?? string.Empty),
            Credits =
            [
                .. (_metadata.Credits ?? [])
                    .Select(c => c.Name)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Distinct()
                    .Take(5),
            ],
        };
    }

    private void OnMediaPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(VideoPlayerMediaViewModel.SelectedFormat))
        {
            OnConfigChanged();
        }
    }

    private void OnDanmakuPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DanmakuViewModel.IsShowDanmaku))
        {
            OnConfigChanged();
        }
    }
}
