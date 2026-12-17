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
/// 点赞服务实现（Users/{userKey}/Like 存轻量索引，Cache/Metadata 存共享详情）.
/// </summary>
public sealed class LikeService : ILikeService
{
    private static readonly IReadOnlySet<string> EmptyVideoIdSet = new HashSet<string>();

    private readonly PhoenixReadApiClient _apiClient;
    private readonly IAuthenticationService _authService;
    private readonly IMediaMetadataCacheService _metadataCache;
    private readonly IStatisticsService _statisticsService;
    private readonly ILogger<LikeService> _logger;

    private readonly UserScopedJsonStore<DramaLikeItem> _dramaStore;
    private readonly UserScopedJsonStore<StoredUserItemIndex> _videoAlbumStore;
    private readonly UserScopedJsonStore<StoredUserItemIndex> _shortVideoStore;
    private readonly UserScopedJsonStore<StoredUserItemIndex> _postStore;

    private readonly Dictionary<string, HashSet<string>> _likedVideoIdsByDrama =
    [
        with(StringComparer.OrdinalIgnoreCase),
    ];
    private readonly Lock _videoIdMapLock = new();

    private int _authEpoch;
    private bool _onlineLikesSynced;

    /// <inheritdoc/>
    public event EventHandler? LikeChanged;

    public LikeService(
        PhoenixReadApiClient apiClient,
        IAuthenticationService authService,
        IPathService pathService,
        IMediaMetadataCacheService metadataCache,
        IStatisticsService statisticsService,
        ILogger<LikeService> logger
    )
    {
        _apiClient = apiClient;
        _authService = authService;
        _metadataCache = metadataCache;
        _statisticsService = statisticsService;
        _logger = logger;

        _dramaStore = new UserScopedJsonStore<DramaLikeItem>(
            authService,
            pathService,
            logger,
            "Like",
            "drama.json",
            x => x.DramaId
        );
        _videoAlbumStore = CreateIndexStore(authService, pathService, logger, "video_album.json");
        _shortVideoStore = CreateIndexStore(authService, pathService, logger, "short_video.json");
        _postStore = CreateIndexStore(authService, pathService, logger, "post.json");

        _authService.StateChanged += OnAuthStateChanged;

        _ = Task.Run(async () =>
        {
            try
            {
                await RebuildDramaVideoIdMapAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"后台预热加载点赞数据失败");
            }
        });
    }

    private static UserScopedJsonStore<StoredUserItemIndex> CreateIndexStore(
        IAuthenticationService authService,
        IPathService pathService,
        ILogger logger,
        string fileName
    ) => new(authService, pathService, logger, "Like", fileName, x => x.Id);

    private void OnAuthStateChanged(object? sender, bool isAuthenticated)
    {
        int epoch = Interlocked.Increment(ref _authEpoch);
        _ = ResetCachesOnAuthChangedAsync(epoch);
    }

    private async Task ResetCachesOnAuthChangedAsync(int epoch)
    {
        if (epoch == Volatile.Read(ref _authEpoch))
        {
            _onlineLikesSynced = false;
            lock (_videoIdMapLock)
            {
                _likedVideoIdsByDrama.Clear();
            }

            await Task.WhenAll(
                _dramaStore.ResetAsync(),
                _videoAlbumStore.ResetAsync(),
                _shortVideoStore.ResetAsync(),
                _postStore.ResetAsync()
            );
        }

        LikeChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc/>
    public bool IsLiked(string dramaId, string videoId)
    {
        if (string.IsNullOrWhiteSpace(dramaId))
        {
            return false;
        }

        if (!_dramaStore.ContainsSync(dramaId))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(videoId))
        {
            return true;
        }

        lock (_videoIdMapLock)
        {
            if (_likedVideoIdsByDrama.TryGetValue(dramaId, out HashSet<string>? set))
            {
                return set.Contains(videoId);
            }
        }

        // 若内存映射尚未初始化，后台触发异步重建并在完成后通过 LikeChanged 通知刷新，避免同步阻塞 UI 线程
        _ = EnsureDramaVideoIdMapLoadedAndNotifyAsync();
        return false;
    }

    /// <inheritdoc/>
    public bool IsLiked(string id, LikeType type)
    {
        if (string.IsNullOrWhiteSpace(id) || type == LikeType.Drama)
        {
            return false;
        }

        return ResolveIndexStore(type)?.ContainsSync(id) ?? false;
    }

    /// <inheritdoc/>
    public async Task<bool> IsLikedAsync(
        string dramaId,
        string videoId,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(dramaId) || string.IsNullOrWhiteSpace(videoId))
        {
            return false;
        }

        await EnsureDramaVideoIdMapLoadedAsync(cancellationToken);
        lock (_videoIdMapLock)
        {
            return _likedVideoIdsByDrama.TryGetValue(dramaId, out HashSet<string>? set)
                && set.Contains(videoId);
        }
    }

    /// <inheritdoc/>
    public async Task<bool> IsLikedAsync(
        string id,
        LikeType type,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(id) || type == LikeType.Drama)
        {
            return false;
        }

        UserScopedJsonStore<StoredUserItemIndex>? store = ResolveIndexStore(type);
        return store is not null && await store.ContainsAsync(id, cancellationToken);
    }

    /// <inheritdoc/>
    public IReadOnlySet<string> GetLikedVideoIds(string dramaId)
    {
        if (string.IsNullOrWhiteSpace(dramaId))
        {
            return EmptyVideoIdSet;
        }

        lock (_videoIdMapLock)
        {
            if (_likedVideoIdsByDrama.TryGetValue(dramaId, out HashSet<string>? set))
            {
                return new HashSet<string>(set, StringComparer.OrdinalIgnoreCase);
            }
        }

        return EmptyVideoIdSet;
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
            _logger.ZLogWarning(ex, $"调用在线分集点赞接口异常，同步更新本地索引: {dramaId}");
        }

        if (active && drama is not null)
        {
            await _metadataCache.UpsertDramasAsync([drama], cancellationToken);
        }

        bool changed = await _dramaStore.MutateAsync(
            (items, _) =>
            {
                DramaLikeItem? existing = items.FirstOrDefault(x =>
                    string.Equals(x.DramaId, dramaId, StringComparison.OrdinalIgnoreCase)
                );

                if (active)
                {
                    if (existing is null)
                    {
                        items.Insert(
                            0,
                            new DramaLikeItem
                            {
                                DramaId = dramaId,
                                LikedVideoIds = [videoId],
                                UpdatedAtUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                            }
                        );
                        return true;
                    }

                    if (!existing.LikedVideoIds.Contains(videoId, StringComparer.OrdinalIgnoreCase))
                    {
                        existing.LikedVideoIds.Add(videoId);
                        existing.UpdatedAtUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                        return true;
                    }
                    return false;
                }

                if (existing is null)
                {
                    return false;
                }

                int removed = existing.LikedVideoIds.RemoveAll(v =>
                    string.Equals(v, videoId, StringComparison.OrdinalIgnoreCase)
                );
                if (existing.LikedVideoIds.Count == 0)
                {
                    items.Remove(existing);
                }
                return removed > 0;
            },
            cancellationToken
        );

        await RebuildDramaVideoIdMapAsync(cancellationToken);
        if (active && changed)
        {
            await _statisticsService.RecordActionAsync(
                StatisticsActionType.Like,
                1,
                cancellationToken
            );
        }
        LikeChanged?.Invoke(this, EventArgs.Empty);
        return new PhoenixOperationResult { Succeeded = true };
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

        if (type is LikeType.ShortVideo or LikeType.Post)
        {
            try
            {
                PhoenixOperationResult apiResult = type switch
                {
                    LikeType.ShortVideo => await _apiClient.SetShortVideoLikeAsync(
                        id,
                        active,
                        cancellationToken
                    ),
                    LikeType.Post => await _apiClient.SetPostLikeAsync(
                        id,
                        active,
                        cancellationToken
                    ),
                    _ => new PhoenixOperationResult { Succeeded = true },
                };

                if (!apiResult.Succeeded && _authService.IsAuthenticated)
                {
                    _logger.ZLogWarning(
                        $"在线点赞接口返回失败: type={type}, msg={apiResult.Message}"
                    );
                    return apiResult;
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
                    $"调用在线点赞接口异常，同步更新本地索引: type={type}, id={id}"
                );
            }
        }

        if (active)
        {
            await UpsertMetadataIfProvidedAsync(metadata, cancellationToken);
        }

        UserScopedJsonStore<StoredUserItemIndex>? store = ResolveIndexStore(type);
        bool changed =
            store is not null && await MutateIndexAsync(store, id, active, cancellationToken);

        if (active && changed)
        {
            await _statisticsService.RecordActionAsync(
                StatisticsActionType.Like,
                1,
                cancellationToken
            );
        }

        LikeChanged?.Invoke(this, EventArgs.Empty);
        return new PhoenixOperationResult { Succeeded = true };
    }

    /// <inheritdoc/>
    public void SyncLikedState(string id, LikeType type, bool isLiked, object? metadata = null)
    {
        if (string.IsNullOrWhiteSpace(id) || type == LikeType.Drama)
        {
            return;
        }

        _ = SyncLikedStateInternalAsync(id, type, isLiked, metadata);
    }

    private async Task SyncLikedStateInternalAsync(
        string id,
        LikeType type,
        bool isLiked,
        object? metadata
    )
    {
        try
        {
            if (isLiked)
            {
                await UpsertMetadataIfProvidedAsync(metadata, CancellationToken.None);
            }

            UserScopedJsonStore<StoredUserItemIndex>? store = ResolveIndexStore(type);
            if (store is not null)
            {
                await MutateIndexAsync(store, id, isLiked, CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"同步本地点赞状态失败: type={type}, id={id}");
        }
    }

    /// <inheritdoc/>
    public async Task<LikePage> GetLikesAsync(
        int count = 20,
        int offset = 0,
        bool forceRefresh = false,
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

                List<LikeItem> hydrated = await HydrateLikePageItemsAsync(
                    onlinePage.Items ?? [],
                    forceRefresh,
                    cancellationToken
                );

                await SyncOnlineLikesToStoresAsync(hydrated, cancellationToken);

                return new LikePage
                {
                    Items = hydrated,
                    Total = onlinePage.Total,
                    NextOffset = onlinePage.NextOffset,
                    HasMore = onlinePage.HasMore,
                };
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.ZLogWarning(ex, $"在线获取点赞列表失败，降级使用本地存储.");
            }
        }

        IReadOnlyList<DramaLikeItem> dramaIndices = await _dramaStore.GetAllAsync(
            cancellationToken
        );
        int safeCount = Math.Max(1, count);
        int safeOffset = Math.Max(0, offset);

        List<DramaLikeItem> slice = [.. dramaIndices.Skip(safeOffset).Take(safeCount)];
        IReadOnlyDictionary<string, Drama> dramaMap = await _metadataCache.ResolveDramasAsync(
            slice.Select(x => x.DramaId),
            forceRefresh: forceRefresh,
            cancellationToken: cancellationToken
        );

        List<LikeItem> items =
        [
            .. slice.Select(d => new LikeItem
            {
                Target = dramaMap.TryGetValue(d.DramaId, out Drama? drama)
                    ? drama
                    : new Drama { Id = d.DramaId },
                VideoId = d.LikedVideoIds.FirstOrDefault() ?? string.Empty,
                LikedAtUnixMilliseconds = d.UpdatedAtUnixSeconds * 1000,
            }),
        ];

        return new LikePage
        {
            Items = items,
            Total = dramaIndices.Count,
            NextOffset = safeOffset + slice.Count,
            HasMore = safeOffset + slice.Count < dramaIndices.Count,
        };
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<T>> GetLikedItemsAsync<T>(
        LikeType type,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    )
        where T : class
    {
        if (_authService.IsAuthenticated && (!_onlineLikesSynced || forceRefresh))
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
                    forceRefresh,
                    cancellationToken
                );
                await SyncOnlineLikesToStoresAsync(hydrated, cancellationToken);
                _onlineLikesSynced = true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.ZLogWarning(ex, $"在线同步点赞分类失败 (Type={type})，降级使用本地索引.");
            }
        }

        UserScopedJsonStore<StoredUserItemIndex>? store = ResolveIndexStore(type);
        if (store is null)
        {
            return [];
        }

        IReadOnlyList<StoredUserItemIndex> indices = await store.GetAllAsync(cancellationToken);
        List<string> ids =
        [
            .. indices
                .Select(x => x.Id)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
        if (ids.Count == 0)
        {
            return [];
        }

        return type switch
        {
            LikeType.VideoAlbum =>
            [
                .. (
                    await _metadataCache.ResolveVideoAlbumsAsync(
                        ids,
                        forceRefresh,
                        cancellationToken
                    )
                )
                    .Where(kv => ids.Contains(kv.Key, StringComparer.OrdinalIgnoreCase))
                    .Select(kv => kv.Value)
                    .OfType<T>(),
            ],
            LikeType.ShortVideo =>
            [
                .. (
                    await _metadataCache.ResolveShortVideosAsync(
                        ids,
                        forceRefresh,
                        cancellationToken
                    )
                )
                    .Where(kv => ids.Contains(kv.Key, StringComparer.OrdinalIgnoreCase))
                    .Select(kv => kv.Value)
                    .OfType<T>(),
            ],
            LikeType.Post =>
            [
                .. (await _metadataCache.ResolvePostsAsync(ids, forceRefresh, cancellationToken))
                    .Where(kv => ids.Contains(kv.Key, StringComparer.OrdinalIgnoreCase))
                    .Select(kv => kv.Value)
                    .OfType<T>(),
            ],
            _ => [],
        };
    }

    /// <inheritdoc/>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        _onlineLikesSynced = false;
        if (_authService.IsAuthenticated)
        {
            await GetLikesAsync(
                count: 20,
                offset: 0,
                forceRefresh: true,
                cancellationToken: cancellationToken
            );
        }
        else
        {
            await _dramaStore.ResetAsync();
            await RebuildDramaVideoIdMapAsync(cancellationToken);
        }

        LikeChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task<List<LikeItem>> HydrateLikePageItemsAsync(
        IReadOnlyList<LikeItem> rawItems,
        bool forceRefresh,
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
                .Select(x => x.Target.Value as Drama)
                .Where(d => d is not null && !string.IsNullOrWhiteSpace(d.Id))
                .Select(d => d!.Id)
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
        List<string> albumIds =
        [
            .. rawItems
                .Select(x => x.Target.Value as VideoAlbum)
                .Where(a => a is not null && !string.IsNullOrWhiteSpace(a.Id))
                .Select(a => a!.Id)
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
        List<string> shortVideoIds =
        [
            .. rawItems
                .Select(x => x.Target.Value as ShortVideo)
                .Where(s => s is not null && !string.IsNullOrWhiteSpace(s.Id))
                .Select(s => s!.Id)
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
        List<string> postIds =
        [
            .. rawItems
                .Select(x => x.Target.Value as Post)
                .Where(p => p is not null && !string.IsNullOrWhiteSpace(p.Id))
                .Select(p => p!.Id)
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];

        Task<IReadOnlyDictionary<string, Drama>> dramaTask =
            dramaIds.Count > 0
                ? _metadataCache.ResolveDramasAsync(dramaIds, forceRefresh, ct)
                : Task.FromResult<IReadOnlyDictionary<string, Drama>>(
                    new Dictionary<string, Drama>()
                );
        Task<IReadOnlyDictionary<string, VideoAlbum>> albumTask =
            albumIds.Count > 0
                ? _metadataCache.ResolveVideoAlbumsAsync(albumIds, forceRefresh, ct)
                : Task.FromResult<IReadOnlyDictionary<string, VideoAlbum>>(
                    new Dictionary<string, VideoAlbum>()
                );
        Task<IReadOnlyDictionary<string, ShortVideo>> svTask =
            shortVideoIds.Count > 0
                ? _metadataCache.ResolveShortVideosAsync(shortVideoIds, forceRefresh, ct)
                : Task.FromResult<IReadOnlyDictionary<string, ShortVideo>>(
                    new Dictionary<string, ShortVideo>()
                );
        Task<IReadOnlyDictionary<string, Post>> postTask =
            postIds.Count > 0
                ? _metadataCache.ResolvePostsAsync(postIds, forceRefresh, ct)
                : Task.FromResult<IReadOnlyDictionary<string, Post>>(
                    new Dictionary<string, Post>()
                );

        await Task.WhenAll(dramaTask, albumTask, svTask, postTask);

        IReadOnlyDictionary<string, Drama> dramaMap = await dramaTask;
        IReadOnlyDictionary<string, VideoAlbum> albumMap = await albumTask;
        IReadOnlyDictionary<string, ShortVideo> svMap = await svTask;
        IReadOnlyDictionary<string, Post> postMap = await postTask;

        return
        [
            .. rawItems.Select(item =>
            {
                LikeTarget target = item.Target.Value switch
                {
                    Drama d when dramaMap.TryGetValue(d.Id, out Drama? full) => new LikeTarget(
                        full
                    ),
                    VideoAlbum a when albumMap.TryGetValue(a.Id, out VideoAlbum? full) =>
                        new LikeTarget(full),
                    ShortVideo s when svMap.TryGetValue(s.Id, out ShortVideo? full) =>
                        new LikeTarget(full),
                    Post p when postMap.TryGetValue(p.Id, out Post? full) => new LikeTarget(full),
                    _ => item.Target,
                };

                return new LikeItem
                {
                    Target = target,
                    VideoId = item.VideoId,
                    LikedAtUnixMilliseconds = item.LikedAtUnixMilliseconds,
                };
            }),
        ];
    }

    private async Task SyncOnlineLikesToStoresAsync(
        IReadOnlyList<LikeItem> items,
        CancellationToken ct
    )
    {
        if (items.Count == 0)
        {
            return;
        }

        List<string> albumIds = [];
        List<string> svIds = [];
        List<string> postIds = [];
        Dictionary<string, (HashSet<string> VideoIds, long UpdatedSec)> dramaUpdates =
        [
            with(StringComparer.OrdinalIgnoreCase),
        ];

        foreach (LikeItem item in items)
        {
            switch (item.Target.Value)
            {
                case Drama d when !string.IsNullOrWhiteSpace(d.Id):
                    if (
                        !dramaUpdates.TryGetValue(
                            d.Id,
                            out (HashSet<string> VideoIds, long UpdatedSec) entry
                        )
                    )
                    {
                        entry = (
                            [with(StringComparer.OrdinalIgnoreCase)],
                            item.LikedAtUnixMilliseconds / 1000
                        );
                        dramaUpdates[d.Id] = entry;
                    }
                    if (!string.IsNullOrWhiteSpace(item.VideoId))
                    {
                        entry.VideoIds.Add(item.VideoId);
                    }
                    break;
                case VideoAlbum a when !string.IsNullOrWhiteSpace(a.Id):
                    albumIds.Add(a.Id);
                    break;
                case ShortVideo s when !string.IsNullOrWhiteSpace(s.Id):
                    svIds.Add(s.Id);
                    break;
                case Post p when !string.IsNullOrWhiteSpace(p.Id):
                    postIds.Add(p.Id);
                    break;
            }
        }

        if (dramaUpdates.Count > 0)
        {
            await _dramaStore.MutateAsync(
                (stored, _) =>
                {
                    bool changed = false;
                    foreach (
                        (
                            string dramaId,
                            (HashSet<string> VideoIds, long UpdatedSec) info
                        ) in dramaUpdates
                    )
                    {
                        DramaLikeItem? existing = stored.FirstOrDefault(x =>
                            string.Equals(x.DramaId, dramaId, StringComparison.OrdinalIgnoreCase)
                        );
                        if (existing is null)
                        {
                            stored.Add(
                                new DramaLikeItem
                                {
                                    DramaId = dramaId,
                                    LikedVideoIds = [.. info.VideoIds],
                                    UpdatedAtUnixSeconds = info.UpdatedSec,
                                }
                            );
                            changed = true;
                        }
                        else
                        {
                            foreach (string vid in info.VideoIds)
                            {
                                if (
                                    !existing.LikedVideoIds.Contains(
                                        vid,
                                        StringComparer.OrdinalIgnoreCase
                                    )
                                )
                                {
                                    existing.LikedVideoIds.Add(vid);
                                    changed = true;
                                }
                            }
                        }
                    }
                    return changed;
                },
                ct
            );
            await RebuildDramaVideoIdMapAsync(ct);
        }

        await MergeIdsIntoStoreAsync(_videoAlbumStore, albumIds, ct);
        await MergeIdsIntoStoreAsync(_shortVideoStore, svIds, ct);
        await MergeIdsIntoStoreAsync(_postStore, postIds, ct);
    }

    private static Task MergeIdsIntoStoreAsync(
        UserScopedJsonStore<StoredUserItemIndex> store,
        IReadOnlyList<string> newIds,
        CancellationToken ct
    )
    {
        if (newIds.Count == 0)
        {
            return Task.CompletedTask;
        }

        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return store.MutateAsync(
            (items, ids) =>
            {
                bool changed = false;
                foreach (string id in newIds)
                {
                    if (ids.Add(id))
                    {
                        items.Add(
                            new StoredUserItemIndex { Id = id, AddedAtUnixMilliseconds = now }
                        );
                        changed = true;
                    }
                }
                return changed;
            },
            ct
        );
    }

    private UserScopedJsonStore<StoredUserItemIndex>? ResolveIndexStore(LikeType type) =>
        type switch
        {
            LikeType.VideoAlbum => _videoAlbumStore,
            LikeType.ShortVideo => _shortVideoStore,
            LikeType.Post => _postStore,
            _ => null,
        };

    private async Task UpsertMetadataIfProvidedAsync(object? metadata, CancellationToken ct)
    {
        switch (metadata)
        {
            case Drama d:
                await _metadataCache.UpsertDramasAsync([d], ct);
                break;
            case VideoAlbum a:
                await _metadataCache.UpsertVideoAlbumsAsync([a], ct);
                break;
            case ShortVideo s:
                await _metadataCache.UpsertShortVideosAsync([s], ct);
                break;
            case Post p:
                await _metadataCache.UpsertPostsAsync([p], ct);
                break;
        }
    }

    private static Task<bool> MutateIndexAsync(
        UserScopedJsonStore<StoredUserItemIndex> store,
        string id,
        bool active,
        CancellationToken ct
    ) =>
        store.MutateAsync(
            (items, ids) =>
            {
                if (active)
                {
                    if (ids.Contains(id))
                    {
                        return false;
                    }
                    items.Insert(
                        0,
                        new StoredUserItemIndex
                        {
                            Id = id,
                            AddedAtUnixMilliseconds =
                                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                        }
                    );
                    return true;
                }

                return items.RemoveAll(x =>
                        string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase)
                    ) > 0;
            },
            ct
        );

    private async Task EnsureDramaVideoIdMapLoadedAndNotifyAsync()
    {
        try
        {
            await EnsureDramaVideoIdMapLoadedAsync(CancellationToken.None).ConfigureAwait(false);
            LikeChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"后台加载剧集点赞映射失败.");
        }
    }

    private async Task EnsureDramaVideoIdMapLoadedAsync(CancellationToken ct)
    {
        lock (_videoIdMapLock)
        {
            if (_likedVideoIdsByDrama.Count > 0)
            {
                return;
            }
        }

        await RebuildDramaVideoIdMapAsync(ct);
    }

    private async Task RebuildDramaVideoIdMapAsync(CancellationToken ct)
    {
        IReadOnlyList<DramaLikeItem> items = await _dramaStore.GetAllAsync(ct);
        RebuildDramaVideoIdMap(items);
    }

    private void RebuildDramaVideoIdMap(IReadOnlyList<DramaLikeItem> items)
    {
        lock (_videoIdMapLock)
        {
            _likedVideoIdsByDrama.Clear();
            foreach (DramaLikeItem item in items)
            {
                if (
                    !string.IsNullOrWhiteSpace(item.DramaId) && item.LikedVideoIds is { Count: > 0 }
                )
                {
                    _likedVideoIdsByDrama[item.DramaId] =
                    [
                        with(StringComparer.OrdinalIgnoreCase),
                        .. item.LikedVideoIds,
                    ];
                }
            }
        }
    }
}
