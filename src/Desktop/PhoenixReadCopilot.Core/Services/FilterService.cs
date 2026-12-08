using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 分类筛选服务实现，提供多维筛选维度面板与短剧检索.
/// </summary>
public sealed class FilterService(
    PhoenixReadApiClient apiClient,
    ISettingsService settingsService,
    ILogger<FilterService> logger
) : IFilterService
{
    private readonly PhoenixReadApiClient _apiClient = apiClient;
    private readonly ISettingsService _settingsService = settingsService;
    private readonly ILogger<FilterService> _logger = logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly Dictionary<DramaType, IReadOnlyList<ShortDramaFilterGroup>> _panelCache = [];

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ShortDramaFilterGroup>> GetFilterPanelAsync(
        DramaType type = DramaType.LiveDrama,
        CancellationToken cancellationToken = default
    )
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_panelCache.TryGetValue(type, out IReadOnlyList<ShortDramaFilterGroup>? cached))
            {
                return cached;
            }

            IReadOnlyList<ShortDramaFilterGroup> panel =
                await _apiClient.GetShortDramaFilterPanelAsync(type, cancellationToken);
            _panelCache[type] = panel;
            return panel;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"获取短剧筛选维度面板失败: type={type}");
            throw;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc/>
    public async Task<ShortDramaFilterPage> FilterShortDramasAsync(
        ShortDramaFilterQuery query,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(query);

        try
        {
            ShortDramaFilterPage page = await _apiClient.FilterShortDramasAsync(
                query,
                cancellationToken
            );
            return AiContentFilterHelper.Filter(page, _settingsService);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"筛选短剧失败: type={query.Type}, offset={query.Offset}");
            throw;
        }
    }
}
