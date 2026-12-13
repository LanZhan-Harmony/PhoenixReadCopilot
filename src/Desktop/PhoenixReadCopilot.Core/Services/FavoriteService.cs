using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Storage;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 收藏服务实现（Users/{userKey}/Favorite 存轻量 ID 索引，Cache/Metadata 存共享详情）.
/// </summary>
public sealed class FavoriteService : IFavoriteService
{
    private readonly PhoenixReadApiClient _apiClient;
    private readonly IAuthenticationService _authService;
    private readonly IMediaMetadataCacheService _metadataCache;
    private readonly IStatisticsService _statisticsService;
    private readonly ILogger<FavoriteService> _logger;

    private readonly UserScopedJsonStore<StoredUserItemIndex> _dramaStore;
    private readonly UserScopedJsonStore<StoredUserItemIndex> _videoAlbumStore;
    private readonly UserScopedJsonStore<StoredUserItemIndex> _shortVideoStore;
    private readonly UserScopedJsonStore<StoredUserItemIndex> _postStore;
    private readonly UserScopedJsonStore<StoredUserItemIndex> _novelStore;
    private readonly UserScopedJsonStore<StoredUserItemIndex> _comicStore;
    private readonly UserScopedJsonStore<StoredUserItemIndex> _audiobookStore;

    private int _authEpoch;

    /// <inheritdoc/>
    public event EventHandler? FavoriteChanged;

    public FavoriteService(
        PhoenixReadApiClient apiClient,
        IAuthenticationService authService,
        IPathService pathService,
        IMediaMetadataCacheService metadataCache,
        IStatisticsService statisticsService,
        ILogger<FavoriteService> logger
    )
    {
        _apiClient = apiClient;
        _authService = authService;
        _metadataCache = metadataCache;
        _statisticsService = statisticsService;
        _logger = logger;

        _dramaStore = CreateStore(authService, pathService, logger, "drama.json");
        _videoAlbumStore = CreateStore(authService, pathService, logger, "video_album.json");
        _shortVideoStore = CreateStore(authService, pathService, logger, "short_video.json");
        _postStore = CreateStore(authService, pathService, logger, "post.json");
        _novelStore = CreateStore(authService, pathService, logger, "book.json");
        _comicStore = CreateStore(authService, pathService, logger, "comic.json");
        _audiobookStore = CreateStore(authService, pathService, logger, "audiobook.json");

        _authService.StateChanged += OnAuthStateChanged;

        _ = Task.Run(async () =>
        {
            try
            {
                await _dramaStore.GetAllAsync();
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"后台预热加载收藏索引失败");
            }
        });
    }

    private static UserScopedJsonStore<StoredUserItemIndex> CreateStore(
        IAuthenticationService authService,
        IPathService pathService,
        ILogger logger,
        string fileName
    ) => new(authService, pathService, logger, "Favorite", fileName, x => x.Id);

    private void OnAuthStateChanged(object? sender, bool isAuthenticated)
    {
        int epoch = Interlocked.Increment(ref _authEpoch);
        _ = ResetCachesOnAuthChangedAsync(epoch);
    }

    private async Task ResetCachesOnAuthChangedAsync(int epoch)
    {
        if (epoch == Volatile.Read(ref _authEpoch))
        {
            await Task.WhenAll(
                _dramaStore.ResetAsync(),
                _videoAlbumStore.ResetAsync(),
                _shortVideoStore.ResetAsync(),
                _postStore.ResetAsync(),
                _novelStore.ResetAsync(),
                _comicStore.ResetAsync(),
                _audiobookStore.ResetAsync()
            );
        }

        FavoriteChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc/>
    public bool IsFavorited(string id, PhoenixContentType type = PhoenixContentType.Drama)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        return type switch
        {
            PhoenixContentType.Drama => _dramaStore.ContainsSync(id),
            PhoenixContentType.VideoAlbum => _videoAlbumStore.ContainsSync(id),
            PhoenixContentType.ShortVideo => _shortVideoStore.ContainsSync(id),
            PhoenixContentType.Post => _postStore.ContainsSync(id),
            PhoenixContentType.Book => _novelStore.ContainsSync(id) || _comicStore.ContainsSync(id),
            PhoenixContentType.Audiobook => _audiobookStore.ContainsSync(id),
            _ => false,
        };
    }

    /// <inheritdoc/>
    public async Task<bool> IsFavoritedAsync(
        string id,
        PhoenixContentType type = PhoenixContentType.Drama,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        return type switch
        {
            PhoenixContentType.Drama => await _dramaStore.ContainsAsync(id, cancellationToken),
            PhoenixContentType.VideoAlbum => await _videoAlbumStore.ContainsAsync(
                id,
                cancellationToken
            ),
            PhoenixContentType.ShortVideo => await _shortVideoStore.ContainsAsync(
                id,
                cancellationToken
            ),
            PhoenixContentType.Post => await _postStore.ContainsAsync(id, cancellationToken),
            PhoenixContentType.Book => await _novelStore.ContainsAsync(id, cancellationToken)
                || await _comicStore.ContainsAsync(id, cancellationToken),
            PhoenixContentType.Audiobook => await _audiobookStore.ContainsAsync(
                id,
                cancellationToken
            ),
            _ => false,
        };
    }

    /// <inheritdoc/>
    public void SyncFavoritedState(
        string id,
        PhoenixContentType type,
        bool isFavorited,
        object? metadata = null
    )
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        _ = SyncFavoritedStateInternalAsync(id, type, isFavorited, metadata);
    }

    private async Task SyncFavoritedStateInternalAsync(
        string id,
        PhoenixContentType type,
        bool isFavorited,
        object? metadata
    )
    {
        try
        {
            await UpsertMetadataIfProvidedAsync(metadata, CancellationToken.None);
            UserScopedJsonStore<StoredUserItemIndex>? store = ResolveStore(type, metadata);
            if (store is null)
            {
                return;
            }

            await MutateIndexAsync(store, id, isFavorited, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"同步收藏状态到本地索引失败: type={type}, id={id}");
        }
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<Drama>> GetDramaFavoritesAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    ) =>
        GetFavoritesCoreAsync(
            _dramaStore,
            _apiClient.GetDramaFavoritesAsync,
            d => d.Id,
            (ids, force, ct) => _metadataCache.ResolveDramasAsync(ids, force, ct),
            forceRefresh,
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<IReadOnlyList<VideoAlbum>> GetVideoAlbumFavoritesAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    ) =>
        GetFavoritesCoreAsync(
            _videoAlbumStore,
            _apiClient.GetVideoAlbumFavoritesAsync,
            a => a.Id,
            (ids, force, ct) => _metadataCache.ResolveVideoAlbumsAsync(ids, force, ct),
            forceRefresh,
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<IReadOnlyList<ShortVideo>> GetShortVideoFavoritesAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    ) =>
        GetFavoritesCoreAsync(
            _shortVideoStore,
            _apiClient.GetShortVideoFavoritesAsync,
            s => s.Id,
            (ids, force, ct) => _metadataCache.ResolveShortVideosAsync(ids, force, ct),
            forceRefresh,
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<IReadOnlyList<Novel>> GetNovelFavoritesAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    ) =>
        GetFavoritesCoreAsync(
            _novelStore,
            _apiClient.GetNovelFavoritesAsync,
            n => n.Id,
            (ids, force, ct) => _metadataCache.ResolveNovelsAsync(ids, force, ct),
            forceRefresh,
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<IReadOnlyList<Comic>> GetComicFavoritesAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    ) =>
        GetFavoritesCoreAsync(
            _comicStore,
            _apiClient.GetComicFavoritesAsync,
            c => c.Id,
            (ids, force, ct) => _metadataCache.ResolveComicsAsync(ids, force, ct),
            forceRefresh,
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<IReadOnlyList<Audiobook>> GetAudiobookFavoritesAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    ) =>
        GetFavoritesCoreAsync(
            _audiobookStore,
            _apiClient.GetAudiobookFavoritesAsync,
            a => a.Id,
            (ids, force, ct) => _metadataCache.ResolveAudiobooksAsync(ids, force, ct),
            forceRefresh,
            cancellationToken
        );

    /// <inheritdoc/>
    public async Task<PostFavoritePage> GetPostFavoritesAsync(
        int offset = 0,
        int count = 20,
        bool forceRefresh = false,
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

                List<Post> validPosts =
                [
                    .. page.Items.Where(p => !string.IsNullOrWhiteSpace(p.Id)),
                ];
                if (validPosts.Count > 0)
                {
                    await _metadataCache.UpsertPostsAsync(validPosts, cancellationToken);
                }

                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                if (offset == 0)
                {
                    await _postStore.ReplaceAllAsync(
                        validPosts.Select(p => new StoredUserItemIndex
                        {
                            Id = p.Id,
                            AddedAtUnixMilliseconds = now,
                        }),
                        cancellationToken
                    );
                }
                else
                {
                    await _postStore.MutateAsync(
                        (items, ids) =>
                        {
                            bool changed = false;
                            foreach (Post post in validPosts)
                            {
                                if (ids.Add(post.Id))
                                {
                                    items.Add(
                                        new StoredUserItemIndex
                                        {
                                            Id = post.Id,
                                            AddedAtUnixMilliseconds = now,
                                        }
                                    );
                                    changed = true;
                                }
                            }
                            return changed;
                        },
                        cancellationToken
                    );
                }

                return page;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.ZLogWarning(ex, $"在线获取图文收藏分页失败，降级使用本地存储.");
            }
        }

        IReadOnlyList<StoredUserItemIndex> all = await _postStore.GetAllAsync(cancellationToken);
        List<StoredUserItemIndex> slice = [.. all.Skip(offset).Take(count)];
        IReadOnlyDictionary<string, Post> cached = await _metadataCache.ResolvePostsAsync(
            slice.Select(x => x.Id),
            forceRefresh,
            cancellationToken
        );

        List<Post> items =
        [
            .. slice.Select(x =>
                cached.TryGetValue(x.Id, out Post? p) ? p : new Post { Id = x.Id }
            ),
        ];

        bool hasMore = offset + slice.Count < all.Count;
        return new PostFavoritePage
        {
            Items = items,
            NextOffset = offset + slice.Count,
            HasMore = hasMore,
        };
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
                $"调用在线收藏接口异常，同步更新本地索引: type={target.ContentType}, id={target.TargetId}"
            );
        }

        if (isFavorite)
        {
            await UpsertMetadataIfProvidedAsync(metadata, cancellationToken);
        }

        UserScopedJsonStore<StoredUserItemIndex>? store = ResolveStore(
            target.ContentType,
            metadata
        );
        bool changed =
            store is not null
            && await MutateIndexAsync(store, target.TargetId, isFavorite, cancellationToken);

        if (isFavorite && changed)
        {
            await _statisticsService.RecordActionAsync(
                StatisticsActionType.Favorite,
                1,
                cancellationToken
            );
        }

        FavoriteChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <inheritdoc/>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (_authService.IsAuthenticated)
        {
            try
            {
                await GetDramaFavoritesAsync(
                    forceRefresh: true,
                    cancellationToken: cancellationToken
                );
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.ZLogWarning(ex, $"刷新在线追剧数据失败.");
            }
        }
        else
        {
            await _dramaStore.ResetAsync();
            await _dramaStore.GetAllAsync(cancellationToken);
        }

        FavoriteChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task<IReadOnlyList<TApi>> GetFavoritesCoreAsync<TApi>(
        UserScopedJsonStore<StoredUserItemIndex> store,
        Func<CancellationToken, Task<IReadOnlyList<TApi>>> onlineIdFetcher,
        Func<TApi, string> idSelector,
        Func<
            IEnumerable<string>,
            bool,
            CancellationToken,
            Task<IReadOnlyDictionary<string, TApi>>
        > detailResolver,
        bool forceRefresh,
        CancellationToken cancellationToken
    )
        where TApi : class
    {
        List<string> orderedIds = [];

        if (_authService.IsAuthenticated)
        {
            try
            {
                IReadOnlyList<TApi> onlineItems = await onlineIdFetcher(cancellationToken);
                orderedIds =
                [
                    .. onlineItems
                        .Select(idSelector)
                        .Where(id => !string.IsNullOrWhiteSpace(id))
                        .Distinct(StringComparer.OrdinalIgnoreCase),
                ];

                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                await store.ReplaceAllAsync(
                    orderedIds.Select(id => new StoredUserItemIndex
                    {
                        Id = id,
                        AddedAtUnixMilliseconds = now,
                    }),
                    cancellationToken
                );
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.ZLogWarning(
                    ex,
                    $"在线获取 {typeof(TApi).Name} 收藏列表失败，降级使用本地索引."
                );
            }
        }

        if (orderedIds.Count == 0)
        {
            IReadOnlyList<StoredUserItemIndex> local = await store.GetAllAsync(cancellationToken);
            orderedIds =
            [
                .. local
                    .Select(x => x.Id)
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .Distinct(StringComparer.OrdinalIgnoreCase),
            ];
        }

        if (orderedIds.Count == 0)
        {
            return [];
        }

        IReadOnlyDictionary<string, TApi> resolved = await detailResolver(
            orderedIds,
            forceRefresh,
            cancellationToken
        );

        return [.. orderedIds.Where(resolved.ContainsKey).Select(id => resolved[id])];
    }

    private UserScopedJsonStore<StoredUserItemIndex>? ResolveStore(
        PhoenixContentType type,
        object? metadata
    ) =>
        type switch
        {
            PhoenixContentType.Drama => _dramaStore,
            PhoenixContentType.VideoAlbum => _videoAlbumStore,
            PhoenixContentType.ShortVideo => _shortVideoStore,
            PhoenixContentType.Post => _postStore,
            PhoenixContentType.Book => metadata is Comic ? _comicStore : _novelStore,
            PhoenixContentType.Audiobook => _audiobookStore,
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
            case Novel n:
                await _metadataCache.UpsertNovelsAsync([n], ct);
                break;
            case Comic c:
                await _metadataCache.UpsertComicsAsync([c], ct);
                break;
            case Audiobook ab:
                await _metadataCache.UpsertAudiobooksAsync([ab], ct);
                break;
        }
    }

    private static Task<bool> MutateIndexAsync(
        UserScopedJsonStore<StoredUserItemIndex> store,
        string id,
        bool isFavorite,
        CancellationToken ct
    ) =>
        store.MutateAsync(
            (items, ids) =>
            {
                if (isFavorite)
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
}
