using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 发现频道服务实现，提供社区等发现频道流式数据与 AI 内容过滤.
/// </summary>
public sealed class DiscoverService(
    PhoenixReadApiClient apiClient,
    ISettingsService settingsService,
    ILogger<DiscoverService> logger
) : IDiscoverService
{
    private readonly PhoenixReadApiClient _apiClient = apiClient;
    private readonly ISettingsService _settingsService = settingsService;
    private readonly ILogger<DiscoverService> _logger = logger;
    private readonly Lock _comicCategoriesLock = new();
    private IReadOnlyList<ComicHotCategory>? _comicCategoriesCache;

    /// <inheritdoc/>
    public async Task<DiscoverPage<CommunityDiscoverItem>> GetCommunityDiscoverPageAsync(
        string? cursor = null,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            DiscoverPage<CommunityDiscoverItem> page =
                await _apiClient.GetCommunityDiscoverPageAsync(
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
            _logger.ZLogError(ex, $"获取社区发现页内容失败: cursor={cursor}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<DiscoverPage<Novel>> GetNovelDiscoverPageAsync(
        string? cursor = null,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            return await _apiClient.GetNovelDiscoverPageAsync(
                cursor: cursor,
                cancellationToken: cancellationToken
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"获取小说发现页推荐失败: cursor={cursor}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<DiscoverPage<Novel>> GetClassicDiscoverPageAsync(
        string? cursor = null,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            return await _apiClient.GetClassicDiscoverPageAsync(
                cursor: cursor,
                cancellationToken: cancellationToken
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"获取经典发现页推荐失败: cursor={cursor}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<DiscoverPage<Novel>> GetKnowledgeDiscoverPageAsync(
        string? cursor = null,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            return await _apiClient.GetKnowledgeDiscoverPageAsync(
                cursor: cursor,
                cancellationToken: cancellationToken
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"获取知识发现页推荐失败: cursor={cursor}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ComicHotCategory>> GetComicDiscoverCategoriesAsync(
        CancellationToken cancellationToken = default
    )
    {
        lock (_comicCategoriesLock)
        {
            if (_comicCategoriesCache is { Count: > 0 } cached)
            {
                return cached;
            }
        }

        try
        {
            IReadOnlyList<ComicHotCategory> categories =
                await _apiClient.GetComicDiscoverCategoriesAsync(cancellationToken);

            if (categories.Count > 0)
            {
                lock (_comicCategoriesLock)
                {
                    _comicCategoriesCache = categories;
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
            _logger.ZLogError(ex, $"获取漫画热门推荐分类失败");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<DiscoverPage<Comic>> GetComicDiscoverPageAsync(
        string? categoryId = null,
        string? cursor = null,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            return await _apiClient.GetComicDiscoverPageAsync(
                categoryId: categoryId,
                cursor: cursor,
                cancellationToken: cancellationToken
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(
                ex,
                $"获取漫画热门推荐失败: categoryId={categoryId}, cursor={cursor}"
            );
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<DiscoverPage<Audiobook>> GetAudiobookDiscoverPageAsync(
        string? cursor = null,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            return await _apiClient.GetAudiobookDiscoverPageAsync(
                cursor: cursor,
                cancellationToken: cancellationToken
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"获取听书发现页推荐失败: cursor={cursor}");
            throw;
        }
    }
}
