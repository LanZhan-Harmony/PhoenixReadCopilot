using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 推荐服务实现，提供首页推荐流与新剧推荐.
/// </summary>
public sealed class RecommendService(
    PhoenixReadApiClient apiClient,
    ISettingsService settingsService,
    ILogger<RecommendService> logger
) : IRecommendService
{
    private readonly PhoenixReadApiClient _apiClient = apiClient;
    private readonly ISettingsService _settingsService = settingsService;
    private readonly ILogger<RecommendService> _logger = logger;

    /// <inheritdoc/>
    public async Task<DiscoverPage<ComprehensiveDiscoverItem>> GetComprehensiveDiscoverPageAsync(
        DramaType? type = null,
        string? cursor = null,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            DiscoverPage<ComprehensiveDiscoverItem> page =
                await _apiClient.GetComprehensiveDiscoverPageAsync(
                    type: type,
                    cursor: cursor,
                    cancellationToken: cancellationToken
                );
            return AiContentFilterHelper.Filter(
                page,
                AiContentFilterHelper.IsAllowed,
                _settingsService
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"获取综合发现页推荐失败: type={type}, cursor={cursor}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<DiscoverPage<Drama>> GetLiveDramaDiscoverPageAsync(
        IEnumerable<string>? filterItemIds = null,
        string? cursor = null,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            DiscoverPage<Drama> page = await _apiClient.GetLiveDramaDiscoverPageAsync(
                filterItemIds: filterItemIds,
                cursor: cursor,
                cancellationToken: cancellationToken
            );
            return AiContentFilterHelper.Filter(
                page,
                AiContentFilterHelper.IsAllowed,
                _settingsService
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"获取真人剧发现页推荐失败: cursor={cursor}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<NewDramaRecommendationPage> GetNewDramaRecommendationsAsync(
        int offset = 0,
        string? sessionId = null,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            NewDramaRecommendationPage page = await _apiClient.GetNewDramaRecommendationsAsync(
                offset: offset,
                sessionId: sessionId,
                cancellationToken: cancellationToken
            );

            if (_settingsService.Settings.HideAiGeneratedContent && page.Items.Count > 0)
            {
                List<string> ids =
                [
                    .. page
                        .Items.Select(d => d.Id)
                        .Where(id => !string.IsNullOrWhiteSpace(id))
                        .Distinct(StringComparer.Ordinal),
                ];

                if (ids.Count > 0)
                {
                    try
                    {
                        IReadOnlyList<DramaDetails> details =
                            await _apiClient.GetBatchDramaDetailsAsync(ids, cancellationToken);
                        HashSet<string> aiDramaIds = [with(StringComparer.OrdinalIgnoreCase)];
                        foreach (DramaDetails detail in details)
                        {
                            if (
                                detail.Drama.IsAiGenerated
                                && !string.IsNullOrWhiteSpace(detail.Drama.Id)
                            )
                            {
                                aiDramaIds.Add(detail.Drama.Id);
                            }
                        }

                        if (aiDramaIds.Count > 0)
                        {
                            page = new NewDramaRecommendationPage
                            {
                                Items =
                                [
                                    .. page.Items.Where(d =>
                                        !d.IsAiGenerated && !aiDramaIds.Contains(d.Id)
                                    ),
                                ],
                                HasMore = page.HasMore,
                                NextOffset = page.NextOffset,
                                SessionId = page.SessionId,
                            };
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.ZLogWarning(ex, $"批量校验新剧 AI 属性失败，回退基础过滤.");
                    }
                }
            }

            return AiContentFilterHelper.Filter(page, _settingsService);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"获取新剧推荐失败: offset={offset}");
            throw;
        }
    }
}
