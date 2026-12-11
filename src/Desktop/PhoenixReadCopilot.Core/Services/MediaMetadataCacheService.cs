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
        Func<TStored, TApi> toApi
    )
        where TApi : class
        where TStored : class
    {
        public SemaphoreSlim Lock { get; } = new(1, 1);
        public string FilePath { get; } = filePath;
        public Func<TApi, string> ApiIdSelector { get; } = apiIdSelector;
        public Func<TApi, TStored> ToStored { get; } = toStored;
        public Func<TStored, TApi> ToApi { get; } = toApi;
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
            s => s.ToApi()
        );
        _videoAlbumBucket = new CacheBucket<VideoAlbum, StoredVideoAlbum>(
            Path.Combine(root, "VideoAlbum", "items.json"),
            a => a.Id,
            a => a.ToStored(),
            s => s.ToApi()
        );
        _shortVideoBucket = new CacheBucket<ShortVideo, StoredShortVideo>(
            Path.Combine(root, "ShortVideo", "items.json"),
            s => s.Id,
            s => s.ToStored(),
            s => s.ToApi()
        );
        _postBucket = new CacheBucket<Post, StoredPost>(
            Path.Combine(root, "Post", "items.json"),
            p => p.Id,
            p => p.ToStored(),
            s => s.ToApi()
        );
        _novelBucket = new CacheBucket<Novel, StoredBook>(
            Path.Combine(root, "Novel", "items.json"),
            n => n.Id,
            n => n.ToStored(),
            s => s.ToNovel()
        );
        _comicBucket = new CacheBucket<Comic, StoredBook>(
            Path.Combine(root, "Comic", "items.json"),
            c => c.Id,
            c => c.ToStored(),
            s => s.ToComic()
        );
        _audiobookBucket = new CacheBucket<Audiobook, StoredAudiobook>(
            Path.Combine(root, "Audiobook", "items.json"),
            a => a.Id,
            a => a.ToStored(),
            s => s.ToApi()
        );
    }

    public Task<IReadOnlyDictionary<string, Drama>> ResolveDramasAsync(
        IEnumerable<string> ids,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    ) =>
        ResolveCoreAsync(
            _dramaBucket,
            ids,
            _apiClient.GetBatchDramaDetailsAsync,
            forceRefresh,
            cancellationToken
        );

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

        List<string> missingIds = [];

        await bucket.Lock.WaitAsync(cancellationToken);
        try
        {
            Dictionary<string, TApi> map = await EnsureLoadedLockedAsync(bucket, cancellationToken);
            foreach (string id in uniqueIds)
            {
                if (!forceRefresh && map.TryGetValue(id, out TApi? cached))
                {
                    result[id] = cached;
                }
                else
                {
                    missingIds.Add(id);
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

        List<TApi> fetched = [];
        foreach (string[] chunk in missingIds.Chunk(BatchChunkSize))
        {
            try
            {
                IReadOnlyList<TApi> batch = await batchFetcher(chunk, cancellationToken);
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

        await bucket.Lock.WaitAsync(cancellationToken);
        try
        {
            Dictionary<string, TApi> map = await EnsureLoadedLockedAsync(bucket, cancellationToken);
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
                await SaveLockedAsync(bucket, cancellationToken);
            }
            else if (forceRefresh)
            {
                // 强制刷新失败时回退使用已有本地缓存
                foreach (string id in missingIds)
                {
                    if (map.TryGetValue(id, out TApi? fallback))
                    {
                        result[id] = fallback;
                    }
                }
            }
        }
        finally
        {
            bucket.Lock.Release();
        }

        return result;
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
                string json = await File.ReadAllTextAsync(bucket.FilePath, cancellationToken);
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
            await File.WriteAllTextAsync(bucket.FilePath, json, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"持久化共享元数据缓存失败: {bucket.FilePath}");
        }
    }

    private static List<string> NormalizeIds(IEnumerable<string> ids) =>
        [
            .. ids.Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
}
