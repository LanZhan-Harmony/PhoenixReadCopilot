using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 分享服务实现，封装分享链接创建逻辑.
/// </summary>
public sealed class ShareService(
    PhoenixReadApiClient apiClient,
    IStatisticsService statisticsService,
    ILogger<ShareService> logger
) : IShareService
{
    private readonly PhoenixReadApiClient _apiClient = apiClient;
    private readonly IStatisticsService _statisticsService = statisticsService;
    private readonly ILogger<ShareService> _logger = logger;

    /// <inheritdoc/>
    public async Task<ShareLink> CreateShareLinkAsync(
        ShareTarget target,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(target);

        try
        {
            ShareLink link = await _apiClient.CreateShareLinkAsync(target, cancellationToken);
            await _statisticsService.RecordActionAsync(
                StatisticsActionType.Share,
                1,
                cancellationToken
            );
            return link;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"创建分享链接失败.");
            throw;
        }
    }
}
