using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 上新日历服务实现，提供按日排期查询与短剧发现.
/// </summary>
public sealed class CalendarService(
    PhoenixReadApiClient apiClient,
    ISettingsService settingsService,
    ILogger<CalendarService> logger
) : ICalendarService
{
    private readonly PhoenixReadApiClient _apiClient = apiClient;
    private readonly ISettingsService _settingsService = settingsService;
    private readonly ILogger<CalendarService> _logger = logger;

    /// <inheritdoc/>
    public async Task<DailyReleasePage> GetDailyReleasesAsync(
        DateOnly? targetDate = null,
        int offset = 0,
        string? sessionId = null,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            DramaType? dramaType = _settingsService.Settings.HideAiGeneratedContent
                ? DramaType.LiveDrama
                : null;
            DailyReleasePage page = await _apiClient.GetDailyReleasesAsync(
                targetDate: targetDate,
                offset: offset,
                sessionId: sessionId,
                type: dramaType,
                cancellationToken: cancellationToken
            );
            return AiContentFilterHelper.Filter(page, _settingsService);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(
                ex,
                $"获取短剧上新日历失败: targetDate={targetDate}, offset={offset}"
            );
            throw;
        }
    }
}
