using System.Globalization;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.Storage;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 全局共享媒体元数据缓存服务实现（Cache/Metadata/{SubFolder}/items.json）.
/// </summary>
public sealed class MediaMetadataCacheService : IMediaMetadataCacheService
{
    private const int BatchChunkSize = 40;
    private const int MaxSyncFetchCount = BatchChunkSize * 2;
    private const long UrlExpirationBufferSeconds = 300;

    private readonly PhoenixReadApiClient _apiClient;
    private readonly IPathService _pathService;
    private readonly ILogger<MediaMetadataCacheService> _logger;

    private readonly CacheBucket<Drama, StoredDrama> _dramaBucket;
    private readonly CacheBucket<VideoAlbum, StoredVideoAlbum> _videoAlbumBucket;
    private readonly CacheBucket<ShortVideo, StoredShortVideo> _shortVideoBucket;
    private readonly CacheBucket<Post, StoredPost> _postBucket;
    private readonly CacheBucket<Novel, StoredBook> _novelBucket;
    private readonly CacheBucket<Comic, StoredBook> _comicBucket;
    private readonly CacheBucket<Audiobook, StoredAudiobook> _audiobookBucket;

    private sealed class CacheBucket<TApi, TStored>(
        string filePath,
        Func<TApi, string> apiIdSelector,
        Func<TApi, TStored> toStored,
        Func<TStored, TApi> toApi,
        Func<TApi, long, bool> isExpired
    )
        where TApi : class
        where TStored : class
    {
        public SemaphoreSlim Lock { get; } = new(1, 1);
        public string FilePath { get; } = filePath;
        public Func<TApi, string> ApiIdSelector { get; } = apiIdSelector;
        public Func<TApi, TStored> ToStored { get; } = toStored;
        public Func<TStored, TApi> ToApi { get; } = toApi;
        public Func<TApi, long, bool> IsExpired { get; } = isExpired;
        public Dictionary<string, TApi>? Map { get; set; }
    }

    public MediaMetadataCacheService(
        PhoenixReadApiClient apiClient,
        IPathService pathService,
        ILogger<MediaMetadataCacheService> logger
    )
    {
        _apiClient = apiClient;
        _pathService = pathService;
        _logger = logger;

        string root = Path.Combine(_pathService.CacheFolderPath, "Metadata");
        _dramaBucket = new CacheBucket<Drama, StoredDrama>(
            Path.Combine(root, "Drama", "items.json"),
            d => d.Id,
            d => d.ToStored(),
            s => s.ToApi(),
            (d, now) => IsSignedUrlExpired(d.CoverUrl, now)
        );
        _videoAlbumBucket = new CacheBucket<VideoAlbum, StoredVideoAlbum>(
            Path.Combine(root, "VideoAlbum", "items.json"),
            a => a.Id,
            a => a.ToStored(),
            s => s.ToApi(),
            (a, now) =>
                IsSignedUrlExpired(a.CoverUrl, now) || IsSignedUrlExpired(a.Author.AvatarUrl, now)
        );
        _shortVideoBucket = new CacheBucket<ShortVideo, StoredShortVideo>(
            Path.Combine(root, "ShortVideo", "items.json"),
            s => s.Id,
            s => s.ToStored(),
            s => s.ToApi(),
            (s, now) =>
                IsSignedUrlExpired(s.CoverUrl, now) || IsSignedUrlExpired(s.Author.AvatarUrl, now)
        );
        _postBucket = new CacheBucket<Post, StoredPost>(
            Path.Combine(root, "Post", "items.json"),
            p => p.Id,
            p => p.ToStored(),
            s => s.ToApi(),
            (p, now) =>
                IsSignedUrlExpired(p.Images.FirstOrDefault()?.Url, now)
                || IsSignedUrlExpired(p.Author.AvatarUrl, now)
        );
        _novelBucket = new CacheBucket<Novel, StoredBook>(
            Path.Combine(root, "Novel", "items.json"),
            n => n.Id,
            n => n.ToStored(),
            s => s.ToNovel(),
            (n, now) => IsSignedUrlExpired(n.CoverUrl, now)
        );
        _comicBucket = new CacheBucket<Comic, StoredBook>(
            Path.Combine(root, "Comic", "items.json"),
            c => c.Id,
            c => c.ToStored(),
            s => s.ToComic(),
            (c, now) => IsSignedUrlExpired(c.CoverUrl, now)
        );
        _audiobookBucket = new CacheBucket<Audiobook, StoredAudiobook>(
            Path.Combine(root, "Audiobook", "items.json"),
            a => a.Id,
            a => a.ToStored(),
            s => s.ToApi(),
            (a, now) => IsSignedUrlExpired(a.CoverUrl, now)
        );
    }

    public Task<IReadOnlyDictionary<string, Drama>> ResolveDramasAsync(
        IEnumerable<string> ids,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    ) => ResolveCoreAsync(_dramaBucket, ids, FetchDramasAsync, forceRefresh, cancellationToken);

    public Task<IReadOnlyDictionary<string, VideoAlbum>> ResolveVideoAlbumsAsync(
        IEnumerable<string> ids,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    ) =>
        ResolveCoreAsync(
            _videoAlbumBucket,
            ids,
            FetchVideoAlbumsWithAuthorAsync,
            forceRefresh,
            cancellationToken
        );

    public Task<IReadOnlyDictionary<string, ShortVideo>> ResolveShortVideosAsync(
        IEnumerable<string> ids,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    ) =>
        ResolveCoreAsync(
            _shortVideoBucket,
            ids,
            _apiClient.GetBatchShortVideoDetailsAsync,
            forceRefresh,
            cancellationToken
        );

    public Task<IReadOnlyDictionary<string, Novel>> ResolveNovelsAsync(
        IEnumerable<string> ids,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    ) =>
        ResolveCoreAsync(
            _novelBucket,
            ids,
            _apiClient.GetBatchNovelDetailsAsync,
            forceRefresh,
            cancellationToken
        );

    public Task<IReadOnlyDictionary<string, Comic>> ResolveComicsAsync(
        IEnumerable<string> ids,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    ) =>
        ResolveCoreAsync(
            _comicBucket,
            ids,
            _apiClient.GetBatchComicDetailsAsync,
            forceRefresh,
            cancellationToken
        );

    public Task<IReadOnlyDictionary<string, Audiobook>> ResolveAudiobooksAsync(
        IEnumerable<string> ids,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    ) =>
        ResolveCoreAsync(
            _audiobookBucket,
            ids,
            _apiClient.GetBatchAudiobookDetailsAsync,
            forceRefresh,
            cancellationToken
        );

    public Task<IReadOnlyDictionary<string, Post>> ResolvePostsAsync(
        IEnumerable<string> ids,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    ) =>
        ResolveCoreAsync(
            _postBucket,
            ids,
            _apiClient.GetBatchPostDetailsAsync,
            forceRefresh,
            cancellationToken
        );

    public Task UpsertDramasAsync(
        IEnumerable<Drama> items,
        CancellationToken cancellationToken = default
    ) => UpsertCoreAsync(_dramaBucket, items, cancellationToken);

    public Task UpsertVideoAlbumsAsync(
        IEnumerable<VideoAlbum> items,
        CancellationToken cancellationToken = default
    ) => UpsertCoreAsync(_videoAlbumBucket, items, cancellationToken);

    public Task UpsertShortVideosAsync(
        IEnumerable<ShortVideo> items,
        CancellationToken cancellationToken = default
    ) => UpsertCoreAsync(_shortVideoBucket, items, cancellationToken);

    public Task UpsertPostsAsync(
        IEnumerable<Post> items,
        CancellationToken cancellationToken = default
    ) => UpsertCoreAsync(_postBucket, items, cancellationToken);

    public Task UpsertNovelsAsync(
        IEnumerable<Novel> items,
        CancellationToken cancellationToken = default
    ) => UpsertCoreAsync(_novelBucket, items, cancellationToken);

    public Task UpsertComicsAsync(
        IEnumerable<Comic> items,
        CancellationToken cancellationToken = default
    ) => UpsertCoreAsync(_comicBucket, items, cancellationToken);

    public Task UpsertAudiobooksAsync(
        IEnumerable<Audiobook> items,
        CancellationToken cancellationToken = default
    ) => UpsertCoreAsync(_audiobookBucket, items, cancellationToken);

    private async Task<IReadOnlyList<Drama>> FetchDramasAsync(
        IEnumerable<string> ids,
        CancellationToken cancellationToken
    )
    {
        IReadOnlyList<DramaDetails> details = await _apiClient
            .GetBatchDramaDetailsAsync(ids, cancellationToken)
            .ConfigureAwait(false);
        return [.. details.Select(d => d.Drama)];
    }

    private async Task<IReadOnlyList<VideoAlbum>> FetchVideoAlbumsWithAuthorAsync(
        IEnumerable<string> ids,
        CancellationToken cancellationToken
    )
    {
        using SemaphoreSlim gate = new(3, 3);
        Task<VideoAlbum?>[] tasks =
        [
            .. ids.Select(async id =>
            {
                await gate.WaitAsync(cancellationToken);
                try
                {
                    VideoAlbumDetails details = await _apiClient.GetVideoAlbumDetailsAsync(
                        id,
                        cancellationToken
                    );
                    return details.Album;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.ZLogWarning(ex, $"获取视频合集详情失败: albumId={id}");
                    return null;
                }
                finally
                {
                    gate.Release();
                }
            }),
        ];

        VideoAlbum?[] results = await Task.WhenAll(tasks);
        return [.. results.OfType<VideoAlbum>()];
    }

    private async Task<IReadOnlyDictionary<string, TApi>> ResolveCoreAsync<TApi, TStored>(
        CacheBucket<TApi, TStored> bucket,
        IEnumerable<string> ids,
        Func<IEnumerable<string>, CancellationToken, Task<IReadOnlyList<TApi>>> batchFetcher,
        bool forceRefresh,
        CancellationToken cancellationToken
    )
        where TApi : class
        where TStored : class
    {
        List<string> uniqueIds = NormalizeIds(ids);
        Dictionary<string, TApi> result = [with(StringComparer.OrdinalIgnoreCase)];
        if (uniqueIds.Count == 0)
        {
            return result;
        }

        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        List<string> missingIds = [];

        await bucket.Lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Dictionary<string, TApi> map = await EnsureLoadedLockedAsync(bucket, cancellationToken)
                .ConfigureAwait(false);
            foreach (string id in uniqueIds)
            {
                if (
                    !forceRefresh
                    && map.TryGetValue(id, out TApi? cached)
                    && !bucket.IsExpired(cached, now)
                )
                {
                    result[id] = cached;
                }
                else
                {
                    missingIds.Add(id);
                }
            }

            if (missingIds.Count > MaxSyncFetchCount)
            {
                foreach (string deferredId in missingIds.Skip(MaxSyncFetchCount))
                {
                    if (map.TryGetValue(deferredId, out TApi? stale))
                    {
                        result[deferredId] = stale;
                    }
                }
            }
        }
        finally
        {
            bucket.Lock.Release();
        }

        if (missingIds.Count == 0)
        {
            return result;
        }

        List<string> syncIds =
            missingIds.Count > MaxSyncFetchCount ? missingIds[..MaxSyncFetchCount] : missingIds;
        List<string> backgroundIds =
            missingIds.Count > MaxSyncFetchCount ? missingIds[MaxSyncFetchCount..] : [];

        List<TApi> fetched = await FetchChunksAsync(syncIds, batchFetcher, cancellationToken)
            .ConfigureAwait(false);

        await bucket.Lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Dictionary<string, TApi> map = await EnsureLoadedLockedAsync(bucket, cancellationToken)
                .ConfigureAwait(false);
            bool changed = false;
            foreach (TApi item in fetched)
            {
                string id = bucket.ApiIdSelector(item);
                if (string.IsNullOrWhiteSpace(id))
                {
                    continue;
                }

                map[id] = item;
                result[id] = item;
                changed = true;
            }

            if (changed)
            {
                await SaveLockedAsync(bucket, cancellationToken).ConfigureAwait(false);
            }

            // 未能从网络获取的条目（例如断网或强制刷新失败），回退使用已有本地缓存
            foreach (string id in syncIds)
            {
                if (!result.ContainsKey(id) && map.TryGetValue(id, out TApi? fallback))
                {
                    result[id] = fallback;
                }
            }
        }
        finally
        {
            bucket.Lock.Release();
        }

        if (backgroundIds.Count > 0)
        {
            _ = RefreshInBackgroundAsync(bucket, backgroundIds, batchFetcher);
        }

        return result;
    }

    private async Task<List<TApi>> FetchChunksAsync<TApi>(
        IReadOnlyList<string> ids,
        Func<IEnumerable<string>, CancellationToken, Task<IReadOnlyList<TApi>>> batchFetcher,
        CancellationToken cancellationToken
    )
    {
        List<TApi> fetched = [];
        foreach (string[] chunk in ids.Chunk(BatchChunkSize))
        {
            try
            {
                IReadOnlyList<TApi> batch = await batchFetcher(chunk, cancellationToken)
                    .ConfigureAwait(false);
                if (batch.Count > 0)
                {
                    fetched.AddRange(batch);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"批量拉取 {typeof(TApi).Name} 详情失败，回退本地缓存.");
            }
        }
        return fetched;
    }

    private async Task RefreshInBackgroundAsync<TApi, TStored>(
        CacheBucket<TApi, TStored> bucket,
        IReadOnlyList<string> ids,
        Func<IEnumerable<string>, CancellationToken, Task<IReadOnlyList<TApi>>> batchFetcher
    )
        where TApi : class
        where TStored : class
    {
        try
        {
            List<TApi> fetched = await FetchChunksAsync(ids, batchFetcher, CancellationToken.None)
                .ConfigureAwait(false);
            if (fetched.Count == 0)
            {
                return;
            }

            await bucket.Lock.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                Dictionary<string, TApi> map = await EnsureLoadedLockedAsync(
                        bucket,
                        CancellationToken.None
                    )
                    .ConfigureAwait(false);
                foreach (TApi item in fetched)
                {
                    string id = bucket.ApiIdSelector(item);
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        map[id] = item;
                    }
                }

                await SaveLockedAsync(bucket, CancellationToken.None).ConfigureAwait(false);
            }
            finally
            {
                bucket.Lock.Release();
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"后台静默刷新 {typeof(TApi).Name} 过期缓存失败.");
        }
    }

    private async Task UpsertCoreAsync<TApi, TStored>(
        CacheBucket<TApi, TStored> bucket,
        IEnumerable<TApi> items,
        CancellationToken cancellationToken
    )
        where TApi : class
        where TStored : class
    {
        List<TApi> validItems =
        [
            .. items.Where(x => !string.IsNullOrWhiteSpace(bucket.ApiIdSelector(x))),
        ];
        if (validItems.Count == 0)
        {
            return;
        }

        await bucket.Lock.WaitAsync(cancellationToken);
        try
        {
            Dictionary<string, TApi> map = await EnsureLoadedLockedAsync(bucket, cancellationToken);
            foreach (TApi item in validItems)
            {
                map[bucket.ApiIdSelector(item)] = item;
            }

            await SaveLockedAsync(bucket, cancellationToken);
        }
        finally
        {
            bucket.Lock.Release();
        }
    }

    private async Task<Dictionary<string, TApi>> EnsureLoadedLockedAsync<TApi, TStored>(
        CacheBucket<TApi, TStored> bucket,
        CancellationToken cancellationToken
    )
        where TApi : class
        where TStored : class
    {
        if (bucket.Map is not null)
        {
            return bucket.Map;
        }

        Dictionary<string, TApi> map = [with(StringComparer.OrdinalIgnoreCase)];
        if (File.Exists(bucket.FilePath))
        {
            try
            {
                string json = await File.ReadAllTextAsync(bucket.FilePath, cancellationToken)
                    .ConfigureAwait(false);
                List<TApi> items = StorageModelMapper.DeserializeList(json, bucket.ToApi);
                foreach (TApi item in items)
                {
                    string id = bucket.ApiIdSelector(item);
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        map[id] = item;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"加载共享元数据缓存失败: {bucket.FilePath}");
            }
        }

        bucket.Map = map;
        return map;
    }

    private async Task SaveLockedAsync<TApi, TStored>(
        CacheBucket<TApi, TStored> bucket,
        CancellationToken cancellationToken
    )
        where TApi : class
        where TStored : class
    {
        try
        {
            string? dir = Path.GetDirectoryName(bucket.FilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            List<TApi> items = bucket.Map is null ? [] : [.. bucket.Map.Values];
            string json = StorageModelMapper.SerializeList(items, bucket.ToStored);
            await File.WriteAllTextAsync(bucket.FilePath, json, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"持久化共享元数据缓存失败: {bucket.FilePath}");
        }
    }

    private static bool IsSignedUrlExpired(string? url, long nowUnixSeconds)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        ReadOnlySpan<char> span = url.AsSpan();
        const string key = "x-expires=";
        int searchStart = 0;

        while (true)
        {
            int idx = span[searchStart..].IndexOf(key, StringComparison.Ordinal);
            if (idx < 0)
            {
                return false;
            }

            int absIdx = searchStart + idx;
            if (absIdx > 0 && (span[absIdx - 1] == '?' || span[absIdx - 1] == '&'))
            {
                ReadOnlySpan<char> valuePart = span[(absIdx + key.Length)..];
                int ampIdx = valuePart.IndexOf('&');
                if (ampIdx >= 0)
                {
                    valuePart = valuePart[..ampIdx];
                }

                if (
                    long.TryParse(
                        valuePart,
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out long expires
                    )
                )
                {
                    return nowUnixSeconds + UrlExpirationBufferSeconds >= expires;
                }
            }

            searchStart = absIdx + key.Length;
        }
    }

    private static List<string> NormalizeIds(IEnumerable<string> ids) =>
        [
            .. ids.Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
}
