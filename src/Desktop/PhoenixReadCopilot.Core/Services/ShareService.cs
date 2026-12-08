using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 分享服务实现，封装分享链接创建逻辑.
/// </summary>
public sealed class ShareService(PhoenixReadApiClient apiClient, ILogger<ShareService> logger)
    : IShareService
{
    private readonly PhoenixReadApiClient _apiClient = apiClient;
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
            return await _apiClient.CreateShareLinkAsync(target, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"创建分享链接失败.");
            throw;
        }
    }
}
