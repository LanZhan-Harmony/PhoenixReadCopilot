using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.ViewModels.Items;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 播放器分集列表、循环模式与连播推荐视图模型.
/// </summary>
internal sealed partial class VideoPlayerPlaylistViewModel(
    VideoPlayerMetadataViewModel metadata,
    IContentService contentService,
    ISettingsService settingsService,
    DispatcherQueue dispatcherQueue,
    ILogger<VideoPlayerPlaylistViewModel> logger
) : ViewModelBase
{
    private readonly VideoPlayerMetadataViewModel _metadata = metadata;
    private readonly IContentService _contentService = contentService;
    private readonly ISettingsService _settingsService = settingsService;
    private readonly DispatcherQueue _dispatcherQueue = dispatcherQueue;
    private readonly ILogger<VideoPlayerPlaylistViewModel> _logger = logger;

    private Drama? _endRecommendedDrama;
    private Task<Drama?>? _endRecommendTask;

    /// <summary>
    /// 请求播放下一集或推荐短剧的异步委托.
    /// </summary>
    public Func<Task>? PlayNextRequested { get; set; }

    /// <summary>
    /// 请求播放上一集的异步委托.
    /// </summary>
    public Func<Task>? PlayPreviousRequested { get; set; }

    /// <summary>
    /// 分集列表.
    /// </summary>
    public IReadOnlyList<PlayerPartItem>? Parts { get; private set; }

    /// <summary>
    /// 当前分集.
    /// </summary>
    public PlayerPartItem? CurrentPart { get; private set; }

    /// <summary>
    /// 短剧分集原始列表.
    /// </summary>
    public IReadOnlyList<Episode>? Episodes => _metadata.DramaDetails?.Episodes;

    /// <summary>
    /// 当前短剧分集.
    /// </summary>
    public Episode? CurrentEpisode => CurrentPart?.Episode;

    [ObservableProperty]
    public partial bool HasNextVideo { get; set; }

    [ObservableProperty]
    public partial string NextVideoTip { get; set; } = string.Empty;

    [ObservableProperty]
    public partial VideoLoopType CurrentLoop { get; set; } = VideoLoopType.None;

    /// <summary>
    /// 设置分集列表.
    /// </summary>
    public void SetParts(IReadOnlyList<PlayerPartItem>? parts) => Parts = parts;

    /// <summary>
    /// 设置当前分集并同步元数据中的当前视频 ID.
    /// </summary>
    public void SetCurrentPart(PlayerPartItem? part)
    {
        CurrentPart = part;
        if (part is not null)
        {
            _metadata.CurrentVideoId = part.VideoId;
        }
    }

    /// <summary>
    /// 查找初始分集.
    /// </summary>
    public PlayerPartItem? FindInitialPart(string? initialVideoId = null)
    {
        if (Parts?.Count == 1)
        {
            return Parts[0];
        }

        PlayerPartItem? part = null;
        if (!string.IsNullOrEmpty(initialVideoId) && Parts is not null)
        {
            part = Parts.FirstOrDefault(p => p.VideoId == initialVideoId);
        }

        return part ?? Parts?.FirstOrDefault();
    }

    /// <summary>
    /// 查找下一集分集.
    /// </summary>
    public PlayerPartItem? FindNextEpisodePart()
    {
        if (Parts is null || CurrentPart is null)
        {
            return null;
        }

        List<PlayerPartItem> list = [.. Parts];
        int index = list.FindIndex(e => e.VideoId == CurrentPart.VideoId);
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

    /// <summary>
    /// 查找上一集分集.
    /// </summary>
    public PlayerPartItem? FindPreviousVideo()
    {
        if (Parts is null || CurrentPart is null)
        {
            return null;
        }

        bool isListLoop = CurrentLoop == VideoLoopType.List;
        List<PlayerPartItem> list = [.. Parts];
        int index = list.FindIndex(e => e.VideoId == CurrentPart.VideoId);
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

    /// <summary>
    /// 解析下一个播放目标（下一集或完播推荐短剧）.
    /// </summary>
    public async Task<object?> ResolveNextPlayTargetAsync(CancellationToken pageToken)
    {
        PlayerPartItem? nextPart = FindNextEpisodePart();
        if (nextPart is not null)
        {
            return nextPart;
        }

        if (_metadata.CurrentMediaType == MediaType.ShortVideo)
        {
            return null;
        }

        if (_settingsService.Settings.AutoPlayNextRecommend)
        {
            return await GetOrFetchEndRecommendationAsync(pageToken);
        }

        return null;
    }

    /// <summary>
    /// 获取或预取播完推荐短剧.
    /// </summary>
    public Task<Drama?> GetOrFetchEndRecommendationAsync(CancellationToken pageToken)
    {
        if (
            _metadata.CurrentMediaType is not (MediaType.Drama or MediaType.VideoAlbum)
            || string.IsNullOrEmpty(_metadata.DramaId)
        )
        {
            return Task.FromResult<Drama?>(null);
        }

        if (_endRecommendedDrama is not null)
        {
            return Task.FromResult<Drama?>(_endRecommendedDrama);
        }

        return _endRecommendTask ??= FetchEndRecommendationCoreAsync(
            _metadata.DramaId,
            _metadata.CurrentMediaType == MediaType.VideoAlbum,
            pageToken
        );
    }

    /// <summary>
    /// 更新下一集按钮显隐与提示文本.
    /// </summary>
    public void UpdateNextVideoState()
    {
        if (_metadata.IsLocalMode)
        {
            HasNextVideo = FindCachedNextVideo() is not null;
            return;
        }

        object? next = FindCachedNextVideo();
        bool autoRecommend =
            _metadata.CurrentMediaType is MediaType.Drama or MediaType.VideoAlbum
            && _settingsService.Settings.AutoPlayNextRecommend;

        HasNextVideo = next is not null || autoRecommend;
        if (next is PlayerPartItem part)
        {
            NextVideoTip =
                _metadata.CurrentMediaType == MediaType.ShortVideo
                    ? string.Format(Strings.Resources.PlayNextVideoTipFormat, part.Title)
                    : string.Format(
                        Strings.Resources.PlayNextPartTipFormat,
                        string.Format(Strings.Resources.EpisodeNumberFormat, part.Number)
                    );
        }
        else if (next is Drama rec)
        {
            NextVideoTip = string.Format(Strings.Resources.PlayNextVideoTipFormat, rec.Title);
        }
        else if (autoRecommend)
        {
            NextVideoTip = Strings.Resources.GuessYouLike;
        }
        else
        {
            NextVideoTip = string.Empty;
        }
    }

    /// <summary>
    /// 计算当前可用的循环模式列表并校正当前模式.
    /// </summary>
    public List<VideoLoopType> ResolveAvailableLoops()
    {
        List<VideoLoopType> loops = [VideoLoopType.None, VideoLoopType.Single];
        if (Parts?.Count > 1)
        {
            loops.Add(VideoLoopType.List);
        }

        if (!loops.Contains(CurrentLoop))
        {
            CurrentLoop = VideoLoopType.None;
        }

        return loops;
    }

    /// <summary>
    /// 重置播放列表与推荐缓存.
    /// </summary>
    public void Reset()
    {
        Parts = null;
        CurrentPart = null;
        _endRecommendedDrama = null;
        _endRecommendTask = null;
        HasNextVideo = false;
        NextVideoTip = string.Empty;
    }

    [RelayCommand]
    private async Task PlayNextVideoAsync()
    {
        if (PlayNextRequested is not null)
        {
            await PlayNextRequested();
        }
    }

    [RelayCommand]
    private async Task PlayPreviousVideoAsync()
    {
        if (PlayPreviousRequested is not null)
        {
            await PlayPreviousRequested();
        }
    }

    private object? FindCachedNextVideo()
    {
        PlayerPartItem? nextEpisode = FindNextEpisodePart();
        if (nextEpisode is not null)
        {
            return nextEpisode;
        }

        if (_metadata.CurrentMediaType == MediaType.ShortVideo)
        {
            return null;
        }

        return _settingsService.Settings.AutoPlayNextRecommend ? _endRecommendedDrama : null;
    }

    private async Task<Drama?> FetchEndRecommendationCoreAsync(
        string mediaId,
        bool isVideoAlbum,
        CancellationToken cancellationToken
    )
    {
        try
        {
            Drama? drama = await _contentService.GetPlaybackEndRecommendationAsync(
                mediaId,
                isVideoAlbum,
                cancellationToken
            );
            if (
                !cancellationToken.IsCancellationRequested
                && _metadata.DramaId == mediaId
                && drama is not null
            )
            {
                _endRecommendedDrama = drama;
                _dispatcherQueue.TryEnqueue(UpdateNextVideoState);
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
}
