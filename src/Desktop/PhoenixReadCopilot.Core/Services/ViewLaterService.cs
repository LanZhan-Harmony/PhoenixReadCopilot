using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Storage;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 稍后再看服务实现（Users/{userKey}/ViewLater 存轻量 ID 索引，Cache/Metadata 存共享详情）.
/// </summary>
public sealed class ViewLaterService : IViewLaterService
{
    private readonly IAuthenticationService _authService;
    private readonly IMediaMetadataCacheService _metadataCache;
    private readonly ILogger<ViewLaterService> _logger;

    private readonly UserScopedJsonStore<StoredUserItemIndex> _dramaStore;
    private readonly UserScopedJsonStore<StoredUserItemIndex> _videoAlbumStore;
    private readonly UserScopedJsonStore<StoredUserItemIndex> _shortVideoStore;
    private readonly UserScopedJsonStore<StoredUserItemIndex> _postStore;
    private readonly UserScopedJsonStore<StoredUserItemIndex> _novelStore;
    private readonly UserScopedJsonStore<StoredUserItemIndex> _comicStore;
    private readonly UserScopedJsonStore<StoredUserItemIndex> _audiobookStore;

    private int _authEpoch;

    /// <inheritdoc/>
    public event EventHandler? ViewLaterChanged;

    public ViewLaterService(
        ILogger<ViewLaterService> logger,
        IPathService pathService,
        IAuthenticationService authService,
        IMediaMetadataCacheService metadataCache
    )
    {
        _logger = logger;
        _authService = authService;
        _metadataCache = metadataCache;

        _dramaStore = CreateStore(authService, pathService, logger, "drama.json");
        _videoAlbumStore = CreateStore(authService, pathService, logger, "video_album.json");
        _shortVideoStore = CreateStore(authService, pathService, logger, "short_video.json");
        _postStore = CreateStore(authService, pathService, logger, "post.json");
        _novelStore = CreateStore(authService, pathService, logger, "book.json");
        _comicStore = CreateStore(authService, pathService, logger, "comic.json");
        _audiobookStore = CreateStore(authService, pathService, logger, "audiobook.json");

        _authService.StateChanged += OnAuthStateChanged;
    }

    private static UserScopedJsonStore<StoredUserItemIndex> CreateStore(
        IAuthenticationService authService,
        IPathService pathService,
        ILogger logger,
        string fileName
    ) => new(authService, pathService, logger, "ViewLater", fileName, x => x.Id);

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

        ViewLaterChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc/>
    public bool IsInViewLater(string id, ViewLaterType type = ViewLaterType.Drama)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        return type switch
        {
            ViewLaterType.Drama => _dramaStore.ContainsSync(id),
            ViewLaterType.VideoAlbum => _videoAlbumStore.ContainsSync(id),
            ViewLaterType.ShortVideo => _shortVideoStore.ContainsSync(id),
            ViewLaterType.Post => _postStore.ContainsSync(id),
            ViewLaterType.Book => _novelStore.ContainsSync(id) || _comicStore.ContainsSync(id),
            ViewLaterType.Audiobook => _audiobookStore.ContainsSync(id),
            _ => false,
        };
    }

    /// <inheritdoc/>
    public async Task<bool> IsInViewLaterAsync(
        string id,
        ViewLaterType type = ViewLaterType.Drama,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        return type switch
        {
            ViewLaterType.Drama => await _dramaStore.ContainsAsync(id, cancellationToken),
            ViewLaterType.VideoAlbum => await _videoAlbumStore.ContainsAsync(id, cancellationToken),
            ViewLaterType.ShortVideo => await _shortVideoStore.ContainsAsync(id, cancellationToken),
            ViewLaterType.Post => await _postStore.ContainsAsync(id, cancellationToken),
            ViewLaterType.Book => await _novelStore.ContainsAsync(id, cancellationToken)
                || await _comicStore.ContainsAsync(id, cancellationToken),
            ViewLaterType.Audiobook => await _audiobookStore.ContainsAsync(id, cancellationToken),
            _ => false,
        };
    }

    /// <inheritdoc/>
    public Task<bool> AddAsync(
        Drama drama,
        ViewLaterType type = ViewLaterType.Drama,
        CancellationToken cancellationToken = default
    ) => AddItemAsync(drama, type, cancellationToken);

    /// <inheritdoc/>
    public async Task<bool> AddItemAsync<T>(
        T item,
        ViewLaterType type,
        CancellationToken cancellationToken = default
    )
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(item);

        string id = string.Empty;
        UserScopedJsonStore<StoredUserItemIndex>? store = null;

        switch (item)
        {
            case Drama d when type == ViewLaterType.Drama:
                id = d.Id;
                store = _dramaStore;
                if (!string.IsNullOrWhiteSpace(id))
                {
                    await _metadataCache.UpsertDramasAsync([d], cancellationToken);
                }
                break;
            case VideoAlbum a when type == ViewLaterType.VideoAlbum:
                id = a.Id;
                store = _videoAlbumStore;
                if (!string.IsNullOrWhiteSpace(id))
                {
                    await _metadataCache.UpsertVideoAlbumsAsync([a], cancellationToken);
                }
                break;
            case ShortVideo s when type == ViewLaterType.ShortVideo:
                id = s.Id;
                store = _shortVideoStore;
                if (!string.IsNullOrWhiteSpace(id))
                {
                    await _metadataCache.UpsertShortVideosAsync([s], cancellationToken);
                }
                break;
            case Post p when type == ViewLaterType.Post:
                id = p.Id;
                store = _postStore;
                if (!string.IsNullOrWhiteSpace(id))
                {
                    await _metadataCache.UpsertPostsAsync([p], cancellationToken);
                }
                break;
            case BookHistoryItem b when type == ViewLaterType.Book:
                if (b.Value is Novel novel)
                {
                    id = novel.Id;
                    store = _novelStore;
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        await _metadataCache.UpsertNovelsAsync([novel], cancellationToken);
                    }
                }
                else if (b.Value is Comic comic)
                {
                    id = comic.Id;
                    store = _comicStore;
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        await _metadataCache.UpsertComicsAsync([comic], cancellationToken);
                    }
                }
                break;
            case Novel n when type == ViewLaterType.Book:
                id = n.Id;
                store = _novelStore;
                if (!string.IsNullOrWhiteSpace(id))
                {
                    await _metadataCache.UpsertNovelsAsync([n], cancellationToken);
                }
                break;
            case Comic c when type == ViewLaterType.Book:
                id = c.Id;
                store = _comicStore;
                if (!string.IsNullOrWhiteSpace(id))
                {
                    await _metadataCache.UpsertComicsAsync([c], cancellationToken);
                }
                break;
            case Audiobook ab when type == ViewLaterType.Audiobook:
                id = ab.Id;
                store = _audiobookStore;
                if (!string.IsNullOrWhiteSpace(id))
                {
                    await _metadataCache.UpsertAudiobooksAsync([ab], cancellationToken);
                }
                break;
            default:
                _logger.ZLogWarning(
                    $"AddItemAsync 传入了不匹配的类型: type={type}, T={typeof(T).Name}"
                );
                return false;
        }

        if (store is null || string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        bool changed = await store.MutateAsync(
            (items, ids) =>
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
                        AddedAtUnixMilliseconds = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                    }
                );
                return true;
            },
            cancellationToken
        );

        if (changed)
        {
            ViewLaterChanged?.Invoke(this, EventArgs.Empty);
        }

        return changed;
    }

    /// <inheritdoc/>
    public async Task RemoveAsync(
        string id,
        ViewLaterType type = ViewLaterType.Drama,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        bool changed = false;
        if (type == ViewLaterType.Book)
        {
            changed |= await RemoveFromStoreAsync(_novelStore, id, cancellationToken);
            changed |= await RemoveFromStoreAsync(_comicStore, id, cancellationToken);
        }
        else
        {
            UserScopedJsonStore<StoredUserItemIndex>? store = ResolveSingleStore(type);
            if (store is not null)
            {
                changed = await RemoveFromStoreAsync(store, id, cancellationToken);
            }
        }

        if (changed)
        {
            ViewLaterChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private static Task<bool> RemoveFromStoreAsync(
        UserScopedJsonStore<StoredUserItemIndex> store,
        string id,
        CancellationToken ct
    ) =>
        store.MutateAsync(
            (items, _) =>
                items.RemoveAll(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase))
                > 0,
            ct
        );

    /// <inheritdoc/>
    public async Task ClearAsync(
        ViewLaterType type = ViewLaterType.Drama,
        CancellationToken cancellationToken = default
    )
    {
        if (type == ViewLaterType.Book)
        {
            await _novelStore.ReplaceAllAsync([], cancellationToken);
            await _comicStore.ReplaceAllAsync([], cancellationToken);
        }
        else
        {
            UserScopedJsonStore<StoredUserItemIndex>? store = ResolveSingleStore(type);
            if (store is not null)
            {
                await store.ReplaceAllAsync([], cancellationToken);
            }
        }

        ViewLaterChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<Drama>> GetAllAsync(
        ViewLaterType type = ViewLaterType.Drama,
        CancellationToken cancellationToken = default
    ) => GetItemsAsync<Drama>(type, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<T>> GetItemsAsync<T>(
        ViewLaterType type,
        CancellationToken cancellationToken = default
    )
        where T : notnull
    {
        switch (type)
        {
            case ViewLaterType.Drama:
                return await ResolveOrderedAsync(
                        _dramaStore,
                        ids => _metadataCache.ResolveDramasAsync(ids, false, cancellationToken),
                        cancellationToken
                    ) as IReadOnlyList<T>
                    ?? [];
            case ViewLaterType.VideoAlbum:
                return await ResolveOrderedAsync(
                        _videoAlbumStore,
                        ids =>
                            _metadataCache.ResolveVideoAlbumsAsync(ids, false, cancellationToken),
                        cancellationToken
                    ) as IReadOnlyList<T>
                    ?? [];
            case ViewLaterType.ShortVideo:
                return await ResolveOrderedAsync(
                        _shortVideoStore,
                        ids =>
                            _metadataCache.ResolveShortVideosAsync(ids, false, cancellationToken),
                        cancellationToken
                    ) as IReadOnlyList<T>
                    ?? [];
            case ViewLaterType.Post:
                return await ResolveOrderedAsync(
                        _postStore,
                        ids => _metadataCache.ResolvePostsAsync(ids, false, cancellationToken),
                        cancellationToken
                    ) as IReadOnlyList<T>
                    ?? [];
            case ViewLaterType.Audiobook:
                return await ResolveOrderedAsync(
                        _audiobookStore,
                        ids => _metadataCache.ResolveAudiobooksAsync(ids, false, cancellationToken),
                        cancellationToken
                    ) as IReadOnlyList<T>
                    ?? [];
            case ViewLaterType.Book:
            {
                IReadOnlyList<StoredUserItemIndex> novelIndices = await _novelStore.GetAllAsync(
                    cancellationToken
                );
                IReadOnlyList<StoredUserItemIndex> comicIndices = await _comicStore.GetAllAsync(
                    cancellationToken
                );

                Task<IReadOnlyDictionary<string, Novel>> novelTask =
                    novelIndices.Count > 0
                        ? _metadataCache.ResolveNovelsAsync(
                            novelIndices.Select(x => x.Id),
                            false,
                            cancellationToken
                        )
                        : Task.FromResult<IReadOnlyDictionary<string, Novel>>(
                            new Dictionary<string, Novel>()
                        );
                Task<IReadOnlyDictionary<string, Comic>> comicTask =
                    comicIndices.Count > 0
                        ? _metadataCache.ResolveComicsAsync(
                            comicIndices.Select(x => x.Id),
                            false,
                            cancellationToken
                        )
                        : Task.FromResult<IReadOnlyDictionary<string, Comic>>(
                            new Dictionary<string, Comic>()
                        );

                await Task.WhenAll(novelTask, comicTask);
                IReadOnlyDictionary<string, Novel> novelMap = await novelTask;
                IReadOnlyDictionary<string, Comic> comicMap = await comicTask;

                List<(long AddedAt, BookHistoryItem Item)> combined = [];
                foreach (StoredUserItemIndex idx in novelIndices)
                {
                    if (novelMap.TryGetValue(idx.Id, out Novel? n))
                    {
                        combined.Add((idx.AddedAtUnixMilliseconds, new BookHistoryItem(n)));
                    }
                }
                foreach (StoredUserItemIndex idx in comicIndices)
                {
                    if (comicMap.TryGetValue(idx.Id, out Comic? c))
                    {
                        combined.Add((idx.AddedAtUnixMilliseconds, new BookHistoryItem(c)));
                    }
                }

                combined.Sort((a, b) => b.AddedAt.CompareTo(a.AddedAt));
                List<BookHistoryItem> orderedBooks = [.. combined.Select(x => x.Item)];
                return orderedBooks as IReadOnlyList<T> ?? [];
            }
            default:
                return [];
        }
    }

    private static async Task<IReadOnlyList<TApi>> ResolveOrderedAsync<TApi>(
        UserScopedJsonStore<StoredUserItemIndex> store,
        Func<IEnumerable<string>, Task<IReadOnlyDictionary<string, TApi>>> resolver,
        CancellationToken cancellationToken
    )
        where TApi : class
    {
        IReadOnlyList<StoredUserItemIndex> indices = await store.GetAllAsync(cancellationToken);
        if (indices.Count == 0)
        {
            return [];
        }

        IReadOnlyDictionary<string, TApi> map = await resolver(indices.Select(x => x.Id));
        return [.. indices.Where(idx => map.ContainsKey(idx.Id)).Select(idx => map[idx.Id])];
    }

    private UserScopedJsonStore<StoredUserItemIndex>? ResolveSingleStore(ViewLaterType type) =>
        type switch
        {
            ViewLaterType.Drama => _dramaStore,
            ViewLaterType.VideoAlbum => _videoAlbumStore,
            ViewLaterType.ShortVideo => _shortVideoStore,
            ViewLaterType.Post => _postStore,
            ViewLaterType.Audiobook => _audiobookStore,
            _ => null,
        };
}
