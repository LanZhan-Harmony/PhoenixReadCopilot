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
    /// <summary>
    /// AI 剧一级分类的服务端标识.
    /// </summary>
    public const string AiDramaCategoryId = "ai_playlet";

    private readonly PhoenixReadApiClient _apiClient = apiClient;
    private readonly ISettingsService _settingsService = settingsService;
    private readonly ILogger<RankService> _logger = logger;
    private readonly Lock _categoriesLock = new();
    private IReadOnlyList<ShortDramaLeaderboardCategory>? _categoriesCache;

    /// <inheritdoc/>
    public async Task<
        IReadOnlyList<ShortDramaLeaderboardCategory>
    > GetShortDramaLeaderboardCategoriesAsync(CancellationToken cancellationToken = default)
    {
        lock (_categoriesLock)
        {
            if (_categoriesCache is { Count: > 0 } cached)
            {
                return cached;
            }
        }

        try
        {
            IReadOnlyList<ShortDramaLeaderboardCategory> categories =
                await _apiClient.GetShortDramaLeaderboardCategoriesAsync(cancellationToken);

            if (categories.Count > 0)
            {
                lock (_categoriesLock)
                {
                    _categoriesCache = categories;
                }
            }

            return categories;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"获取短剧排行榜动态分类失败");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<ShortDramaLeaderboardPage> GetShortDramaLeaderboardAsync(
        string? categoryId = null,
        string? boardId = null,
        string? filterItemId = null,
        string? historyPeriodId = null,
        int offset = 0,
        string? sessionId = null,
        IEnumerable<string>? seenIds = null,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            ShortDramaLeaderboardPage page = await _apiClient.GetShortDramaLeaderboardAsync(
                categoryId: categoryId,
                boardId: boardId,
                filterItemId: filterItemId,
                historyPeriodId: historyPeriodId,
                offset: offset,
                sessionId: sessionId,
                seenIds: seenIds,
                cancellationToken: cancellationToken
            );
            return string.Equals(categoryId, AiDramaCategoryId, StringComparison.Ordinal)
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
                $"获取短剧排行榜失败: categoryId={categoryId}, boardId={boardId}, filterItemId={filterItemId}, historyPeriodId={historyPeriodId}, offset={offset}"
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
