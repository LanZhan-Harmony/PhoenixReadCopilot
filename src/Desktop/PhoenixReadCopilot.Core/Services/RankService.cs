using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 榜单服务实现，提供短剧排行榜与演职员排行榜拉取.
/// </summary>
public sealed class RankService(
    PhoenixReadApiClient apiClient,
    ISettingsService settingsService,
    ILogger<RankService> logger
) : IRankService
{
    private readonly PhoenixReadApiClient _apiClient = apiClient;
    private readonly ISettingsService _settingsService = settingsService;
    private readonly ILogger<RankService> _logger = logger;
    private readonly Lock _filterCacheLock = new();
    private readonly Dictionary<
        (ShortDramaLeaderboardCategory Category, ShortDramaLeaderboardType Type),
        IReadOnlyList<ShortDramaFilterGroup>
    > _filterCache = [];

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ShortDramaFilterGroup>> GetShortDramaLeaderboardFiltersAsync(
        ShortDramaLeaderboardCategory category,
        ShortDramaLeaderboardType type,
        CancellationToken cancellationToken = default
    )
    {
        (ShortDramaLeaderboardCategory, ShortDramaLeaderboardType) key = (category, type);
        lock (_filterCacheLock)
        {
            if (_filterCache.TryGetValue(key, out IReadOnlyList<ShortDramaFilterGroup>? cached))
            {
                return cached;
            }
        }

        try
        {
            IReadOnlyList<ShortDramaFilterGroup> groups =
                await _apiClient.GetShortDramaLeaderboardFiltersAsync(
                    category: category,
                    type: type,
                    cancellationToken: cancellationToken
                );

            lock (_filterCacheLock)
            {
                _filterCache[key] = groups;
            }

            return groups;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"获取短剧排行榜筛选项失败: category={category}, type={type}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<ShortDramaLeaderboardPage> GetShortDramaLeaderboardAsync(
        ShortDramaLeaderboardCategory category,
        ShortDramaLeaderboardType type,
        string? filterItemId = null,
        int offset = 0,
        string? sessionId = null,
        IEnumerable<string>? seenIds = null,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            ShortDramaLeaderboardPage page = await _apiClient.GetShortDramaLeaderboardAsync(
                category: category,
                type: type,
                filterItemId: filterItemId,
                offset: offset,
                sessionId: sessionId,
                seenIds: seenIds,
                cancellationToken: cancellationToken
            );
            return category == ShortDramaLeaderboardCategory.AiDrama
                ? page
                : AiContentFilterHelper.Filter(page, _settingsService);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(
                ex,
                $"获取短剧排行榜失败: category={category}, type={type}, filterItemId={filterItemId}, offset={offset}"
            );
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<ActorLeaderboardPage> GetActorLeaderboardAsync(
        int offset = 0,
        string? sessionId = null,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            return await _apiClient.GetActorLeaderboardAsync(
                offset: offset,
                sessionId: sessionId,
                cancellationToken: cancellationToken
            );
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"获取演职员排行榜失败: offset={offset}");
            throw;
        }
    }
}
