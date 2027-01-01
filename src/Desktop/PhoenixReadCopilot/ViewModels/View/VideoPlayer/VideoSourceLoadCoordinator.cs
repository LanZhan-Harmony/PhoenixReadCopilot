using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.ViewModels.Core;
using PhoenixReadCopilot.ViewModels.Items;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 播放器多媒体源加载协调器（短剧、视频合集、独立短视频、本地缓存）.
/// </summary>
internal sealed class VideoSourceLoadCoordinator(
    VideoPlayerSession session,
    PlayerViewModelBase player,
    DispatcherQueue dispatcherQueue,
    ILogger<VideoSourceLoadCoordinator> logger,
    Action<PlayerPartItem> changePart,
    Action initializeLoops,
    Action syncPlayerTitleAndHeight,
    Action notifyViewInitialized
)
{
    private readonly VideoPlayerSession _session = session;
    private readonly PlayerViewModelBase _player = player;
    private readonly DispatcherQueue _dispatcherQueue = dispatcherQueue;
    private readonly ILogger<VideoSourceLoadCoordinator> _logger = logger;
    private readonly Action<PlayerPartItem> _changePart = changePart;
    private readonly Action _initializeLoops = initializeLoops;
    private readonly Action _syncPlayerTitleAndHeight = syncPlayerTitleAndHeight;
    private readonly Action _notifyViewInitialized = notifyViewInitialized;

    /// <summary>
    /// 按媒体类型分发并加载页面数据.
    /// </summary>
    public async Task LoadAsync(
        PlayableMedia playable,
        string? initialVideoId,
        CancellationToken pageToken
    )
    {
        if (playable.LocalEntry is { } localEntry)
        {
            await InitializeLocalPageAsync(localEntry, initialVideoId);
            return;
        }

        switch (_session.Metadata.CurrentMediaType)
        {
            case MediaType.Drama:
                await InitializeDramaPageAsync(playable.MediaId, initialVideoId, pageToken);
                break;
            case MediaType.VideoAlbum:
                await InitializeVideoAlbumPageAsync(playable.MediaId, initialVideoId, pageToken);
                break;
            case MediaType.ShortVideo:
                await InitializeShortVideoPageAsync(initialVideoId!, playable, pageToken);
                break;
        }
    }

    /// <summary>
    /// 后台刷新子视频详细信息.
    /// </summary>
    public async Task RefreshShortVideoDetailsAsync(string videoId, CancellationToken pageToken)
    {
        try
        {
            ShortVideo details = await _session.ContentService.GetShortVideoDetailsAsync(
                videoId,
                forceRefresh: false,
                cancellationToken: pageToken
            );
            if (pageToken.IsCancellationRequested || _session.Metadata.CurrentVideoId != videoId)
            {
                return;
            }

            _dispatcherQueue.TryEnqueue(() =>
            {
                if (
                    pageToken.IsCancellationRequested
                    || _session.Metadata.CurrentVideoId != videoId
                )
                {
                    return;
                }

                _session.Metadata.CurrentShortVideo = details;
                ApplyShortVideoAndSync(details);
                _session.StatisticsTracker.SyncShortVideoMetadata(details);

                if (details.Author is { } author && !string.IsNullOrEmpty(author.Name))
                {
                    _session.Metadata.AlbumAuthor = author;
                    _session.Metadata.SetAuthorInfo(author);
                }

                _session.Metadata.ApplyCredits(details.Credits);
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"获取子视频 {videoId} 详情失败.");
        }
    }

    /// <summary>
    /// 加载本地单集媒体与弹幕.
    /// </summary>
    public async Task LoadLocalEpisodeAsync(LocalLibraryEntry entry, LocalItemMetadata ep)
    {
        _session.Media.LoadLocalEpisodeMedia(entry, ep);

        if (_session.Metadata.CurrentMediaType == MediaType.Drama)
        {
            _session.Danmaku?.ResetData(
                _session.Metadata.MediaId,
                _session.Metadata.CurrentVideoId
            );
        }
        else
        {
            _session.Danmaku?.ResetShortVideoData(_session.Metadata.CurrentVideoId);
        }

        string? xmlFileName = !string.IsNullOrWhiteSpace(ep.DanmakuFileName)
            ? ep.DanmakuFileName
            : $"{ep.ItemNumber:D3}.xml";
        string xmlPath = Path.Combine(entry.FolderPath, xmlFileName);
        if (File.Exists(xmlPath) && _session.Danmaku is not null)
        {
            await _session.Danmaku.LoadLocalDanmakuAsync(xmlPath);
        }

        _session.Playlist.UpdateNextVideoState();
    }

    private async Task InitializeDramaPageAsync(
        string dramaId,
        string? initialVideoId,
        CancellationToken pageToken
    )
    {
        bool hasPrelaunched = false;
        if (!string.IsNullOrEmpty(initialVideoId))
        {
            hasPrelaunched = true;
            _session.Metadata.CurrentVideoId = initialVideoId;
            _session.Interaction.SyncLikeState(initialVideoId);
            _session.Danmaku?.ResetData(dramaId, initialVideoId);
            _session.Subtitle?.ResetData(dramaId, initialVideoId);
            _ = _session.Subtitle?.InitializeAsync();
            _ = _session.Media.InitializeMediaByVideoIdAsync(dramaId, initialVideoId, pageToken);
        }

        _session.SectionsVm.StartBackgroundRecommendations(pageToken);

        DramaDetails details = await _session.ContentService.GetDramaDetailsAsync(
            dramaId,
            cancellationToken: pageToken
        );
        if (pageToken.IsCancellationRequested || _session.Metadata.MediaId != dramaId)
        {
            return;
        }

        _session.Metadata.DramaDetails = details;
        _session.SectionsVm.SetSourceNovel(dramaId, details.SourceNovel);
        _session.StatisticsTracker.SyncDramaMetadata(details);
        _session.Playlist.SetParts([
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
        ]);

        _session.Metadata.ApplyDramaView(details.Drama);
        _session.Metadata.ApplyTotalDuration(
            TimeSpan.FromTicks(details.Episodes.Sum(ep => Math.Max(0, ep.Duration.Ticks)))
        );
        _syncPlayerTitleAndHeight();

        PlayerPartItem initialPart = _session.Playlist.FindInitialPart(initialVideoId)
            ?? throw new InvalidOperationException("无法找到短剧的分集信息.");
        _session.Playlist.SetCurrentPart(initialPart);
        _session.Metadata.UpdateDisplayTitle(initialPart.Title, initialPart.Number);

        _session.SectionsVm.InitializeDramaReviews(dramaId);
        _session.SectionsVm.InsertPartSectionIfNeeded(_changePart);
        _initializeLoops();

        if (hasPrelaunched && initialPart.VideoId == initialVideoId)
        {
            _session.Metadata.ApplyDramaEpisodeStats(initialPart.Episode!);
            FinishPrelaunchedPart(initialPart, pageToken);
        }
        else
        {
            _changePart(initialPart);
        }

        _notifyViewInitialized();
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
            _session.Metadata.CurrentVideoId = initialVideoId;
            _session.Interaction.SyncLikeState(initialVideoId);
            _session.Danmaku?.ResetShortVideoData(initialVideoId);
            _ = _session.Media.InitializeMediaByVideoIdAsync(albumId, initialVideoId, pageToken);
        }

        VideoAlbumDetails details = await _session.ContentService.GetVideoAlbumDetailsAsync(
            albumId,
            cancellationToken: pageToken
        );
        if (pageToken.IsCancellationRequested || _session.Metadata.MediaId != albumId)
        {
            return;
        }

        _session.Metadata.AlbumDetails = details;
        _session.StatisticsTracker.SyncAlbumMetadata(details);
        _session.Metadata.ApplyVideoAlbumView(details.Album);
        _session.Metadata.ApplyTotalDuration(
            TimeSpan.FromTicks(details.Videos.Sum(v => Math.Max(0, v.Duration.Ticks)))
        );
        _syncPlayerTitleAndHeight();

        _session.Playlist.SetParts([
            .. details.Videos.Select(
                (v, i) =>
                {
                    string vid = v.Id;
                    return new PlayerPartItem(
                        vid,
                        i + 1,
                        string.IsNullOrWhiteSpace(v.Title)
                            ? string.Format(Strings.Resources.EpisodeNumberFormat, i + 1)
                            : v.Title,
                        v.Duration,
                        IsVertical: true,
                        ShortVideo: v
                    );
                }
            ),
        ]);

        PlayerPartItem initialPart = _session.Playlist.FindInitialPart(initialVideoId)
            ?? throw new InvalidOperationException("该视频合集暂无可播放视频.");
        _session.Playlist.SetCurrentPart(initialPart);
        _session.Metadata.UpdateDisplayTitle(initialPart.Title, initialPart.Number);

        _session.SectionsVm.InsertPartSectionIfNeeded(_changePart);
        _initializeLoops();

        if (hasPrelaunched && initialPart.VideoId == initialVideoId)
        {
            ApplyShortVideoAndSync(initialPart.ShortVideo!);
            _ = RefreshShortVideoDetailsAsync(initialPart.VideoId, pageToken);
            FinishPrelaunchedPart(initialPart, pageToken);
        }
        else
        {
            _changePart(initialPart);
        }

        _notifyViewInitialized();
    }

    private static List<PlayerPartItem> BuildShortVideoParts(IReadOnlyList<ShortVideo> videos) =>
        [
            .. videos.Select(
                (v, i) =>
                {
                    string vid = v.Id;
                    return new PlayerPartItem(
                        vid,
                        i + 1,
                        string.IsNullOrWhiteSpace(v.Title)
                            ? string.Format(Strings.Resources.EpisodeNumberFormat, i + 1)
                            : v.Title,
                        v.Duration,
                        IsVertical: true,
                        ShortVideo: v
                    );
                }
            ),
        ];

    private async Task InitializeShortVideoPageAsync(
        string videoId,
        PlayableMedia playable,
        CancellationToken pageToken
    )
    {
        IReadOnlyList<ShortVideo>? playlist = playable.ShortVideoPlaylist;
        if (playable.TrailerVideoIds is { Count: > 0 } trailerIds)
        {
            IReadOnlyList<ShortVideo> trailers =
                await _session.ContentService.GetDramaTrailersAsync(trailerIds, pageToken);
            if (pageToken.IsCancellationRequested)
            {
                return;
            }

            if (trailers.Count > 0)
            {
                playlist = trailers;
            }
        }

        if (playlist is { Count: > 0 })
        {
            List<PlayerPartItem> parts = BuildShortVideoParts(playlist);
            _session.Playlist.SetParts(parts);
            PlayerPartItem initialPlaylistPart = _session.Playlist.FindInitialPart(videoId)
                ?? parts[0];
            _session.Playlist.SetCurrentPart(initialPlaylistPart);

            if (initialPlaylistPart.ShortVideo is { } initialSv)
            {
                _session.Metadata.CurrentShortVideo = initialSv;
                _session.Metadata.ApplyShortVideoView(initialSv);
                _session.StatisticsTracker.SyncShortVideoMetadata(initialSv);
            }

            _session.SectionsVm.InsertPartSectionIfNeeded(_changePart);
            _initializeLoops();
            _changePart(initialPlaylistPart);
            _syncPlayerTitleAndHeight();
            _player.InitializeSmtc(_session.Metadata.CoverUri, _session.Metadata.Title);
            _notifyViewInitialized();
            return;
        }

        _session.Metadata.CurrentVideoId = videoId;
        _session.Playlist.SetParts(null);
        PlayerPartItem initialPart = new(
            videoId,
            1,
            _session.Metadata.Title,
            _session.Metadata.CurrentShortVideo is not null
                ? _session.Metadata.CurrentShortVideo.Duration
                : TimeSpan.Zero,
            IsVertical: true,
            ShortVideo: _session.Metadata.CurrentShortVideo
        );
        _session.Playlist.SetCurrentPart(initialPart);

        _session.Interaction.SyncLikeState(videoId, _session.Metadata.CurrentShortVideo);
        _session.Danmaku?.ResetShortVideoData(videoId);
        int shortVideoDuration = (int)(
            _session.Metadata.CurrentShortVideo?.Duration.TotalSeconds ?? 0
        );
        if (shortVideoDuration > 0)
        {
            _ = _session.Danmaku?.LoadDanmakusAsync(shortVideoDuration);
        }
        _session.SectionsVm.UpdateComments(
            CommentTarget.FromShortVideo(videoId),
            Strings.Resources.Comments
        );
        _ = _session.Media.InitializeMediaByVideoIdAsync(videoId, videoId, pageToken);

        ShortVideo details = await _session.ContentService.GetShortVideoDetailsAsync(
            videoId,
            forceRefresh: false,
            cancellationToken: pageToken
        );
        if (pageToken.IsCancellationRequested || _session.Metadata.CurrentVideoId != videoId)
        {
            return;
        }

        _session.Metadata.CurrentShortVideo = details;
        _session.StatisticsTracker.SyncShortVideoMetadata(details);
        _session.Playlist.SetCurrentPart(
            new PlayerPartItem(
                initialPart.VideoId,
                initialPart.Number,
                details.Title,
                details.Duration,
                initialPart.IsVertical,
                initialPart.Episode,
                details
            )
            {
                IsSelected = initialPart.IsSelected,
            }
        );
        _session.Metadata.ApplyShortVideoView(details);
        if (
            _session.Danmaku is { HasLoaded: false, IsLoading: false }
            && details.Duration > TimeSpan.Zero
        )
        {
            _ = _session.Danmaku.LoadDanmakusAsync((int)details.Duration.TotalSeconds);
        }
        _session.Interaction.SyncLikeState(details.Id, details);
        _session.Interaction.SyncShortVideoFavoriteState(details);
        _session.Interaction.SyncRelatedDramaReservationState();
        _syncPlayerTitleAndHeight();
        _player.InitializeSmtc(_session.Metadata.CoverUri, _session.Metadata.Title);
        _session.Playlist.UpdateNextVideoState();
        _notifyViewInitialized();
    }

    private async Task InitializeLocalPageAsync(LocalLibraryEntry entry, string? initialVideoId)
    {
        _session.Metadata.ApplyLocalMetadata(entry.Metadata);
        _session.StatisticsTracker.SyncLocalMetadata(entry);
        _syncPlayerTitleAndHeight();

        List<PlayerPartItem> parts =
        [
            .. entry.AvailableItems.Select(ep => new PlayerPartItem(
                VideoId: !string.IsNullOrEmpty(ep.ItemId) ? ep.ItemId : ep.ItemNumber.ToString(),
                Number: ep.ItemNumber,
                Title: string.IsNullOrWhiteSpace(ep.Title)
                    ? string.Format(Strings.Resources.EpisodeNumberFormat, ep.ItemNumber)
                    : ep.Title,
                Duration: TimeSpan.FromMilliseconds(Math.Max(0, ep.DurationMs)),
                IsVertical: true
            )),
        ];

        _session.Playlist.SetParts(parts);
        PlayerPartItem? targetPart = _session.Playlist.FindInitialPart(initialVideoId);
        _session.Playlist.SetCurrentPart(targetPart);
        if (targetPart is not null)
        {
            _session.Metadata.UpdateDisplayTitle(targetPart.Title, targetPart.Number);
        }

        _session.SectionsVm.InsertPartSectionIfNeeded(_changePart);
        _initializeLoops();

        if (targetPart is not null)
        {
            LocalItemMetadata? ep = entry.AvailableItems.FirstOrDefault(e =>
                e.ItemNumber == targetPart.Number
            );
            if (ep is not null)
            {
                await LoadLocalEpisodeAsync(entry, ep);
            }
        }
        else
        {
            _player.IsPlayerDataLoading = false;
        }
    }

    private void FinishPrelaunchedPart(PlayerPartItem initialPart, CancellationToken pageToken)
    {
        if (_session.Danmaku is { HasLoaded: false, IsLoading: false })
        {
            _ = _session.Danmaku.LoadDanmakusAsync((int)initialPart.Duration.TotalSeconds);
        }
        _session.Playlist.UpdateNextVideoState();
        _session.SectionsVm.UpdateSelectedPartInSection(initialPart);
        _player.InitializeSmtc(
            _session.Metadata.CoverUri,
            string.Format(
                Strings.Resources.TitleWithEpisodeFormat,
                _session.Metadata.Title,
                initialPart.Number
            )
        );
        if (_session.Media.HasCurrentMediaList)
        {
            _session.Media.PreloadNextEpisodeMedia(pageToken);
        }
    }

    private void ApplyShortVideoAndSync(ShortVideo video)
    {
        if (_session.Metadata.CurrentMediaType == MediaType.ShortVideo)
        {
            _session.Metadata.ApplyShortVideoView(video);
        }
        else
        {
            _session.Metadata.ApplyShortVideoStats(video);
        }
        _session.Interaction.SyncLikeState(video.Id, video);
        _session.Interaction.SyncShortVideoFavoriteState(video);
        _session.Interaction.SyncRelatedDramaReservationState();
    }
}
