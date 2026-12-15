using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 短剧、视频合集、短视频与图文帖子内容业务服务实现.
/// </summary>
public sealed class ContentService(
    PhoenixReadApiClient apiClient,
    ILikeService likeService,
    ISettingsService settingsService,
    ILogger<ContentService> logger
) : IContentService
{
    private readonly PhoenixReadApiClient _apiClient = apiClient;
    private readonly ILikeService _likeService = likeService;
    private readonly ISettingsService _settingsService = settingsService;
    private readonly ILogger<ContentService> _logger = logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private readonly Dictionary<
        string,
        (DramaDetails Details, DateTime ExpireAt)
    > _dramaDetailsCache = [with(StringComparer.OrdinalIgnoreCase)];

    private readonly Dictionary<
        string,
        (VideoAlbumDetails Details, DateTime ExpireAt)
    > _albumDetailsCache = [with(StringComparer.OrdinalIgnoreCase)];

    private readonly Dictionary<string, (ShortVideo Video, DateTime ExpireAt)> _shortVideoCache =
    [
        with(StringComparer.OrdinalIgnoreCase),
    ];

    private readonly Dictionary<
        string,
        (IReadOnlyList<RelatedWorkItem> Items, DateTime ExpireAt)
    > _relatedWorksCache = [with(StringComparer.OrdinalIgnoreCase)];

    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

    /// <inheritdoc/>
    public async Task<DramaDetails> GetDramaDetailsAsync(
        string dramaId,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dramaId);

        if (
            !forceRefresh
            && await TryGetCacheAsync(_dramaDetailsCache, dramaId, cancellationToken) is { } cached
        )
        {
            return cached;
        }

        try
        {
            DramaDetails details = await _apiClient.GetDramaDetailsAsync(
                dramaId,
                cancellationToken
            );
            await SetCacheAsync(_dramaDetailsCache, dramaId, details, cancellationToken);
            return details;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"获取短剧详情失败: dramaId={dramaId}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<VideoAlbumDetails> GetVideoAlbumDetailsAsync(
        string albumId,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(albumId);

        if (
            !forceRefresh
            && await TryGetCacheAsync(_albumDetailsCache, albumId, cancellationToken) is { } cached
        )
        {
            return cached;
        }

        try
        {
            VideoAlbumDetails details = await _apiClient.GetVideoAlbumDetailsAsync(
                albumId,
                cancellationToken
            );
            await SetCacheAsync(_albumDetailsCache, albumId, details, cancellationToken);
            return details;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"获取视频合集详情失败: albumId={albumId}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<ShortVideo> GetShortVideoDetailsAsync(
        string videoId,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(videoId);

        if (
            !forceRefresh
            && await TryGetCacheAsync(_shortVideoCache, videoId, cancellationToken) is { } cached
        )
        {
            return cached;
        }

        try
        {
            ShortVideo details = await _apiClient.GetShortVideoDetailsAsync(
                videoId,
                cancellationToken
            );
            await SetCacheAsync(_shortVideoCache, videoId, details, cancellationToken);
            return details;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"获取短视频详情失败: videoId={videoId}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<Post> GetPostDetailsAsync(
        string postId,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(postId);

        try
        {
            return await _apiClient.GetPostDetailsAsync(postId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"获取图文帖子详情失败: postId={postId}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RelatedWorkItem>> GetDramaRelatedWorksAsync(
        string dramaId,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dramaId);

        if (await TryGetCacheAsync(_relatedWorksCache, dramaId, cancellationToken) is { } cached)
        {
            return AiContentFilterHelper.FilterList(
                cached,
                AiContentFilterHelper.IsAllowed,
                _settingsService
            );
        }

        try
        {
            IReadOnlyList<RelatedWorkItem> items = await _apiClient.GetDramaRelatedWorksAsync(
                dramaId,
                cancellationToken
            );
            await SetCacheAsync(_relatedWorksCache, dramaId, items, cancellationToken);
            return AiContentFilterHelper.FilterList(
                items,
                AiContentFilterHelper.IsAllowed,
                _settingsService
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"获取短剧关联作品失败: dramaId={dramaId}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<RecommendationFeedPage> GetDramaGuessYouLikeAsync(
        string dramaId,
        int offset = 0,
        string cellId = "",
        string sessionId = "",
        int limit = 10,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dramaId);

        try
        {
            RecommendationFeedPage page = await _apiClient.GetDramaGuessYouLikeAsync(
                dramaId,
                offset,
                cellId,
                sessionId,
                limit,
                cancellationToken
            );
            return AiContentFilterHelper.Filter(page, _settingsService);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"获取短剧猜你喜欢失败: dramaId={dramaId}, offset={offset}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<Drama?> GetPlaybackEndRecommendationAsync(
        string id,
        bool isVideoAlbum = false,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        Drama? drama = null;
        try
        {
            drama = AiContentFilterHelper.Filter(
                await _apiClient.GetPlaybackEndRecommendationAsync(
                    id,
                    isVideoAlbum,
                    cancellationToken
                ),
                _settingsService
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogWarning(
                ex,
                $"获取播完推荐短剧失败，尝试降级推荐: id={id}, isVideoAlbum={isVideoAlbum}"
            );
        }

        if (IsPlayableRecommendedDrama(drama, id))
        {
            return drama;
        }

        return await TryGetFallbackEndRecommendationAsync(id, cancellationToken);
    }

    private async Task<Drama?> TryGetFallbackEndRecommendationAsync(
        string id,
        CancellationToken cancellationToken
    )
    {
        try
        {
            RecommendationFeedPage guessPage = await GetDramaGuessYouLikeAsync(
                id,
                cancellationToken: cancellationToken
            );
            Drama? guessDrama = guessPage
                .Items.Select(static item => item.Value)
                .OfType<Drama>()
                .FirstOrDefault(d => IsPlayableRecommendedDrama(d, id));
            if (guessDrama is not null)
            {
                return guessDrama;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogWarning(ex, $"获取播完推荐兜底（猜你喜欢）失败: id={id}");
        }

        return null;
    }

    private static bool IsPlayableRecommendedDrama(Drama? drama, string currentId) =>
        drama is not null
        && !string.IsNullOrWhiteSpace(drama.Id)
        && drama.Status != ReleaseStatus.Upcoming
        && !string.Equals(drama.Id, currentId, StringComparison.Ordinal);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ShortVideo>> GetDramaTrailersAsync(
        IEnumerable<string> trailerVideoIds,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(trailerVideoIds);

        try
        {
            return await _apiClient.GetDramaTrailersAsync(trailerVideoIds, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"获取短剧预告短视频失败.");
            throw;
        }
    }

    private async Task<T?> TryGetCacheAsync<T>(
        Dictionary<string, (T Value, DateTime ExpireAt)> cache,
        string key,
        CancellationToken cancellationToken
    )
        where T : class
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (
                cache.TryGetValue(key, out (T Value, DateTime ExpireAt) entry)
                && entry.ExpireAt > DateTime.UtcNow
            )
            {
                return entry.Value;
            }
            return null;
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task SetCacheAsync<T>(
        Dictionary<string, (T Value, DateTime ExpireAt)> cache,
        string key,
        T value,
        CancellationToken cancellationToken
    )
        where T : class
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            cache[key] = (value, DateTime.UtcNow.Add(CacheDuration));
        }
        finally
        {
            _lock.Release();
        }
    }
}
