using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Storage;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 剧集预约服务实现（Users/{userKey}/Reservation 存轻量索引，Cache/Metadata 存共享剧集详情）.
/// </summary>
public sealed class ReservationService : IReservationService
{
    private readonly PhoenixReadApiClient _apiClient;
    private readonly IAuthenticationService _authService;
    private readonly IMediaMetadataCacheService _metadataCache;
    private readonly IStatisticsService _statisticsService;
    private readonly ILogger<ReservationService> _logger;
    private readonly UserScopedJsonStore<StoredReservationIndex> _store;

    private int _authEpoch;

    /// <inheritdoc/>
    public event EventHandler? ReservationChanged;

    public ReservationService(
        PhoenixReadApiClient apiClient,
        IAuthenticationService authService,
        IPathService pathService,
        IMediaMetadataCacheService metadataCache,
        IStatisticsService statisticsService,
        ILogger<ReservationService> logger
    )
    {
        _apiClient = apiClient;
        _authService = authService;
        _metadataCache = metadataCache;
        _statisticsService = statisticsService;
        _logger = logger;
        _store = new UserScopedJsonStore<StoredReservationIndex>(
            authService,
            pathService,
            logger,
            "Reservation",
            "drama.json",
            x => x.Id
        );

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
            await _store.ResetAsync();
        }

        ReservationChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc/>
    public bool IsReserved(string dramaId) => _store.ContainsSync(dramaId);

    /// <inheritdoc/>
    public Task<bool> IsReservedAsync(
        string dramaId,
        CancellationToken cancellationToken = default
    ) => _store.ContainsAsync(dramaId, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ReservationItem>> GetReservationsAsync(
        int count = 20,
        int offset = 0,
        bool isAvailable = false,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    )
    {
        if (_authService.IsAuthenticated)
        {
            try
            {
                ReservationPage onlinePage = isAvailable
                    ? await _apiClient.GetAvailableReservationsAsync(
                        offset: offset,
                        count: count,
                        cancellationToken: cancellationToken
                    )
                    : await _apiClient.GetPendingReservationsAsync(
                        offset: offset,
                        count: count,
                        cancellationToken: cancellationToken
                    );

                IReadOnlyList<ReservationItem> onlineItems = onlinePage.Items ?? [];

                // 同步缓存剧集元数据
                List<Drama> dramasToCache =
                [
                    .. onlineItems
                        .Where(x => !string.IsNullOrWhiteSpace(x.DramaId))
                        .Select(x => new Drama
                        {
                            Id = x.DramaId,
                            Title = x.Title,
                            CoverUrl = x.CoverUrl,
                            TrailerVideoIds = x.TrailerVideoIds,
                        }),
                ];
                if (dramasToCache.Count > 0)
                {
                    await _metadataCache.UpsertDramasAsync(dramasToCache, cancellationToken);
                }

                // 同步更新当前用户索引
                await _store.MutateAsync(
                    (items, _) =>
                    {
                        bool changed = false;
                        foreach (ReservationItem onlineItem in onlineItems)
                        {
                            if (string.IsNullOrWhiteSpace(onlineItem.DramaId))
                            {
                                continue;
                            }

                            StoredReservationIndex index = new()
                            {
                                Id = onlineItem.DramaId,
                                AddedAtUnixMilliseconds =
                                    onlineItem.ReservedAtUnixSeconds > 0
                                        ? onlineItem.ReservedAtUnixSeconds * 1000
                                        : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                                ReleaseAtUnixSeconds = onlineItem.ReleaseAtUnixSeconds,
                                IsAvailable = isAvailable || onlineItem.IsAvailable,
                                TrailerVideoIds = onlineItem.TrailerVideoIds ?? [],
                            };

                            int existing = items.FindIndex(p =>
                                string.Equals(
                                    p.Id,
                                    onlineItem.DramaId,
                                    StringComparison.OrdinalIgnoreCase
                                )
                            );
                            if (existing >= 0)
                            {
                                items[existing] = index;
                            }
                            else
                            {
                                items.Add(index);
                            }
                            changed = true;
                        }
                        return changed;
                    },
                    cancellationToken
                );

                return onlineItems;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(
                    ex,
                    $"从在线 API 获取预约列表失败 (isAvailable={isAvailable})，降级使用本地缓存."
                );
            }
        }

        IReadOnlyList<StoredReservationIndex> localAll = await _store.GetAllAsync(
            cancellationToken
        );
        if (localAll.Count == 0)
        {
            return [];
        }

        if (!_authService.IsAuthenticated)
        {
            await RefreshLocalAvailabilityAsync(localAll, cancellationToken);
            localAll = await _store.GetAllAsync(cancellationToken);
        }

        List<StoredReservationIndex> filtered =
        [
            .. localAll.Where(x => x.IsAvailable == isAvailable).Skip(offset).Take(count),
        ];
        if (filtered.Count == 0)
        {
            return [];
        }

        IReadOnlyDictionary<string, Drama> dramaMap = await _metadataCache.ResolveDramasAsync(
            filtered.Select(x => x.Id),
            forceRefresh: forceRefresh,
            cancellationToken: cancellationToken
        );

        return
        [
            .. filtered.Select(idx =>
            {
                dramaMap.TryGetValue(idx.Id, out Drama? drama);
                return new ReservationItem
                {
                    Id = idx.Id,
                    DramaId = idx.Id,
                    Title = drama?.Title ?? string.Empty,
                    CoverUrl = drama?.CoverUrl ?? string.Empty,
                    ReservedAtUnixSeconds = idx.AddedAtUnixMilliseconds / 1000,
                    ReleaseAtUnixSeconds = idx.ReleaseAtUnixSeconds,
                    IsAvailable = idx.IsAvailable,
                    TrailerVideoIds = idx.TrailerVideoIds,
                };
            }),
        ];
    }

    /// <inheritdoc/>
    public async Task<bool> SetReservationAsync(
        string dramaId,
        bool isReserved,
        string? title = null,
        Uri? coverUri = null,
        string? videoId = null,
        long releaseAtUnixSeconds = 0,
        IReadOnlyList<string>? trailerVideoIds = null,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(dramaId))
        {
            return false;
        }

        if (_authService.IsAuthenticated)
        {
            PhoenixOperationResult result = await _apiClient.SetReservationAsync(
                dramaId: dramaId,
                active: isReserved,
                cancellationToken: cancellationToken
            );

            if (!result.Succeeded)
            {
                _logger.ZLogWarning($"调用在线设置预约接口失败: {result.Message}");
                return false;
            }
        }
        else
        {
            try
            {
                await _apiClient.SetReservationAsync(
                    dramaId: dramaId,
                    active: isReserved,
                    cancellationToken: cancellationToken
                );
            }
            catch
            {
                // 匿名状态服务端可能报错，忽略网络错误直接存本地
            }
        }

        if (isReserved && (!string.IsNullOrWhiteSpace(title) || coverUri is not null))
        {
            await _metadataCache.UpsertDramasAsync(
                [
                    new Drama
                    {
                        Id = dramaId,
                        Title = title ?? string.Empty,
                        CoverUrl = coverUri?.AbsoluteUri ?? string.Empty,
                        TrailerVideoIds = trailerVideoIds ?? [],
                    },
                ],
                cancellationToken
            );
        }

        bool newlyReserved = false;
        await _store.MutateAsync(
            (items, _) =>
            {
                if (isReserved)
                {
                    StoredReservationIndex entry = new()
                    {
                        Id = dramaId,
                        AddedAtUnixMilliseconds = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                        ReleaseAtUnixSeconds = releaseAtUnixSeconds,
                        IsAvailable = false,
                        TrailerVideoIds = trailerVideoIds ?? [],
                    };

                    int idx = items.FindIndex(p =>
                        string.Equals(p.Id, dramaId, StringComparison.OrdinalIgnoreCase)
                    );
                    if (idx >= 0)
                    {
                        items[idx] = entry;
                    }
                    else
                    {
                        newlyReserved = true;
                        items.Insert(0, entry);
                    }
                    return true;
                }

                return items.RemoveAll(p =>
                        string.Equals(p.Id, dramaId, StringComparison.OrdinalIgnoreCase)
                    ) > 0;
            },
            cancellationToken
        );

        if (isReserved && newlyReserved)
        {
            await _statisticsService.RecordActionAsync(
                StatisticsActionType.Reservation,
                1,
                cancellationToken
            );
        }

        ReservationChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <inheritdoc/>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        _ = await GetReservationsAsync(
            count: 100,
            offset: 0,
            isAvailable: false,
            forceRefresh: true,
            cancellationToken: cancellationToken
        );
        _ = await GetReservationsAsync(
            count: 100,
            offset: 0,
            isAvailable: true,
            forceRefresh: true,
            cancellationToken: cancellationToken
        );
    }

    private async Task RefreshLocalAvailabilityAsync(
        IReadOnlyList<StoredReservationIndex> items,
        CancellationToken cancellationToken
    )
    {
        List<string> ids =
        [
            .. items
                .Select(i => i.Id)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
        if (ids.Count == 0)
        {
            return;
        }

        try
        {
            IReadOnlyList<DramaDetails> details = await _apiClient.GetBatchDramaDetailsAsync(
                ids,
                cancellationToken
            );
            Dictionary<string, DramaDetails> detailMap = details.ToDictionary(
                d => d.Drama.Id,
                StringComparer.OrdinalIgnoreCase
            );

            await _metadataCache.UpsertDramasAsync(details.Select(d => d.Drama), cancellationToken);

            await _store.MutateAsync(
                (storedItems, _) =>
                {
                    bool changed = false;
                    for (int i = 0; i < storedItems.Count; i++)
                    {
                        StoredReservationIndex item = storedItems[i];
                        if (detailMap.TryGetValue(item.Id, out DramaDetails? detail))
                        {
                            bool online = detail.Episodes is { Count: > 0 };
                            if (item.IsAvailable != online)
                            {
                                storedItems[i] = new StoredReservationIndex
                                {
                                    Id = item.Id,
                                    AddedAtUnixMilliseconds = item.AddedAtUnixMilliseconds,
                                    ReleaseAtUnixSeconds = item.ReleaseAtUnixSeconds,
                                    IsAvailable = online,
                                    TrailerVideoIds = item.TrailerVideoIds,
                                };
                                changed = true;
                            }
                        }
                    }
                    return changed;
                },
                cancellationToken
            );
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"批量校验预约剧集上线状态失败");
        }
    }
}
