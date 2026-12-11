using Microsoft.Extensions.Logging;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Pin;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 固定条目管理服务实现（基于 UserScopedJsonStore 按类型与登录状态隔离持久化）.
/// </summary>
public sealed class PinService : IPinService
{
    private readonly IAuthenticationService _authService;
    private readonly Dictionary<PinType, UserScopedJsonStore<PinItem>> _stores = [];
    private int _authEpoch;

    /// <inheritdoc/>
    public event EventHandler? PinChanged;

    public PinService(
        IPathService pathService,
        IAuthenticationService authService,
        ILogger<PinService> logger
    )
    {
        _authService = authService;

        foreach (PinType type in Enum.GetValues<PinType>())
        {
            string fileName = type switch
            {
                PinType.User => "user.json",
                PinType.Drama => "drama.json",
                PinType.VideoAlbum => "video_album.json",
                PinType.ShortVideo => "short_video.json",
                PinType.Post => "post.json",
                PinType.Book => "book.json",
                PinType.Audiobook => "audiobook.json",
                _ => "drama.json",
            };
            _stores[type] = new UserScopedJsonStore<PinItem>(
                authService,
                pathService,
                logger,
                "Pin",
                fileName,
                x => x.Id
            );
        }

        _authService.StateChanged += OnAuthStateChanged;
    }

    private void OnAuthStateChanged(object? sender, bool isAuthenticated)
    {
        int epoch = Interlocked.Increment(ref _authEpoch);
        _ = ResetCachesOnAuthChangedAsync(epoch);
    }

    private async Task ResetCachesOnAuthChangedAsync(int epoch)
    {
        if (epoch == Volatile.Read(ref _authEpoch))
        {
            await Task.WhenAll(_stores.Values.Select(s => s.ResetAsync()));
        }

        PinChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc/>
    public bool IsPinned(string id, PinType? type = null)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        if (type.HasValue)
        {
            return _stores.TryGetValue(type.Value, out UserScopedJsonStore<PinItem>? store)
                && store.ContainsSync(id);
        }

        foreach (UserScopedJsonStore<PinItem> store in _stores.Values)
        {
            if (store.ContainsSync(id))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public async Task<bool> IsPinnedAsync(
        string id,
        PinType? type = null,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        if (type.HasValue)
        {
            return _stores.TryGetValue(type.Value, out UserScopedJsonStore<PinItem>? store)
                && await store.ContainsAsync(id, cancellationToken);
        }

        foreach (UserScopedJsonStore<PinItem> store in _stores.Values)
        {
            if (await store.ContainsAsync(id, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PinItem>> GetPinnedItemsAsync(
        PinType? type = null,
        CancellationToken cancellationToken = default
    )
    {
        if (type.HasValue)
        {
            return _stores.TryGetValue(type.Value, out UserScopedJsonStore<PinItem>? store)
                ? await store.GetAllAsync(cancellationToken)
                : [];
        }

        List<PinItem> all = [];
        foreach (UserScopedJsonStore<PinItem> store in _stores.Values)
        {
            all.AddRange(await store.GetAllAsync(cancellationToken));
        }

        return all;
    }

    /// <inheritdoc/>
    public async Task<bool> PinAsync(PinItem item, CancellationToken cancellationToken = default)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.Id))
        {
            return false;
        }

        if (await IsPinnedAsync(item.Id, type: null, cancellationToken))
        {
            return false;
        }

        if (!_stores.TryGetValue(item.Type, out UserScopedJsonStore<PinItem>? store))
        {
            return false;
        }

        bool changed = await store.MutateAsync(
            (items, ids) =>
            {
                if (ids.Contains(item.Id))
                {
                    return false;
                }

                items.Insert(0, item);
                return true;
            },
            cancellationToken
        );

        if (changed)
        {
            PinChanged?.Invoke(this, EventArgs.Empty);
        }

        return changed;
    }

    /// <inheritdoc/>
    public async Task<bool> UnpinAsync(
        string id,
        PinType? type = null,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        bool removed = false;
        if (type.HasValue)
        {
            if (_stores.TryGetValue(type.Value, out UserScopedJsonStore<PinItem>? store))
            {
                removed = await RemoveFromStoreAsync(store, id, cancellationToken);
            }
        }
        else
        {
            foreach (UserScopedJsonStore<PinItem> store in _stores.Values)
            {
                removed |= await RemoveFromStoreAsync(store, id, cancellationToken);
            }
        }

        if (removed)
        {
            PinChanged?.Invoke(this, EventArgs.Empty);
        }

        return removed;
    }

    /// <inheritdoc/>
    public Task<bool> UnpinAsync(PinItem item, CancellationToken cancellationToken = default)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.Id))
        {
            return Task.FromResult(false);
        }

        return UnpinAsync(item.Id, item.Type, cancellationToken);
    }

    private static Task<bool> RemoveFromStoreAsync(
        UserScopedJsonStore<PinItem> store,
        string id,
        CancellationToken ct
    ) =>
        store.MutateAsync(
            (items, _) =>
                items.RemoveAll(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))
                > 0,
            ct
        );
}
