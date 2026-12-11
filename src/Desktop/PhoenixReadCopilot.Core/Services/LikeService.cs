using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Like;
using PhoenixReadCopilot.Core.Models.Storage;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 点赞服务实现（支持短剧分集、视频合集、独立短视频与图文帖子）.
/// </summary>
public sealed class LikeService : ILikeService
{
    private static readonly IReadOnlySet<string> EmptyVideoIdSet = new HashSet<string>();

    private readonly PhoenixReadApiClient _apiClient;
    private readonly IAuthenticationService _authService;
    private readonly IPathService _pathService;
    private readonly ILogger<LikeService> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private List<DramaLikeItem>? _dramaCache;
    private readonly Dictionary<string, HashSet<string>> _likedVideoIdsByDrama =
    [
        with(StringComparer.OrdinalIgnoreCase),
    ];

    private readonly Dictionary<LikeType, object> _buckets = [];
    private string? _cachedUserKey;

    private sealed class LikeBucket<T>(
        Func<T, string> idSelector,
        Func<string, T> stubFactory,
        string fileName,
        Func<List<T>, string> serializer,
        Func<string, List<T>> deserializer
    )
        where T : class
    {
        public Func<T, string> IdSelector { get; } = idSelector;
        public Func<string, T> StubFactory { get; } = stubFactory;
        public string FileName { get; } = fileName;
        public Func<List<T>, string> Serializer { get; } = serializer;
        public Func<string, List<T>> Deserializer { get; } = deserializer;
        public List<T>? Items { get; set; }
        public HashSet<string> Ids { get; } = [with(StringComparer.OrdinalIgnoreCase)];
    }

    /// <inheritdoc/>
    public event EventHandler? LikeChanged;

    public LikeService(
        PhoenixReadApiClient apiClient,
        IAuthenticationService authService,
        IPathService pathService,
        ILogger<LikeService> logger
    )
    {
        _apiClient = apiClient;
        _authService = authService;
        _pathService = pathService;
        _logger = logger;

        _buckets[LikeType.VideoAlbum] = new LikeBucket<VideoAlbum>(
            a => a.Id,
            id => new VideoAlbum { Id = id },
            "video_album.json",
            items => StorageModelMapper.SerializeList(items, x => x.ToStored()),
            json =>
                StorageModelMapper.DeserializeList<StoredVideoAlbum, VideoAlbum>(json, x =>
                    x.ToApi()
                )
        );
        _buckets[LikeType.ShortVideo] = new LikeBucket<ShortVideo>(
            s => !string.IsNullOrWhiteSpace(s.VideoId) ? s.VideoId : s.Id,
            id => new ShortVideo { Id = id, VideoId = id },
            "short_video.json",
            items => StorageModelMapper.SerializeList(items, x => x.ToStored()),
            json =>
                StorageModelMapper.DeserializeList<StoredShortVideo, ShortVideo>(json, x =>
                    x.ToApi()
                )
        );
        _buckets[LikeType.Post] = new LikeBucket<Post>(
            p => p.Id,
            id => new Post { Id = id },
            "post.json",
            items => StorageModelMapper.SerializeList(items, x => x.ToStored()),
            json => StorageModelMapper.DeserializeList<StoredPost, Post>(json, x => x.ToApi())
        );

        _authService.StateChanged += OnAuthStateChanged;

        _ = Task.Run(async () =>
        {
            await _lock.WaitAsync();
            try
            {
                await EnsureDramaLoadedLockedAsync();
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"后台预热加载点赞数据失败");
            }
            finally
            {
                _lock.Release();
            }
        });
    }

    private int _authEpoch;
    private bool _onlineLikesSynced;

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
                ResetAllCachesLocked();
            }
        }
        finally
        {
            _lock.Release();
        }

        LikeChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ResetAllCachesLocked()
    {
        _dramaCache = null;
        _likedVideoIdsByDrama.Clear();
        _onlineLikesSynced = false;

        foreach (object bucketObj in _buckets.Values)
        {
            switch (bucketObj)
            {
                case LikeBucket<VideoAlbum> b:
                    b.Items = null;
                    b.Ids.Clear();
                    break;
                case LikeBucket<ShortVideo> b:
                    b.Items = null;
                    b.Ids.Clear();
                    break;
                case LikeBucket<Post> b:
                    b.Items = null;
                    b.Ids.Clear();
                    break;
                case LikeBucket<Novel> b:
                    b.Items = null;
                    b.Ids.Clear();
                    break;
                case LikeBucket<Comic> b:
                    b.Items = null;
                    b.Ids.Clear();
                    break;
                case LikeBucket<Audiobook> b:
                    b.Items = null;
                    b.Ids.Clear();
                    break;
            }
        }

        _cachedUserKey = null;
    }

    private string GetCurrentUserKey() =>
        _authService.IsAuthenticated && !string.IsNullOrWhiteSpace(_authService.CurrentUser?.Id)
            ? _authService.CurrentUser.Id
            : "anonymous";

    private string GetStorageFilePath(string fileName)
    {
        string targetDir = _pathService.GetUserFolderPath(GetCurrentUserKey(), "Like");
        return Path.Combine(targetDir, fileName);
    }

    private LikeBucket<T> GetBucket<T>(LikeType type)
        where T : class => (LikeBucket<T>)_buckets[type];

    private async Task EnsureDramaLoadedLockedAsync()
    {
        string userKey = GetCurrentUserKey();
        if (_dramaCache is not null && _cachedUserKey == userKey)
        {
            return;
        }

        if (_cachedUserKey != userKey)
        {
            ResetAllCachesLocked();
        }

        _likedVideoIdsByDrama.Clear();
        string filePath = GetStorageFilePath("drama.json");
        if (File.Exists(filePath))
        {
            try
            {
                string json = await File.ReadAllTextAsync(filePath);
                List<DramaLikeItem>? items = JsonAotSerializer.Deserialize<List<DramaLikeItem>>(
                    json
                );
                _dramaCache = items ?? [];
                foreach (DramaLikeItem item in _dramaCache)
                {
                    if (!string.IsNullOrEmpty(item.DramaId) && item.LikedVideoIds is { Count: > 0 })
                    {
                        _likedVideoIdsByDrama[item.DramaId] =
                        [
                            with(StringComparer.OrdinalIgnoreCase),
                            .. item.LikedVideoIds,
                        ];
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"加载本地点赞数据文件失败: {filePath}");
                _dramaCache = [];
            }
        }
        else
        {
            _dramaCache = [];
        }

        _cachedUserKey = userKey;
    }

    private async Task<LikeBucket<T>> EnsureBucketLoadedLockedAsync<T>(
        LikeType type,
        CancellationToken cancellationToken
    )
        where T : class
    {
        string userKey = GetCurrentUserKey();
        if (_cachedUserKey != userKey)
        {
            ResetAllCachesLocked();
            _cachedUserKey = userKey;
        }

        LikeBucket<T> bucket = GetBucket<T>(type);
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
                _logger.ZLogWarning(ex, $"加载点赞缓存失败: {filePath}");
                bucket.Items = [];
            }
        }
        else
        {
            bucket.Items = [];
        }

        return bucket;
    }

    private async Task SaveDramaCacheLockedAsync()
    {
        try
        {
            string filePath = GetStorageFilePath("drama.json");
            string json = JsonAotSerializer.Serialize(_dramaCache ?? []);
            await File.WriteAllTextAsync(filePath, json);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"持久化点赞数据失败");
        }
    }

    private async Task SaveBucketLockedAsync<T>(
        LikeBucket<T> bucket,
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
            _logger.ZLogError(ex, $"持久化点赞数据失败: {bucket.FileName}");
        }
    }

    /// <inheritdoc/>
    public bool IsLiked(string dramaId, string videoId)
    {
        if (string.IsNullOrEmpty(dramaId) || string.IsNullOrEmpty(videoId))
        {
            return false;
        }

        if (_dramaCache is not null)
        {
            return _likedVideoIdsByDrama.TryGetValue(dramaId, out HashSet<string>? set)
                && set.Contains(videoId);
        }

        string filePath = GetStorageFilePath("drama.json");
        if (!File.Exists(filePath))
        {
            return false;
        }

        try
        {
            string json = File.ReadAllText(filePath);
            List<DramaLikeItem>? items = JsonAotSerializer.Deserialize<List<DramaLikeItem>>(json);
            if (items is not null)
            {
                _dramaCache = items;
                _likedVideoIdsByDrama.Clear();
                foreach (DramaLikeItem item in items)
                {
                    if (!string.IsNullOrEmpty(item.DramaId) && item.LikedVideoIds is { Count: > 0 })
                    {
                        _likedVideoIdsByDrama[item.DramaId] =
                        [
                            with(StringComparer.OrdinalIgnoreCase),
                            .. item.LikedVideoIds,
                        ];
                    }
                }

                return _likedVideoIdsByDrama.TryGetValue(dramaId, out HashSet<string>? set)
                    && set.Contains(videoId);
            }

            return false;
        }
        catch
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public bool IsLiked(string id, LikeType type)
    {
        if (string.IsNullOrEmpty(id) || type == LikeType.Drama)
        {
            return false;
        }

        HashSet<string>? ids = TryGetLoadedIdsByType(type);
        if (ids is null)
        {
            _ = IsLikedAsync(id, type);
            return false;
        }

        return ids.Contains(id);
    }

    private HashSet<string>? TryGetLoadedIdsByType(LikeType type) =>
        type switch
        {
            LikeType.VideoAlbum
                when _buckets.TryGetValue(type, out object? obj)
                    && obj is LikeBucket<VideoAlbum> { Items: not null } b => b.Ids,
            LikeType.ShortVideo
                when _buckets.TryGetValue(type, out object? obj)
                    && obj is LikeBucket<ShortVideo> { Items: not null } b => b.Ids,
            LikeType.Post
                when _buckets.TryGetValue(type, out object? obj)
                    && obj is LikeBucket<Post> { Items: not null } b => b.Ids,
            _ => null,
        };

    /// <inheritdoc/>
    public async Task<bool> IsLikedAsync(
        string dramaId,
        string videoId,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrEmpty(dramaId) || string.IsNullOrEmpty(videoId))
        {
            return false;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            await EnsureDramaLoadedLockedAsync();
            return _likedVideoIdsByDrama.TryGetValue(dramaId, out HashSet<string>? set)
                && set.Contains(videoId);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc/>
    public async Task<bool> IsLikedAsync(
        string id,
        LikeType type,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrEmpty(id) || type == LikeType.Drama)
        {
            return false;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            return (await EnsureIdsByTypeLockedAsync(type, cancellationToken)).Contains(id);
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<HashSet<string>> EnsureIdsByTypeLockedAsync(
        LikeType type,
        CancellationToken ct
    ) =>
        type switch
        {
            LikeType.VideoAlbum => (await EnsureBucketLoadedLockedAsync<VideoAlbum>(type, ct)).Ids,
            LikeType.ShortVideo => (await EnsureBucketLoadedLockedAsync<ShortVideo>(type, ct)).Ids,
            LikeType.Post => (await EnsureBucketLoadedLockedAsync<Post>(type, ct)).Ids,
            _ => [],
        };

    /// <inheritdoc/>
    public IReadOnlySet<string> GetLikedVideoIds(string dramaId)
    {
        if (string.IsNullOrEmpty(dramaId))
        {
            return EmptyVideoIdSet;
        }

        if (_dramaCache is null)
        {
            _ = IsLiked(dramaId, string.Empty);
        }

        return _likedVideoIdsByDrama.TryGetValue(dramaId, out HashSet<string>? set)
            ? set
            : EmptyVideoIdSet;
    }

    /// <inheritdoc/>
    public async Task<PhoenixOperationResult> SetDramaEpisodeLikeAsync(
        string dramaId,
        string videoId,
        bool active = true,
        Drama? drama = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dramaId);
        ArgumentException.ThrowIfNullOrWhiteSpace(videoId);

        try
        {
            PhoenixOperationResult apiResult = await _apiClient.SetDramaEpisodeLikeAsync(
                dramaId,
                videoId,
                active,
                cancellationToken
            );

            if (!apiResult.Succeeded && _authService.IsAuthenticated)
            {
                _logger.ZLogWarning($"在线分集点赞接口返回失败: {apiResult.Message}");
                return apiResult;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"在线分集点赞异常，仍更新本地状态");
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            await EnsureDramaLoadedLockedAsync();

            if (!_likedVideoIdsByDrama.TryGetValue(dramaId, out HashSet<string>? set))
            {
                set = [with(StringComparer.OrdinalIgnoreCase)];
                _likedVideoIdsByDrama[dramaId] = set;
            }

            if (active)
            {
                set.Add(videoId);
            }
            else
            {
                set.Remove(videoId);
            }

            List<DramaLikeItem> cache = _dramaCache ??= [];
            DramaLikeItem? item = cache.FirstOrDefault(d =>
                string.Equals(d.DramaId, dramaId, StringComparison.OrdinalIgnoreCase)
            );

            if (active)
            {
                if (item is null)
                {
                    cache.Insert(
                        0,
                        new DramaLikeItem
                        {
                            DramaId = dramaId,
                            Drama = drama ?? new Drama { Id = dramaId },
                            LikedVideoIds = [.. set],
                            UpdatedAtUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                        }
                    );
                }
                else
                {
                    if (drama is not null)
                    {
                        item.Drama = drama;
                    }
                    item.LikedVideoIds = [.. set];
                    item.UpdatedAtUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    cache.Remove(item);
                    cache.Insert(0, item);
                }
            }
            else if (item is not null)
            {
                item.LikedVideoIds = [.. set];
                item.UpdatedAtUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (set.Count == 0)
                {
                    cache.Remove(item);
                    _likedVideoIdsByDrama.Remove(dramaId);
                }
            }

            await SaveDramaCacheLockedAsync();
        }
        finally
        {
            _lock.Release();
        }

        LikeChanged?.Invoke(this, EventArgs.Empty);
        return new PhoenixOperationResult
        {
            Succeeded = true,
            Message = active ? "LikeSucceed".GetLocalized() : "UnlikeSucceed".GetLocalized(),
        };
    }

    /// <inheritdoc/>
    public async Task<PhoenixOperationResult> SetLikeAsync(
        string id,
        bool active,
        LikeType type,
        object? metadata = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        if (type == LikeType.Drama)
        {
            return new PhoenixOperationResult
            {
                Succeeded = false,
                Message = "短剧类型请使用 SetDramaEpisodeLikeAsync 进行分集点赞",
            };
        }

        try
        {
            PhoenixOperationResult apiResult = type switch
            {
                LikeType.ShortVideo => await _apiClient.SetShortVideoLikeAsync(
                    id,
                    active,
                    cancellationToken
                ),
                LikeType.Post => await _apiClient.SetPostLikeAsync(id, active, cancellationToken),
                // TODO: 待 PhoenixReadApi 开放 VideoAlbum、Novel、Comic、Audiobook 在线点赞接口后接入
                _ => new PhoenixOperationResult { Succeeded = true },
            };

            if (!apiResult.Succeeded && _authService.IsAuthenticated)
            {
                return apiResult;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"在线点赞异常，仍更新本地状态: id={id}, type={type}");
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            await UpdateLocalBucketByTypeLockedAsync(type, id, active, metadata, cancellationToken);
        }
        finally
        {
            _lock.Release();
        }

        LikeChanged?.Invoke(this, EventArgs.Empty);
        return new PhoenixOperationResult
        {
            Succeeded = true,
            Message = active ? "LikeSucceed".GetLocalized() : "UnlikeSucceed".GetLocalized(),
        };
    }

    /// <inheritdoc/>
    public void SyncLikedState(string id, LikeType type, bool isLiked, object? metadata = null)
    {
        if (string.IsNullOrWhiteSpace(id) || type == LikeType.Drama)
        {
            return;
        }

        _ = SyncLikedStateAsync(id, type, isLiked, metadata);
    }

    private async Task SyncLikedStateAsync(string id, LikeType type, bool isLiked, object? metadata)
    {
        await _lock.WaitAsync();
        try
        {
            await UpdateLocalBucketByTypeLockedAsync(
                type,
                id,
                isLiked,
                metadata,
                CancellationToken.None
            );
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"同步本地点赞状态失败: type={type}, id={id}");
        }
        finally
        {
            _lock.Release();
        }
    }

    private Task UpdateLocalBucketByTypeLockedAsync(
        LikeType type,
        string id,
        bool active,
        object? metadata,
        CancellationToken ct
    ) =>
        type switch
        {
            LikeType.VideoAlbum => UpdateBucketCoreLockedAsync(
                type,
                id,
                active,
                metadata as VideoAlbum,
                ct
            ),
            LikeType.ShortVideo => UpdateBucketCoreLockedAsync(
                type,
                id,
                active,
                metadata as ShortVideo,
                ct
            ),
            LikeType.Post => UpdateBucketCoreLockedAsync(type, id, active, metadata as Post, ct),
            _ => Task.CompletedTask,
        };

    private async Task UpdateBucketCoreLockedAsync<T>(
        LikeType type,
        string id,
        bool active,
        T? itemToSave,
        CancellationToken ct
    )
        where T : class
    {
        LikeBucket<T> bucket = await EnsureBucketLoadedLockedAsync<T>(type, ct);
        List<T> items = bucket.Items!;
        bool changed = false;

        if (active)
        {
            if (bucket.Ids.Add(id))
            {
                changed = true;
            }

            T entity = itemToSave ?? bucket.StubFactory(id);
            int idx = items.FindIndex(x =>
                string.Equals(bucket.IdSelector(x), id, StringComparison.OrdinalIgnoreCase)
            );
            if (idx >= 0)
            {
                if (itemToSave is not null)
                {
                    items[idx] = entity;
                    changed = true;
                }
            }
            else
            {
                items.Insert(0, entity);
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
    public async Task<LikePage> GetLikesAsync(
        int count = 20,
        int offset = 0,
        CancellationToken cancellationToken = default
    )
    {
        if (_authService.IsAuthenticated)
        {
            try
            {
                LikePage onlinePage = await _apiClient.GetLikesAsync(
                    offset,
                    count,
                    cancellationToken
                );

                List<LikeItem> hydratedItems = await HydrateLikePageItemsAsync(
                    onlinePage?.Items ?? [],
                    cancellationToken
                );

                if (hydratedItems.Count > 0)
                {
                    await _lock.WaitAsync(cancellationToken);
                    try
                    {
                        await SyncOnlineLikesToBucketsLockedAsync(hydratedItems, cancellationToken);
                    }
                    finally
                    {
                        _lock.Release();
                    }
                }

                return new LikePage
                {
                    Items = hydratedItems,
                    Total = onlinePage?.Total ?? 0,
                    NextOffset = onlinePage?.NextOffset ?? offset,
                    HasMore = onlinePage?.HasMore ?? false,
                };
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.ZLogWarning(ex, $"在线获取点赞列表失败，降级使用本地存储.");
            }
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            await EnsureDramaLoadedLockedAsync();
            int safeCount = Math.Max(1, count);
            int safeOffset = Math.Max(0, offset);

            List<DramaLikeItem> cache = _dramaCache ??= [];
            List<LikeItem> slice =
            [
                .. cache
                    .Where(d =>
                        d.Drama is not null
                        && (
                            d.LikedVideoIds.Count > 0
                            || (_authService.IsAuthenticated && !string.IsNullOrEmpty(d.DramaId))
                        )
                    )
                    .Select(d => new LikeItem
                    {
                        Target = d.Drama,
                        VideoId = d.LikedVideoIds.FirstOrDefault() ?? string.Empty,
                        LikedAtUnixMilliseconds = d.UpdatedAtUnixSeconds * 1000,
                    })
                    .Skip(safeOffset)
                    .Take(safeCount),
            ];

            return new LikePage
            {
                Items = slice,
                Total = cache.Count,
                NextOffset = safeOffset + slice.Count,
                HasMore = safeOffset + slice.Count < cache.Count,
            };
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<T>> GetLikedItemsAsync<T>(
        LikeType type,
        CancellationToken cancellationToken = default
    )
        where T : class
    {
        if (_authService.IsAuthenticated && !_onlineLikesSynced)
        {
            try
            {
                List<LikeItem> collected = [];
                int offset = 0;
                for (int pageIndex = 0; pageIndex < 3; pageIndex++)
                {
                    LikePage page = await _apiClient.GetLikesAsync(offset, 50, cancellationToken);
                    if (page.Items is { Count: > 0 })
                    {
                        collected.AddRange(page.Items);
                    }

                    if (!page.HasMore || page.NextOffset <= offset)
                    {
                        break;
                    }

                    offset = page.NextOffset;
                }

                List<LikeItem> hydrated = await HydrateLikePageItemsAsync(
                    collected,
                    cancellationToken
                );

                await _lock.WaitAsync(cancellationToken);
                try
                {
                    if (!_onlineLikesSynced)
                    {
                        await SyncOnlineLikesToBucketsLockedAsync(hydrated, cancellationToken);
                        _onlineLikesSynced = true;
                    }
                }
                finally
                {
                    _lock.Release();
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.ZLogWarning(ex, $"在线同步点赞分类失败 (Type={type})，降级使用本地存储.");
            }
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            LikeBucket<T> bucket = await EnsureBucketLoadedLockedAsync<T>(type, cancellationToken);
            return [.. (bucket.Items ?? [])];
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<List<LikeItem>> HydrateLikePageItemsAsync(
        IReadOnlyList<LikeItem> rawItems,
        CancellationToken ct
    )
    {
        if (rawItems.Count == 0)
        {
            return [];
        }

        List<string> dramaIds =
        [
            .. rawItems
                .Select(static i => i.Target.Value is Drama d ? d.Id : string.Empty)
                .Where(static id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.Ordinal),
        ];

        Dictionary<string, Drama> dramaMap = [with(StringComparer.Ordinal)];
        if (dramaIds.Count > 0)
        {
            try
            {
                foreach (string[] chunk in dramaIds.Chunk(50))
                {
                    IReadOnlyList<Drama> details = await _apiClient.GetBatchDramaDetailsAsync(
                        chunk,
                        ct
                    );
                    foreach (Drama d in details)
                    {
                        if (!string.IsNullOrWhiteSpace(d.Id))
                        {
                            dramaMap[d.Id] = d;
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.ZLogWarning(ex, $"补全点赞短剧详情失败");
            }
        }

        List<LikeItem> result = [with(rawItems.Count)];
        foreach (LikeItem item in rawItems)
        {
            if (item.Target.Value is Drama orig && dramaMap.TryGetValue(orig.Id, out Drama? full))
            {
                Drama merged = new()
                {
                    Id = orig.Id,
                    Title = !string.IsNullOrWhiteSpace(full.Title) ? full.Title : orig.Title,
                    Description = !string.IsNullOrWhiteSpace(full.Description)
                        ? full.Description
                        : orig.Description,
                    CoverUrl = !string.IsNullOrWhiteSpace(full.CoverUrl)
                        ? full.CoverUrl
                        : orig.CoverUrl,
                    Credits = full.Credits.Count > 0 ? full.Credits : orig.Credits,
                    Category = !string.IsNullOrWhiteSpace(full.Category)
                        ? full.Category
                        : orig.Category,
                    Tags = full.Tags.Count > 0 ? full.Tags : orig.Tags,
                    Remark = !string.IsNullOrWhiteSpace(full.Remark) ? full.Remark : orig.Remark,
                    Status = full.Status != ReleaseStatus.Unknown ? full.Status : orig.Status,
                    EpisodeCount = full.EpisodeCount > 0 ? full.EpisodeCount : orig.EpisodeCount,
                    OnlineDate = !string.IsNullOrWhiteSpace(full.OnlineDate)
                        ? full.OnlineDate
                        : orig.OnlineDate,
                    CreatedAtUnixSeconds =
                        full.CreatedAtUnixSeconds > 0
                            ? full.CreatedAtUnixSeconds
                            : orig.CreatedAtUnixSeconds,
                    Score = full.Score > 0 ? full.Score : orig.Score,
                    Heat = full.Heat > 0 ? full.Heat : orig.Heat,
                    PlayCount = full.PlayCount > 0 ? full.PlayCount : orig.PlayCount,
                    LikeCount = full.LikeCount > 0 ? full.LikeCount : orig.LikeCount,
                    FavoriteCount =
                        full.FavoriteCount > 0 ? full.FavoriteCount : orig.FavoriteCount,
                    IsAiGenerated = full.IsAiGenerated || orig.IsAiGenerated,
                    TrailerVideoIds =
                        full.TrailerVideoIds.Count > 0
                            ? full.TrailerVideoIds
                            : orig.TrailerVideoIds,
                };
                result.Add(
                    new LikeItem
                    {
                        Target = merged,
                        VideoId = item.VideoId,
                        Episode = item.Episode,
                        LikedAtUnixMilliseconds = item.LikedAtUnixMilliseconds,
                    }
                );
            }
            else
            {
                result.Add(item);
            }
        }

        return result;
    }

    private async Task SyncOnlineLikesToBucketsLockedAsync(
        IReadOnlyList<LikeItem> items,
        CancellationToken ct
    )
    {
        await EnsureDramaLoadedLockedAsync();
        LikeBucket<VideoAlbum> albumBucket = await EnsureBucketLoadedLockedAsync<VideoAlbum>(
            LikeType.VideoAlbum,
            ct
        );
        LikeBucket<ShortVideo> svBucket = await EnsureBucketLoadedLockedAsync<ShortVideo>(
            LikeType.ShortVideo,
            ct
        );
        LikeBucket<Post> postBucket = await EnsureBucketLoadedLockedAsync<Post>(LikeType.Post, ct);

        List<DramaLikeItem> dramaCache = _dramaCache ??= [];
        bool dramaChanged = false;
        bool albumChanged = false;
        bool svChanged = false;
        bool postChanged = false;

        foreach (LikeItem likeItem in items)
        {
            switch (likeItem.Target.Value)
            {
                case Drama onlineDrama when !string.IsNullOrEmpty(onlineDrama.Id):
                {
                    DramaLikeItem? local = dramaCache.FirstOrDefault(d =>
                        string.Equals(d.DramaId, onlineDrama.Id, StringComparison.OrdinalIgnoreCase)
                    );
                    if (local is null)
                    {
                        dramaCache.Add(
                            new DramaLikeItem
                            {
                                DramaId = onlineDrama.Id,
                                Drama = onlineDrama,
                                LikedVideoIds = string.IsNullOrEmpty(likeItem.VideoId)
                                    ? []
                                    : [likeItem.VideoId],
                                UpdatedAtUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                            }
                        );
                    }
                    else
                    {
                        local.Drama = onlineDrama;
                        if (
                            !string.IsNullOrEmpty(likeItem.VideoId)
                            && !local.LikedVideoIds.Contains(
                                likeItem.VideoId,
                                StringComparer.OrdinalIgnoreCase
                            )
                        )
                        {
                            local.LikedVideoIds.Add(likeItem.VideoId);
                        }
                    }
                    dramaChanged = true;
                    break;
                }
                case VideoAlbum album when !string.IsNullOrEmpty(album.Id):
                {
                    UpsertBucketItem(albumBucket, album);
                    albumChanged = true;
                    break;
                }
                case ShortVideo sv
                    when !string.IsNullOrEmpty(sv.VideoId) || !string.IsNullOrEmpty(sv.Id):
                {
                    UpsertBucketItem(svBucket, sv);
                    svChanged = true;
                    break;
                }
                case Post post when !string.IsNullOrEmpty(post.Id):
                {
                    UpsertBucketItem(postBucket, post);
                    postChanged = true;
                    break;
                }
            }
        }

        if (dramaChanged)
        {
            await SaveDramaCacheLockedAsync();
        }
        if (albumChanged)
        {
            await SaveBucketLockedAsync(albumBucket, ct);
        }
        if (svChanged)
        {
            await SaveBucketLockedAsync(svBucket, ct);
        }
        if (postChanged)
        {
            await SaveBucketLockedAsync(postBucket, ct);
        }
    }

    private static void UpsertBucketItem<T>(LikeBucket<T> bucket, T item)
        where T : class
    {
        string id = bucket.IdSelector(item);
        if (string.IsNullOrEmpty(id))
        {
            return;
        }

        bucket.Items ??= [];
        int idx = bucket.Items.FindIndex(existing =>
            string.Equals(bucket.IdSelector(existing), id, StringComparison.OrdinalIgnoreCase)
        );
        if (idx >= 0)
        {
            bucket.Items[idx] = item;
        }
        else
        {
            bucket.Items.Add(item);
        }
        bucket.Ids.Add(id);
    }

    /// <inheritdoc/>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            ResetAllCachesLocked();
            await EnsureDramaLoadedLockedAsync();
        }
        finally
        {
            _lock.Release();
        }

        LikeChanged?.Invoke(this, EventArgs.Empty);
    }
}
