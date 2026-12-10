using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Storage;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 收藏服务实现（统一管理 6 种内容类型的在线与本地隔离缓存）.
/// </summary>
public sealed class FavoriteService : IFavoriteService
{
    private readonly PhoenixReadApiClient _apiClient;
    private readonly IAuthenticationService _authService;
    private readonly IPathService _pathService;
    private readonly ILogger<FavoriteService> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private readonly Dictionary<HistoryContentType, object> _buckets = [];
    private readonly FavoriteBucket<Comic> _comicBucket;
    private string? _cachedUserKey;

    private sealed class FavoriteBucket<T>(
        Func<T, string> idSelector,
        string fileName,
        Func<List<T>, string> serializer,
        Func<string, List<T>> deserializer
    )
        where T : class
    {
        public Func<T, string> IdSelector { get; } = idSelector;
        public string FileName { get; } = fileName;
        public Func<List<T>, string> Serializer { get; } = serializer;
        public Func<string, List<T>> Deserializer { get; } = deserializer;
        public List<T>? Items { get; set; }
        public HashSet<string> Ids { get; } = [with(StringComparer.OrdinalIgnoreCase)];
    }

    /// <inheritdoc/>
    public event EventHandler? FavoriteChanged;

    public FavoriteService(
        PhoenixReadApiClient apiClient,
        IAuthenticationService authService,
        IPathService pathService,
        ILogger<FavoriteService> logger
    )
    {
        _apiClient = apiClient;
        _authService = authService;
        _pathService = pathService;
        _logger = logger;

        _buckets[HistoryContentType.Drama] = new FavoriteBucket<Drama>(
            d => d.Id,
            "drama.json",
            items => StorageModelMapper.SerializeList(items, x => x.ToStored()),
            json => StorageModelMapper.DeserializeList<StoredDrama, Drama>(json, x => x.ToApi())
        );
        _buckets[HistoryContentType.VideoAlbum] = new FavoriteBucket<VideoAlbum>(
            a => a.Id,
            "video_album.json",
            items => StorageModelMapper.SerializeList(items, x => x.ToStored()),
            json =>
                StorageModelMapper.DeserializeList<StoredVideoAlbum, VideoAlbum>(json, x =>
                    x.ToApi()
                )
        );
        _buckets[HistoryContentType.ShortVideo] = new FavoriteBucket<ShortVideo>(
            s => !string.IsNullOrWhiteSpace(s.VideoId) ? s.VideoId : s.Id,
            "short_video.json",
            items => StorageModelMapper.SerializeList(items, x => x.ToStored()),
            json =>
                StorageModelMapper.DeserializeList<StoredShortVideo, ShortVideo>(json, x =>
                    x.ToApi()
                )
        );
        _buckets[HistoryContentType.Post] = new FavoriteBucket<Post>(
            p => p.Id,
            "post.json",
            items => StorageModelMapper.SerializeList(items, x => x.ToStored()),
            json => StorageModelMapper.DeserializeList<StoredPost, Post>(json, x => x.ToApi())
        );
        _buckets[HistoryContentType.Novel] = new FavoriteBucket<Novel>(
            n => n.Id,
            "book.json",
            items => StorageModelMapper.SerializeList(items, x => x.ToStored()),
            json => StorageModelMapper.DeserializeList<StoredBook, Novel>(json, x => x.ToNovel())
        );
        _buckets[HistoryContentType.Audiobook] = new FavoriteBucket<Audiobook>(
            a => a.Id,
            "audiobook.json",
            items => StorageModelMapper.SerializeList(items, x => x.ToStored()),
            json =>
                StorageModelMapper.DeserializeList<StoredAudiobook, Audiobook>(json, x => x.ToApi())
        );
        _comicBucket = new FavoriteBucket<Comic>(
            c => c.Id,
            "comic.json",
            items => StorageModelMapper.SerializeList(items, x => x.ToStored()),
            json => StorageModelMapper.DeserializeList<StoredBook, Comic>(json, x => x.ToComic())
        );

        _authService.StateChanged += OnAuthStateChanged;

        _ = Task.Run(async () =>
        {
            await _lock.WaitAsync();
            try
            {
                await EnsureLoadedLockedAsync<Drama>(
                    HistoryContentType.Drama,
                    CancellationToken.None
                );
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"后台预热加载收藏数据失败");
            }
            finally
            {
                _lock.Release();
            }
        });
    }

    private int _authEpoch;

    private void OnAuthStateChanged(object? sender, bool isAuthenticated)
    {
        int epoch = Interlocked.Increment(ref _authEpoch);
        _ = ResetCachesOnAuthChangedAsync(epoch);
    }

    private async Task ResetCachesOnAuthChangedAsync(int epoch)
    {
        await _lock.WaitAsync();
        try
        {
            if (epoch == Volatile.Read(ref _authEpoch))
            {
                ResetCachesLocked();
            }
        }
        finally
        {
            _lock.Release();
        }

        FavoriteChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ResetCachesLocked()
    {
        foreach (object bucketObj in _buckets.Values)
        {
            switch (bucketObj)
            {
                case FavoriteBucket<Drama> b:
                    b.Items = null;
                    b.Ids.Clear();
                    break;
                case FavoriteBucket<VideoAlbum> b:
                    b.Items = null;
                    b.Ids.Clear();
                    break;
                case FavoriteBucket<ShortVideo> b:
                    b.Items = null;
                    b.Ids.Clear();
                    break;
                case FavoriteBucket<Post> b:
                    b.Items = null;
                    b.Ids.Clear();
                    break;
                case FavoriteBucket<Novel> b:
                    b.Items = null;
                    b.Ids.Clear();
                    break;
                case FavoriteBucket<Audiobook> b:
                    b.Items = null;
                    b.Ids.Clear();
                    break;
            }
        }

        _comicBucket.Items = null;
        _comicBucket.Ids.Clear();
        _cachedUserKey = null;
    }

    private string GetCurrentUserKey() =>
        _authService.IsAuthenticated && !string.IsNullOrWhiteSpace(_authService.CurrentUser?.Id)
            ? _authService.CurrentUser.Id
            : "anonymous";

    private string GetStorageFilePath(string fileName)
    {
        string targetDir = _pathService.GetUserFolderPath(GetCurrentUserKey(), "Favorite");
        return Path.Combine(targetDir, fileName);
    }

    private FavoriteBucket<T> GetBucket<T>(HistoryContentType type)
        where T : class => (FavoriteBucket<T>)_buckets[type];

    private async Task<FavoriteBucket<T>> EnsureLoadedLockedAsync<T>(
        HistoryContentType type,
        CancellationToken cancellationToken
    )
        where T : class
    {
        string userKey = GetCurrentUserKey();
        if (_cachedUserKey != userKey)
        {
            ResetCachesLocked();
            _cachedUserKey = userKey;
        }

        FavoriteBucket<T> bucket = GetBucket<T>(type);
        if (bucket.Items is not null)
        {
            return bucket;
        }

        bucket.Ids.Clear();
        string filePath = GetStorageFilePath(bucket.FileName);
        if (File.Exists(filePath))
        {
            try
            {
                string json = await File.ReadAllTextAsync(filePath, cancellationToken);
                bucket.Items = bucket.Deserializer(json);
                foreach (T item in bucket.Items)
                {
                    string id = bucket.IdSelector(item);
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        bucket.Ids.Add(id);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"加载本地收藏文件失败: {filePath}");
                bucket.Items = [];
            }
        }
        else
        {
            bucket.Items = [];
        }

        return bucket;
    }

    private async Task SaveBucketLockedAsync<T>(
        FavoriteBucket<T> bucket,
        CancellationToken cancellationToken
    )
        where T : class
    {
        try
        {
            string filePath = GetStorageFilePath(bucket.FileName);
            string json = bucket.Serializer(bucket.Items ?? []);
            await File.WriteAllTextAsync(filePath, json, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"持久化收藏数据失败: {bucket.FileName}");
        }
    }

    /// <inheritdoc/>
    public bool IsFavorited(string id, HistoryContentType type = HistoryContentType.Drama)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        return type switch
        {
            HistoryContentType.Drama => IsFavoritedSync<Drama>(type, id),
            HistoryContentType.VideoAlbum => IsFavoritedSync<VideoAlbum>(type, id),
            HistoryContentType.ShortVideo => IsFavoritedSync<ShortVideo>(type, id),
            HistoryContentType.Post => IsFavoritedSync<Post>(type, id),
            HistoryContentType.Novel => IsFavoritedSync<Novel>(type, id),
            HistoryContentType.Audiobook => IsFavoritedSync<Audiobook>(type, id),
            _ => false,
        };
    }

    private bool IsFavoritedSync<T>(HistoryContentType type, string id)
        where T : class
    {
        FavoriteBucket<T> bucket = GetBucket<T>(type);
        if (bucket.Items is not null && _cachedUserKey == GetCurrentUserKey())
        {
            return bucket.Ids.Contains(id);
        }

        string filePath = GetStorageFilePath(bucket.FileName);
        if (!File.Exists(filePath))
        {
            return false;
        }

        try
        {
            string json = File.ReadAllText(filePath);
            List<T>? items = JsonAotSerializer.Deserialize<List<T>>(json);
            bucket.Items = items ?? [];
            bucket.Ids.Clear();
            foreach (T item in bucket.Items)
            {
                string itemId = bucket.IdSelector(item);
                if (!string.IsNullOrWhiteSpace(itemId))
                {
                    bucket.Ids.Add(itemId);
                }
            }

            _cachedUserKey = GetCurrentUserKey();
            return bucket.Ids.Contains(id);
        }
        catch
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public async Task<bool> IsFavoritedAsync(
        string id,
        HistoryContentType type = HistoryContentType.Drama,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            return type switch
            {
                HistoryContentType.Drama => (
                    await EnsureLoadedLockedAsync<Drama>(type, cancellationToken)
                ).Ids.Contains(id),
                HistoryContentType.VideoAlbum => (
                    await EnsureLoadedLockedAsync<VideoAlbum>(type, cancellationToken)
                ).Ids.Contains(id),
                HistoryContentType.ShortVideo => (
                    await EnsureLoadedLockedAsync<ShortVideo>(type, cancellationToken)
                ).Ids.Contains(id),
                HistoryContentType.Post => (
                    await EnsureLoadedLockedAsync<Post>(type, cancellationToken)
                ).Ids.Contains(id),
                HistoryContentType.Novel => (
                    await EnsureLoadedLockedAsync<Novel>(type, cancellationToken)
                ).Ids.Contains(id),
                HistoryContentType.Audiobook => (
                    await EnsureLoadedLockedAsync<Audiobook>(type, cancellationToken)
                ).Ids.Contains(id),
                _ => false,
            };
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc/>
    public void SyncFavoritedState(
        string id,
        HistoryContentType type,
        bool isFavorited,
        object? metadata = null
    )
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        _ = SyncFavoritedStateAsync(id, type, isFavorited, metadata);
    }

    private async Task SyncFavoritedStateAsync(
        string id,
        HistoryContentType type,
        bool isFavorited,
        object? metadata
    )
    {
        await _lock.WaitAsync();
        try
        {
            await UpdateLocalBucketLockedAsync(
                type,
                id,
                isFavorited,
                metadata,
                CancellationToken.None
            );
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"同步本地收藏状态失败: type={type}, id={id}");
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<Drama>> GetDramaFavoritesAsync(
        CancellationToken cancellationToken = default
    ) =>
        GetFullListFavoritesAsync(
            HistoryContentType.Drama,
            FetchHydratedDramaFavoritesAsync,
            MergeDrama,
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<IReadOnlyList<VideoAlbum>> GetVideoAlbumFavoritesAsync(
        CancellationToken cancellationToken = default
    ) =>
        GetFullListFavoritesAsync(
            HistoryContentType.VideoAlbum,
            FetchHydratedVideoAlbumFavoritesAsync,
            MergeVideoAlbum,
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<IReadOnlyList<ShortVideo>> GetShortVideoFavoritesAsync(
        CancellationToken cancellationToken = default
    ) =>
        GetFullListFavoritesAsync(
            HistoryContentType.ShortVideo,
            FetchHydratedShortVideoFavoritesAsync,
            MergeShortVideo,
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<IReadOnlyList<Novel>> GetNovelFavoritesAsync(
        CancellationToken cancellationToken = default
    ) =>
        GetFullListFavoritesAsync(
            HistoryContentType.Novel,
            ct =>
                FetchHydratedBatchAsync(
                    _apiClient.GetNovelFavoritesAsync,
                    _apiClient.GetBatchNovelDetailsAsync,
                    n => n.Id,
                    MergeNovel,
                    ct
                ),
            MergeNovel,
            cancellationToken
        );

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Comic>> GetComicFavoritesAsync(
        CancellationToken cancellationToken = default
    )
    {
        if (_authService.IsAuthenticated)
        {
            try
            {
                IReadOnlyList<Comic> onlineItems = await FetchHydratedBatchAsync(
                    _apiClient.GetComicFavoritesAsync,
                    _apiClient.GetBatchComicDetailsAsync,
                    c => c.Id,
                    MergeComic,
                    cancellationToken
                );

                await _lock.WaitAsync(cancellationToken);
                try
                {
                    await EnsureBucketLoadedLockedAsync(_comicBucket, cancellationToken);

                    Dictionary<string, Comic> existingMap =
                    [
                        with(StringComparer.OrdinalIgnoreCase),
                    ];
                    foreach (Comic local in _comicBucket.Items!)
                    {
                        if (!string.IsNullOrWhiteSpace(local.Id))
                        {
                            existingMap[local.Id] = local;
                        }
                    }

                    List<Comic> merged = [];
                    _comicBucket.Ids.Clear();
                    foreach (Comic onlineItem in onlineItems)
                    {
                        if (string.IsNullOrWhiteSpace(onlineItem.Id))
                        {
                            continue;
                        }

                        _comicBucket.Ids.Add(onlineItem.Id);
                        merged.Add(
                            existingMap.TryGetValue(onlineItem.Id, out Comic? local)
                                ? MergeComic(onlineItem, local)
                                : onlineItem
                        );
                    }

                    _comicBucket.Items = merged;
                    await SaveBucketLockedAsync(_comicBucket, cancellationToken);
                    return merged;
                }
                finally
                {
                    _lock.Release();
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.ZLogWarning(ex, $"在线获取漫画收藏列表失败，降级使用本地存储.");
            }
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            await EnsureBucketLoadedLockedAsync(_comicBucket, cancellationToken);
            return [.. _comicBucket.Items!];
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<Audiobook>> GetAudiobookFavoritesAsync(
        CancellationToken cancellationToken = default
    ) =>
        GetFullListFavoritesAsync(
            HistoryContentType.Audiobook,
            ct =>
                FetchHydratedBatchAsync(
                    _apiClient.GetAudiobookFavoritesAsync,
                    _apiClient.GetBatchAudiobookDetailsAsync,
                    a => a.Id,
                    MergeAudiobook,
                    ct
                ),
            MergeAudiobook,
            cancellationToken
        );

    private Task<IReadOnlyList<Drama>> FetchHydratedDramaFavoritesAsync(
        CancellationToken cancellationToken
    ) =>
        FetchHydratedBatchAsync(
            _apiClient.GetDramaFavoritesAsync,
            _apiClient.GetBatchDramaDetailsAsync,
            d => d.Id,
            MergeDrama,
            cancellationToken
        );

    private async Task<IReadOnlyList<T>> FetchHydratedBatchAsync<T>(
        Func<CancellationToken, Task<IReadOnlyList<T>>> listFetcher,
        Func<IEnumerable<string>, CancellationToken, Task<IReadOnlyList<T>>> batchFetcher,
        Func<T, string> idSelector,
        Func<T, T, T> merger,
        CancellationToken cancellationToken
    )
        where T : class
    {
        IReadOnlyList<T> basicList = await listFetcher(cancellationToken);
        if (basicList.Count == 0)
        {
            return basicList;
        }

        List<string> ids =
        [
            .. basicList
                .Select(idSelector)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.Ordinal),
        ];
        if (ids.Count == 0)
        {
            return basicList;
        }

        try
        {
            IReadOnlyList<T> details = await batchFetcher(ids, cancellationToken);
            Dictionary<string, T> detailMap = [with(StringComparer.OrdinalIgnoreCase)];
            foreach (T detail in details)
            {
                string id = idSelector(detail);
                if (!string.IsNullOrWhiteSpace(id))
                {
                    detailMap[id] = detail;
                }
            }

            return
            [
                .. basicList.Select(item =>
                {
                    string id = idSelector(item);
                    return !string.IsNullOrWhiteSpace(id) && detailMap.TryGetValue(id, out T? full)
                        ? merger(full, item)
                        : item;
                }),
            ];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogWarning(ex, $"批量补全收藏 {typeof(T).Name} 详情失败，回退基础列表.");
            return basicList;
        }
    }

    private async Task<IReadOnlyList<VideoAlbum>> FetchHydratedVideoAlbumFavoritesAsync(
        CancellationToken cancellationToken
    )
    {
        IReadOnlyList<VideoAlbum> basicList = await _apiClient.GetVideoAlbumFavoritesAsync(
            cancellationToken
        );
        if (basicList.Count == 0)
        {
            return basicList;
        }

        using SemaphoreSlim throttle = new(4, 4);
        Task<VideoAlbum>[] tasks =
        [
            .. basicList.Select(async album =>
            {
                if (string.IsNullOrWhiteSpace(album.Id))
                {
                    return album;
                }

                await throttle.WaitAsync(cancellationToken);
                try
                {
                    VideoAlbumDetails details = await _apiClient.GetVideoAlbumDetailsAsync(
                        album.Id,
                        cancellationToken
                    );
                    return MergeVideoAlbum(details.Album, album);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.ZLogWarning(ex, $"补全收藏合集详情失败: {album.Id}");
                    return album;
                }
                finally
                {
                    throttle.Release();
                }
            }),
        ];

        return await Task.WhenAll(tasks);
    }

    private async Task<IReadOnlyList<ShortVideo>> FetchHydratedShortVideoFavoritesAsync(
        CancellationToken cancellationToken
    )
    {
        IReadOnlyList<ShortVideo> basicList = await _apiClient.GetShortVideoFavoritesAsync(
            cancellationToken
        );
        if (basicList.Count == 0)
        {
            return basicList;
        }

        using SemaphoreSlim throttle = new(4, 4);
        Task<ShortVideo>[] tasks =
        [
            .. basicList.Select(async sv =>
            {
                string vid = !string.IsNullOrWhiteSpace(sv.VideoId) ? sv.VideoId : sv.Id;
                if (string.IsNullOrWhiteSpace(vid))
                {
                    return sv;
                }

                await throttle.WaitAsync(cancellationToken);
                try
                {
                    ShortVideo full = await _apiClient.GetShortVideoDetailsAsync(
                        vid,
                        cancellationToken
                    );
                    return MergeShortVideo(full, sv);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.ZLogWarning(ex, $"补全收藏短视频详情失败: {vid}");
                    return sv;
                }
                finally
                {
                    throttle.Release();
                }
            }),
        ];

        return await Task.WhenAll(tasks);
    }

    private async Task EnsureBucketLoadedLockedAsync(
        FavoriteBucket<Comic> bucket,
        CancellationToken cancellationToken
    )
    {
        string userKey = GetCurrentUserKey();
        if (!string.Equals(_cachedUserKey, userKey, StringComparison.Ordinal))
        {
            ResetCachesLocked();
            _cachedUserKey = userKey;
        }

        if (bucket.Items is not null)
        {
            return;
        }

        string filePath = GetStorageFilePath(bucket.FileName);
        if (File.Exists(filePath))
        {
            try
            {
                string json = await File.ReadAllTextAsync(filePath, cancellationToken);
                bucket.Items = !string.IsNullOrWhiteSpace(json) ? bucket.Deserializer(json) : [];
                bucket.Ids.Clear();
                foreach (Comic item in bucket.Items)
                {
                    string id = bucket.IdSelector(item);
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        bucket.Ids.Add(id);
                    }
                }
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.ZLogWarning(ex, $"加载本地漫画收藏文件失败: {bucket.FileName}");
            }
        }

        bucket.Items = [];
        bucket.Ids.Clear();
    }

    /// <inheritdoc/>
    public async Task<PostFavoritePage> GetPostFavoritesAsync(
        int offset = 0,
        int count = 20,
        CancellationToken cancellationToken = default
    )
    {
        if (_authService.IsAuthenticated)
        {
            try
            {
                PostFavoritePage page = await _apiClient.GetPostFavoritesAsync(
                    offset,
                    count,
                    cancellationToken
                );

                await _lock.WaitAsync(cancellationToken);
                try
                {
                    FavoriteBucket<Post> bucket = await EnsureLoadedLockedAsync<Post>(
                        HistoryContentType.Post,
                        cancellationToken
                    );
                    if (offset == 0)
                    {
                        bucket.Ids.Clear();
                        bucket.Items!.Clear();
                    }

                    foreach (Post item in page.Items)
                    {
                        if (string.IsNullOrWhiteSpace(item.Id))
                        {
                            continue;
                        }

                        bucket.Ids.Add(item.Id);
                        int idx = bucket.Items!.FindIndex(p =>
                            string.Equals(p.Id, item.Id, StringComparison.OrdinalIgnoreCase)
                        );
                        if (idx >= 0)
                        {
                            bucket.Items[idx] = item;
                        }
                        else
                        {
                            bucket.Items.Add(item);
                        }
                    }

                    await SaveBucketLockedAsync(bucket, cancellationToken);
                }
                finally
                {
                    _lock.Release();
                }

                return page;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.ZLogWarning(ex, $"在线获取图文收藏列表失败，降级使用本地缓存.");
            }
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            FavoriteBucket<Post> bucket = await EnsureLoadedLockedAsync<Post>(
                HistoryContentType.Post,
                cancellationToken
            );
            int safeCount = Math.Max(1, count);
            int safeOffset = Math.Max(0, offset);
            List<Post> cache = bucket.Items!;
            List<Post> slice = [.. cache.Skip(safeOffset).Take(safeCount)];
            return new PostFavoritePage
            {
                Items = slice,
                NextOffset = safeOffset + slice.Count,
                HasMore = safeOffset + slice.Count < cache.Count,
            };
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<IReadOnlyList<T>> GetFullListFavoritesAsync<T>(
        HistoryContentType type,
        Func<CancellationToken, Task<IReadOnlyList<T>>> onlineFetcher,
        Func<T, T, T> merger,
        CancellationToken cancellationToken
    )
        where T : class
    {
        if (_authService.IsAuthenticated)
        {
            try
            {
                IReadOnlyList<T> onlineItems = await onlineFetcher(cancellationToken);

                await _lock.WaitAsync(cancellationToken);
                try
                {
                    FavoriteBucket<T> bucket = await EnsureLoadedLockedAsync<T>(
                        type,
                        cancellationToken
                    );

                    Dictionary<string, T> existingMap = [with(StringComparer.OrdinalIgnoreCase)];
                    foreach (T local in bucket.Items!)
                    {
                        string localId = bucket.IdSelector(local);
                        if (!string.IsNullOrWhiteSpace(localId))
                        {
                            existingMap[localId] = local;
                        }
                    }

                    List<T> merged = [];
                    bucket.Ids.Clear();
                    foreach (T onlineItem in onlineItems)
                    {
                        string id = bucket.IdSelector(onlineItem);
                        if (string.IsNullOrWhiteSpace(id))
                        {
                            continue;
                        }

                        bucket.Ids.Add(id);
                        merged.Add(
                            existingMap.TryGetValue(id, out T? local)
                                ? merger(onlineItem, local)
                                : onlineItem
                        );
                    }

                    bucket.Items = merged;
                    await SaveBucketLockedAsync(bucket, cancellationToken);
                    return merged;
                }
                finally
                {
                    _lock.Release();
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.ZLogWarning(ex, $"在线获取收藏列表失败，降级使用本地存储: type={type}");
            }
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            FavoriteBucket<T> bucket = await EnsureLoadedLockedAsync<T>(type, cancellationToken);
            return [.. bucket.Items!];
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc/>
    public async Task<bool> SetFavoriteAsync(
        FavoriteTarget target,
        bool isFavorite,
        object? metadata = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(target);
        if (string.IsNullOrWhiteSpace(target.TargetId))
        {
            return false;
        }

        try
        {
            PhoenixOperationResult result = await _apiClient.SetFavoriteAsync(
                target,
                isFavorite,
                cancellationToken
            );

            if (!result.Succeeded && _authService.IsAuthenticated)
            {
                _logger.ZLogWarning($"调用在线设置收藏接口失败: {result.Message}");
                return false;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(
                ex,
                $"调用在线收藏接口异常，同步更新本地缓存: type={target.ContentType}, id={target.TargetId}"
            );
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            await UpdateLocalBucketLockedAsync(
                target.ContentType,
                target.TargetId,
                isFavorite,
                metadata,
                cancellationToken
            );
        }
        finally
        {
            _lock.Release();
        }

        FavoriteChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private Task UpdateLocalBucketLockedAsync(
        HistoryContentType type,
        string id,
        bool isFavorite,
        object? metadata,
        CancellationToken ct
    ) =>
        type switch
        {
            HistoryContentType.Drama => UpdateBucketLockedAsync(
                type,
                id,
                isFavorite,
                metadata as Drama ?? new Drama { Id = id },
                ct
            ),
            HistoryContentType.VideoAlbum => UpdateBucketLockedAsync(
                type,
                id,
                isFavorite,
                metadata as VideoAlbum ?? new VideoAlbum { Id = id },
                ct
            ),
            HistoryContentType.ShortVideo => UpdateBucketLockedAsync(
                type,
                id,
                isFavorite,
                metadata as ShortVideo ?? new ShortVideo { Id = id, VideoId = id },
                ct
            ),
            HistoryContentType.Post => UpdateBucketLockedAsync(
                type,
                id,
                isFavorite,
                metadata as Post ?? new Post { Id = id },
                ct
            ),
            HistoryContentType.Novel => UpdateBucketLockedAsync(
                type,
                id,
                isFavorite,
                metadata as Novel ?? new Novel { Id = id },
                ct
            ),
            HistoryContentType.Audiobook => UpdateBucketLockedAsync(
                type,
                id,
                isFavorite,
                metadata as Audiobook ?? new Audiobook { Id = id },
                ct
            ),
            _ => Task.CompletedTask,
        };

    private async Task UpdateBucketLockedAsync<T>(
        HistoryContentType type,
        string id,
        bool isFavorite,
        T? itemToSave,
        CancellationToken ct
    )
        where T : class
    {
        FavoriteBucket<T> bucket = await EnsureLoadedLockedAsync<T>(type, ct);
        List<T> items = bucket.Items!;
        bool changed = false;

        if (isFavorite)
        {
            if (bucket.Ids.Add(id))
            {
                changed = true;
            }

            int idx = items.FindIndex(x =>
                string.Equals(bucket.IdSelector(x), id, StringComparison.OrdinalIgnoreCase)
            );
            if (idx >= 0)
            {
                if (itemToSave is not null)
                {
                    items[idx] = itemToSave;
                    changed = true;
                }
            }
            else if (itemToSave is not null)
            {
                items.Insert(0, itemToSave);
                changed = true;
            }
        }
        else
        {
            if (bucket.Ids.Remove(id))
            {
                changed = true;
            }

            int removed = items.RemoveAll(x =>
                string.Equals(bucket.IdSelector(x), id, StringComparison.OrdinalIgnoreCase)
            );
            if (removed > 0)
            {
                changed = true;
            }
        }

        if (changed)
        {
            await SaveBucketLockedAsync(bucket, ct);
        }
    }

    /// <inheritdoc/>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (_authService.IsAuthenticated)
        {
            try
            {
                await GetDramaFavoritesAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.ZLogWarning(ex, $"刷新在线追剧数据失败.");
            }
        }
        else
        {
            await _lock.WaitAsync(cancellationToken);
            try
            {
                ResetCachesLocked();
                await EnsureLoadedLockedAsync<Drama>(HistoryContentType.Drama, cancellationToken);
            }
            finally
            {
                _lock.Release();
            }
        }

        FavoriteChanged?.Invoke(this, EventArgs.Empty);
    }

    private static Drama MergeDrama(Drama online, Drama local) =>
        new()
        {
            Id = online.Id,
            Title = !string.IsNullOrEmpty(online.Title) ? online.Title : local.Title,
            CoverUrl = !string.IsNullOrEmpty(online.CoverUrl) ? online.CoverUrl : local.CoverUrl,
            Description = !string.IsNullOrEmpty(online.Description)
                ? online.Description
                : local.Description,
            EpisodeCount = online.EpisodeCount > 0 ? online.EpisodeCount : local.EpisodeCount,
            Score = online.Score > 0 ? online.Score : local.Score,
            Category = !string.IsNullOrEmpty(online.Category) ? online.Category : local.Category,
            Tags = online.Tags is { Count: > 0 } ? online.Tags : local.Tags,
        };

    private static VideoAlbum MergeVideoAlbum(VideoAlbum online, VideoAlbum local) =>
        new()
        {
            Id = online.Id,
            Title = !string.IsNullOrEmpty(online.Title) ? online.Title : local.Title,
            Description = !string.IsNullOrEmpty(online.Description)
                ? online.Description
                : local.Description,
            CoverUrl = !string.IsNullOrEmpty(online.CoverUrl) ? online.CoverUrl : local.CoverUrl,
            Author = !string.IsNullOrEmpty(online.Author.Name) ? online.Author : local.Author,
            Remark = !string.IsNullOrEmpty(online.Remark) ? online.Remark : local.Remark,
            Status = online.Status != ReleaseStatus.Unknown ? online.Status : local.Status,
            VideoCount = online.VideoCount > 0 ? online.VideoCount : local.VideoCount,
            CreatedAtUnixSeconds =
                online.CreatedAtUnixSeconds > 0
                    ? online.CreatedAtUnixSeconds
                    : local.CreatedAtUnixSeconds,
            Heat = online.Heat > 0 ? online.Heat : local.Heat,
            PlayCount = online.PlayCount > 0 ? online.PlayCount : local.PlayCount,
            LikeCount = online.LikeCount > 0 ? online.LikeCount : local.LikeCount,
            FavoriteCount = online.FavoriteCount > 0 ? online.FavoriteCount : local.FavoriteCount,
            IsAiGenerated = online.IsAiGenerated || local.IsAiGenerated,
        };

    private static ShortVideo MergeShortVideo(ShortVideo online, ShortVideo local) =>
        new()
        {
            Id = !string.IsNullOrEmpty(online.Id) ? online.Id : local.Id,
            VideoId = !string.IsNullOrEmpty(online.VideoId) ? online.VideoId : local.VideoId,
            Title = !string.IsNullOrEmpty(online.Title) ? online.Title : local.Title,
            Description = !string.IsNullOrEmpty(online.Description)
                ? online.Description
                : local.Description,
            CoverUrl = !string.IsNullOrEmpty(online.CoverUrl) ? online.CoverUrl : local.CoverUrl,
            Duration = online.Duration > TimeSpan.Zero ? online.Duration : local.Duration,
            Author = !string.IsNullOrEmpty(online.Author.Id) ? online.Author : local.Author,
            LikeCount = online.LikeCount > 0 ? online.LikeCount : local.LikeCount,
            CommentCount = online.CommentCount > 0 ? online.CommentCount : local.CommentCount,
            FavoriteCount = online.FavoriteCount > 0 ? online.FavoriteCount : local.FavoriteCount,
            PlayCount = online.PlayCount > 0 ? online.PlayCount : local.PlayCount,
        };

    private static Novel MergeNovel(Novel online, Novel local) =>
        new()
        {
            Id = online.Id,
            Title = !string.IsNullOrEmpty(online.Title) ? online.Title : local.Title,
            ShortTitle = !string.IsNullOrEmpty(online.ShortTitle)
                ? online.ShortTitle
                : local.ShortTitle,
            Author = !string.IsNullOrEmpty(online.Author.Name) ? online.Author : local.Author,
            Description = !string.IsNullOrEmpty(online.Description)
                ? online.Description
                : local.Description,
            Status = online.Status != ReleaseStatus.Unknown ? online.Status : local.Status,
            StatusText = !string.IsNullOrEmpty(online.StatusText)
                ? online.StatusText
                : local.StatusText,
            CoverUrl = !string.IsNullOrEmpty(online.CoverUrl) ? online.CoverUrl : local.CoverUrl,
            ReadCount = online.ReadCount > 0 ? online.ReadCount : local.ReadCount,
            SerialCount = online.SerialCount > 0 ? online.SerialCount : local.SerialCount,
            Tags = online.Tags is { Count: > 0 } ? online.Tags : local.Tags,
        };

    private static Comic MergeComic(Comic online, Comic local) =>
        new()
        {
            Id = online.Id,
            Title = !string.IsNullOrEmpty(online.Title) ? online.Title : local.Title,
            ShortTitle = !string.IsNullOrEmpty(online.ShortTitle)
                ? online.ShortTitle
                : local.ShortTitle,
            Author = !string.IsNullOrEmpty(online.Author.Name) ? online.Author : local.Author,
            Description = !string.IsNullOrEmpty(online.Description)
                ? online.Description
                : local.Description,
            Status = online.Status != ReleaseStatus.Unknown ? online.Status : local.Status,
            StatusText = !string.IsNullOrEmpty(online.StatusText)
                ? online.StatusText
                : local.StatusText,
            CoverUrl = !string.IsNullOrEmpty(online.CoverUrl) ? online.CoverUrl : local.CoverUrl,
            ReadCount = online.ReadCount > 0 ? online.ReadCount : local.ReadCount,
            SerialCount = online.SerialCount > 0 ? online.SerialCount : local.SerialCount,
            Tags = online.Tags is { Count: > 0 } ? online.Tags : local.Tags,
        };

    private static Audiobook MergeAudiobook(Audiobook online, Audiobook local) =>
        new()
        {
            Id = online.Id,
            ListenBookId = !string.IsNullOrEmpty(online.ListenBookId)
                ? online.ListenBookId
                : local.ListenBookId,
            Title = !string.IsNullOrEmpty(online.Title) ? online.Title : local.Title,
            Author = !string.IsNullOrEmpty(online.Author.Name) ? online.Author : local.Author,
            Description = !string.IsNullOrEmpty(online.Description)
                ? online.Description
                : local.Description,
            Category = !string.IsNullOrEmpty(online.Category) ? online.Category : local.Category,
            Status = online.Status != ReleaseStatus.Unknown ? online.Status : local.Status,
            StatusText = !string.IsNullOrEmpty(online.StatusText)
                ? online.StatusText
                : local.StatusText,
            CoverUrl = !string.IsNullOrEmpty(online.CoverUrl) ? online.CoverUrl : local.CoverUrl,
            ListenCount = online.ListenCount > 0 ? online.ListenCount : local.ListenCount,
            Score = online.Score > 0 ? online.Score : local.Score,
            SerialCount = online.SerialCount > 0 ? online.SerialCount : local.SerialCount,
            Tags = online.Tags is { Count: > 0 } ? online.Tags : local.Tags,
        };
}
