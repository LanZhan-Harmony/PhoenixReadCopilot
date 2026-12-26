using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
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
/// 播放器媒体流解析、清晰度切换与预加载视图模型.
/// </summary>
internal sealed partial class VideoPlayerMediaViewModel(
    VideoPlayerMetadataViewModel metadata,
    VideoPlayerPlaylistViewModel playlist,
    IPlaybackMediaService playbackMediaService,
    IContentService contentService,
    ISettingsService settingsService,
    ILogger<VideoPlayerMediaViewModel> logger
) : ViewModelBase
{
    private readonly VideoPlayerMetadataViewModel _metadata = metadata;
    private readonly VideoPlayerPlaylistViewModel _playlist = playlist;
    private readonly IPlaybackMediaService _playbackMediaService = playbackMediaService;
    private readonly IContentService _contentService = contentService;
    private readonly ISettingsService _settingsService = settingsService;
    private readonly ILogger<VideoPlayerMediaViewModel> _logger = logger;

    private IReadOnlyList<PlaybackMedia>? _currentMediaList;
    private CancellationTokenSource? _dashLoadCancellationTokenSource;
    private CancellationTokenSource? _preloadCancellationTokenSource;
    private string? _preloadedEpisodeVideoId;
    private IReadOnlyList<PlaybackMedia>? _preloadedMediaList;
    private readonly HashSet<string> _attemptedUrls = [with(StringComparer.Ordinal)];
    private string? _recoveryVideoId;
    private bool _hasForceRefreshedForCurrentVideo;

    /// <summary>
    /// 关联的底层播放器实例（由页面协调器注入）.
    /// </summary>
    public PlayerViewModelBase? Player { get; set; }

    /// <summary>
    /// 初始播放进度（秒），小于 0 表示从头开始或未指定.
    /// </summary>
    public int InitialProgress { get; set; }

    /// <summary>
    /// 是否正在切换清晰度.
    /// </summary>
    public bool IsFormatChanging { get; private set; }

    /// <summary>
    /// 当前是否已有已解析的媒体列表.
    /// </summary>
    public bool HasCurrentMediaList => _currentMediaList is { Count: > 0 };

    [ObservableProperty]
    public partial bool IsMediaLoading { get; set; }

    [ObservableProperty]
    public partial bool IsMediaLoadFailed { get; set; }

    [ObservableProperty]
    public partial PlayerFormatItemViewModel? SelectedFormat { get; set; }

    [ObservableProperty]
    public partial List<PlayerFormatItemViewModel>? Formats { get; set; }

    /// <summary>
    /// 根据视频 ID 解析并初始化媒体播放列表.
    /// </summary>
    public async Task InitializeMediaByVideoIdAsync(
        string mediaId,
        string videoId,
        CancellationToken pageToken,
        bool forceRefresh = false,
        string? preferredFormatKey = null,
        int? initialProgressOverride = null
    )
    {
        if (Player is null)
        {
            return;
        }

        if (
            string.IsNullOrEmpty(videoId)
            || (_metadata.CurrentMediaType == MediaType.Drama && string.IsNullOrEmpty(mediaId))
        )
        {
            Player.IsPlayerDataLoading = false;
            return;
        }

        if (_recoveryVideoId != videoId)
        {
            _recoveryVideoId = videoId;
            _hasForceRefreshedForCurrentVideo = false;
            _attemptedUrls.Clear();
        }
        else if (forceRefresh && preferredFormatKey is null)
        {
            // 用户手动重新加载时重置重试配额
            _hasForceRefreshedForCurrentVideo = false;
            _attemptedUrls.Clear();
        }

        if (initialProgressOverride is { } overridePos)
        {
            InitialProgress = Math.Max(0, overridePos);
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

        CancellationTokenSource? currentCts = null;
        try
        {
            currentCts = new CancellationTokenSource();
            _dashLoadCancellationTokenSource = currentCts;
            CancellationToken token = currentCts.Token;
            _metadata.CurrentVideoId = videoId;

            IReadOnlyList<PlaybackMedia>? mediaList;
            if (isPreloadHit)
            {
                mediaList = _preloadedMediaList;
                _preloadedEpisodeVideoId = null;
                _preloadedMediaList = null;
            }
            else if (_metadata.CurrentMediaType == MediaType.Drama)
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

            if (
                token.IsCancellationRequested
                || _metadata.DramaId != mediaId
                || _metadata.CurrentVideoId != videoId
            )
            {
                return;
            }

            if (mediaList is null || mediaList.Count == 0)
            {
                _logger.ZLogWarning(
                    $"解析媒体源返回空列表 ({_metadata.CurrentMediaType}: {mediaId} | {videoId}, forceRefresh={forceRefresh})."
                );
                IsMediaLoading = false;
                Player.IsPlayerDataLoading = false;
                return;
            }

            _currentMediaList = mediaList;
            InitializePlaybackMedias(mediaList, pageToken, token, preferredFormatKey);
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
            if (ReferenceEquals(_dashLoadCancellationTokenSource, currentCts))
            {
                IsMediaLoading = false;
            }
        }
    }

    /// <summary>
    /// 加载本地剧集文件.
    /// </summary>
    public void LoadLocalEpisodeMedia(LocalLibraryEntry entry, LocalEpisodeMetadata ep)
    {
        if (Player is null)
        {
            return;
        }

        string filePath = Path.Combine(entry.FolderPath, ep.FileName);
        if (!File.Exists(filePath))
        {
            _logger.ZLogWarning($"本地剧集文件不存在: {filePath}");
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
        InitializePlaybackMedias([localMedia], CancellationToken.None);
    }

    /// <summary>
    /// 切换清晰度并启动播放.
    /// </summary>
    public async Task ChangeFormatAsync(
        PlayerFormatItemViewModel vm,
        CancellationToken pageToken = default,
        CancellationToken loadToken = default
    )
    {
        if (
            Player is null
            || vm is null
            || loadToken.IsCancellationRequested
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

        string targetMediaId = _metadata.DramaId;
        string targetVideoId = _metadata.CurrentVideoId;

        IsFormatChanging = true;
        bool isFirstSet = SelectedFormat is null;
        SelectedFormat = vm;
        PlaybackMedia? media = vm.PlaybackMedia ?? _currentMediaList?.FirstOrDefault();
        if (media is null)
        {
            IsFormatChanging = false;
            return;
        }

        if (
            loadToken.IsCancellationRequested
            || _metadata.DramaId != targetMediaId
            || _metadata.CurrentVideoId != targetVideoId
        )
        {
            IsFormatChanging = false;
            return;
        }

        string videoUrl = media.Url;
        _attemptedUrls.Add(videoUrl);
        bool isAutoPlay = !isFirstSet || _settingsService.Settings.ShouldAutoPlay;

        if (InitialProgress == 0 && Player.Position != 0)
        {
            InitialProgress = Player.Position;
        }

        Player.DecryptionKey = media.DecryptionKey;
        Player.CustomReferer = !string.IsNullOrEmpty(media.Referer)
            ? media.Referer
            : "https://novel.snssdk.com";

        await Player.SetPlayDataAsync(
            videoUrl,
            null,
            isAutoPlay,
            InitialProgress < 0 ? 0 : InitialProgress,
            extraOptions: _playlist.CurrentPart?.VideoId ?? _metadata.CurrentVideoId
        );

        string smtcTitle =
            _playlist.CurrentPart is not null && _playlist.Parts is { Count: > 1 }
                ? string.Format(
                    Strings.Resources.TitleWithEpisodeFormat,
                    _metadata.Title,
                    _playlist.CurrentPart.Number
                )
                : _metadata.Title;
        string? smtcSubtitle =
            _playlist.Parts is { Count: > 1 }
            && !string.IsNullOrWhiteSpace(_playlist.CurrentPart?.Title)
            && !string.Equals(_playlist.CurrentPart.Title, smtcTitle, StringComparison.Ordinal)
                ? _playlist.CurrentPart.Title
                : null;
        Player.InitializeSmtc(_metadata.CoverUri, smtcTitle, smtcSubtitle);

        InitialProgress = 0;
        IsFormatChanging = false;

        PreloadNextEpisodeMedia(pageToken);
    }

    /// <summary>
    /// 后台预解析下一集媒体元数据（并在最后一集且允许连播时预取播完推荐短剧）.
    /// </summary>
    public void PreloadNextEpisodeMedia(CancellationToken pageToken)
    {
        PlayerPartItem? nextEpisode = _playlist.FindNextEpisodePart();
        if (_metadata.IsLocalMode)
        {
            return;
        }

        if (nextEpisode is null)
        {
            if (
                _metadata.CurrentMediaType is MediaType.Drama or MediaType.VideoAlbum
                && !string.IsNullOrEmpty(_metadata.DramaId)
                && _settingsService.Settings.AutoPlayNextRecommend
            )
            {
                _ = _playlist.GetOrFetchEndRecommendationAsync(pageToken);
            }
            return;
        }

        if (
            _metadata.CurrentMediaType == MediaType.Drama
            && string.IsNullOrEmpty(_metadata.DramaId)
        )
        {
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

        CancelPreload();
        _preloadCancellationTokenSource = new CancellationTokenSource();
        CancellationToken token = _preloadCancellationTokenSource.Token;
        MediaType mediaType = _metadata.CurrentMediaType;
        string mediaId = _metadata.DramaId;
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
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    _logger.ZLogDebug(
                        ex,
                        $"预加载下一集媒体源失败 ({mediaType}: {mediaId} | {nextVideoId})."
                    );
                }
            },
            token
        );
    }

    /// <summary>
    /// 探测当前本地播放内容是否可在线播放，若可播放则返回对应的在线播放参数.
    /// </summary>
    public async Task<PlayableMedia?> TryResolveOnlinePlayableAsync(
        long? currentPositionMs,
        CancellationToken cancellationToken
    )
    {
        if (!_metadata.IsLocalMode || string.IsNullOrWhiteSpace(_metadata.DramaId))
        {
            return null;
        }

        try
        {
            string mediaId = _metadata.DramaId;
            PlayerPartItem? currentPart = _playlist.CurrentPart;

            switch (_metadata.CurrentMediaType)
            {
                case MediaType.Drama:
                {
                    DramaDetails details = await _contentService.GetDramaDetailsAsync(
                        mediaId,
                        cancellationToken: cancellationToken
                    );
                    Episode? targetEp = null;
                    if (!string.IsNullOrEmpty(currentPart?.VideoId))
                    {
                        targetEp = details.Episodes.FirstOrDefault(e =>
                            e.VideoId == currentPart.VideoId
                        );
                    }
                    targetEp ??= currentPart is not null
                        ? details.Episodes.FirstOrDefault(e => e.Number == currentPart.Number)
                        : null;
                    targetEp ??= details.Episodes.FirstOrDefault();

                    if (targetEp is null || string.IsNullOrEmpty(targetEp.VideoId))
                    {
                        return null;
                    }

                    IReadOnlyList<PlaybackMedia> media =
                        await _playbackMediaService.ResolveDramaMediaAsync(
                            mediaId,
                            targetEp.VideoId,
                            forceRefresh: false,
                            cancellationToken
                        );
                    if (media.Count == 0)
                    {
                        return null;
                    }

                    return new PlayableMedia(
                        details.Drama.Id,
                        details.Drama.Title,
                        UriHelper.TryCreateAbsolute(details.Drama.CoverUrl),
                        MediaType.Drama,
                        InitialEpisodeId: targetEp.VideoId,
                        InitialPositionMs: currentPositionMs,
                        Drama: details.Drama
                    );
                }

                case MediaType.VideoAlbum:
                {
                    VideoAlbumDetails details = await _contentService.GetVideoAlbumDetailsAsync(
                        mediaId,
                        cancellationToken: cancellationToken
                    );
                    ShortVideo? targetVideo = null;
                    if (!string.IsNullOrEmpty(currentPart?.VideoId))
                    {
                        targetVideo = details.Videos.FirstOrDefault(v =>
                            v.Id == currentPart.VideoId
                        );
                    }
                    if (
                        targetVideo is null
                        && currentPart is not null
                        && currentPart.Number >= 1
                        && currentPart.Number <= details.Videos.Count
                    )
                    {
                        targetVideo = details.Videos[currentPart.Number - 1];
                    }
                    targetVideo ??= details.Videos.FirstOrDefault();

                    if (targetVideo is null)
                    {
                        return null;
                    }

                    string targetVid = targetVideo.Id;
                    if (string.IsNullOrEmpty(targetVid))
                    {
                        return null;
                    }

                    IReadOnlyList<PlaybackMedia> media =
                        await _playbackMediaService.ResolveShortVideoMediaAsync(
                            targetVid,
                            forceRefresh: false,
                            cancellationToken
                        );
                    if (media.Count == 0)
                    {
                        return null;
                    }

                    return new PlayableMedia(
                        details.Album.Id,
                        details.Album.Title,
                        UriHelper.TryCreateAbsolute(details.Album.CoverUrl),
                        MediaType.VideoAlbum,
                        InitialEpisodeId: targetVid,
                        InitialPositionMs: currentPositionMs,
                        VideoAlbum: details.Album
                    );
                }

                case MediaType.ShortVideo:
                {
                    string targetVid = !string.IsNullOrWhiteSpace(_metadata.CurrentVideoId)
                        ? _metadata.CurrentVideoId
                        : mediaId;
                    IReadOnlyList<PlaybackMedia> media =
                        await _playbackMediaService.ResolveShortVideoMediaAsync(
                            targetVid,
                            forceRefresh: false,
                            cancellationToken
                        );
                    if (media.Count == 0)
                    {
                        return null;
                    }

                    ShortVideo details = await _contentService.GetShortVideoDetailsAsync(
                        targetVid,
                        forceRefresh: false,
                        cancellationToken: cancellationToken
                    );
                    return new PlayableMedia(
                        targetVid,
                        details.Title,
                        UriHelper.TryCreateAbsolute(details.CoverUrl) ?? _metadata.CoverUri,
                        MediaType.ShortVideo,
                        InitialEpisodeId: targetVid,
                        InitialPositionMs: currentPositionMs,
                        ShortVideo: details
                    );
                }

                default:
                    return null;
            }
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"探测在线播放源失败: {_metadata.DramaId}");
            return null;
        }
    }

    /// <summary>
    /// 在不切换清晰度的前提下尝试备用 URL，若当前清晰度候选地址已耗尽则重拉一次媒体接口.
    /// </summary>
    public async Task<bool> TryFallbackCurrentFormatAsync(
        int resumePosition,
        CancellationToken pageToken
    )
    {
        if (Player is null || _metadata.IsLocalMode)
        {
            return false;
        }

        PlaybackMedia? currentMedia = SelectedFormat?.PlaybackMedia
            ?? _currentMediaList?.FirstOrDefault();
        if (currentMedia is not null)
        {
            string formatKey = PlayerFormatItemViewModel.GetFormatKey(currentMedia);
            string? nextUrl = GetCandidateUrlsForFormat(formatKey)
                .FirstOrDefault(url => !_attemptedUrls.Contains(url));

            if (!string.IsNullOrEmpty(nextUrl))
            {
                _attemptedUrls.Add(nextUrl);
                _logger.ZLogWarning(
                    $"当前地址加载超时或失败，切换同清晰度备用 URL (videoId={_metadata.CurrentVideoId}, format={formatKey}, resumePos={Math.Max(0, resumePosition)}s)."
                );

                int targetPos = Math.Max(0, resumePosition);
                InitialProgress = targetPos;
                Player.DecryptionKey = currentMedia.DecryptionKey;
                Player.CustomReferer = !string.IsNullOrEmpty(currentMedia.Referer)
                    ? currentMedia.Referer
                    : "https://novel.snssdk.com";

                await Player.SetPlayDataAsync(
                    nextUrl,
                    null,
                    isAutoPlay: true,
                    targetPos,
                    extraOptions: _playlist.CurrentPart?.VideoId ?? _metadata.CurrentVideoId
                );
                InitialProgress = 0;
                return true;
            }
        }

        if (
            !_hasForceRefreshedForCurrentVideo
            && !string.IsNullOrEmpty(_metadata.CurrentVideoId)
            && (
                _metadata.CurrentMediaType != MediaType.Drama
                || !string.IsNullOrEmpty(_metadata.DramaId)
            )
        )
        {
            _hasForceRefreshedForCurrentVideo = true;
            _attemptedUrls.Clear();
            string? preferredFormatKey = currentMedia is not null
                ? PlayerFormatItemViewModel.GetFormatKey(currentMedia)
                : null;
            int targetPos = Math.Max(0, resumePosition);

            _logger.ZLogWarning(
                $"同清晰度备用 URL 已耗尽，强制重拉接口 (videoId={_metadata.CurrentVideoId}, format={preferredFormatKey ?? "<default>"}, resumePos={targetPos}s)."
            );

            await InitializeMediaByVideoIdAsync(
                _metadata.DramaId,
                _metadata.CurrentVideoId,
                pageToken,
                forceRefresh: true,
                preferredFormatKey: preferredFormatKey,
                initialProgressOverride: targetPos
            );
            return true;
        }

        return false;
    }

    private IEnumerable<string> GetCandidateUrlsForFormat(string formatKey)
    {
        if (_currentMediaList is null)
        {
            yield break;
        }

        HashSet<string> seen = [with(StringComparer.Ordinal)];
        foreach (PlaybackMedia item in _currentMediaList)
        {
            if (PlayerFormatItemViewModel.GetFormatKey(item) != formatKey)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(item.Url) && seen.Add(item.Url))
            {
                yield return item.Url;
            }

            if (!string.IsNullOrWhiteSpace(item.BackupUrl) && seen.Add(item.BackupUrl))
            {
                yield return item.BackupUrl;
            }
        }
    }

    /// <summary>
    /// 播放失败时失效当前媒体缓存.
    /// </summary>
    public Task InvalidateCurrentCacheAsync()
    {
        if (string.IsNullOrEmpty(_metadata.CurrentVideoId))
        {
            return Task.CompletedTask;
        }

        return _metadata.CurrentMediaType == MediaType.Drama
            ? _playbackMediaService.InvalidateDramaCacheAsync(
                _metadata.DramaId,
                _metadata.CurrentVideoId
            )
            : _playbackMediaService.InvalidateShortVideoCacheAsync(_metadata.CurrentVideoId);
    }

    /// <summary>
    /// 取消当前媒体流解析.
    /// </summary>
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

    /// <summary>
    /// 取消下一集预加载.
    /// </summary>
    public void CancelPreload()
    {
        if (_preloadCancellationTokenSource is not null)
        {
            _preloadCancellationTokenSource.Cancel();
            _preloadCancellationTokenSource.Dispose();
            _preloadCancellationTokenSource = null;
        }
    }

    /// <summary>
    /// 重置媒体流与清晰度状态.
    /// </summary>
    public void Reset()
    {
        _currentMediaList = null;
        _preloadedEpisodeVideoId = null;
        _preloadedMediaList = null;
        _attemptedUrls.Clear();
        _recoveryVideoId = null;
        _hasForceRefreshedForCurrentVideo = false;
        InitialProgress = -1;
        IsMediaLoadFailed = false;
        SelectedFormat = null;
        Formats = null;
    }

    private void InitializePlaybackMedias(
        IReadOnlyList<PlaybackMedia> mediaList,
        CancellationToken pageToken,
        CancellationToken loadToken = default,
        string? preferredFormatKey = null
    )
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

        PlayerFormatItemViewModel? selectedFormat = null;
        if (!string.IsNullOrEmpty(preferredFormatKey))
        {
            selectedFormat = Formats.Find(p =>
                p.PlaybackMedia is { } m
                && PlayerFormatItemViewModel.GetFormatKey(m) == preferredFormatKey
            );
        }

        if (selectedFormat is null)
        {
            PlaybackMedia? preferred = MediaQualityHelper.SelectBestMedia(
                distinctMedias,
                _settingsService.Settings.PlaybackPreferQuality
            );
            selectedFormat = (
                preferred is not null
                    ? Formats.Find(p => p.PlaybackMedia?.Url == preferred.Url)
                    : null
            ) ?? Formats.FirstOrDefault();
        }

        if (selectedFormat is not null)
        {
            _ = ChangeFormatAsync(selectedFormat, pageToken, loadToken);
        }
        else if (Player is not null)
        {
            Player.IsPlayerDataLoading = false;
        }
    }
}
