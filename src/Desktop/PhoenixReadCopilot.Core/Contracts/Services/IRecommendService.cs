using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 推荐服务接口，提供首页信息流推荐与新剧推荐.
/// </summary>
public interface IRecommendService
{
    /// <summary>
    /// 获取“找剧”（综合）发现频道的流式内容列表.
    /// </summary>
    Task<DiscoverPage<ComprehensiveDiscoverItem>> GetComprehensiveDiscoverPageAsync(
        DramaType? type = null,
        string? cursor = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取“真人剧”发现频道的流式内容列表.
    /// </summary>
    Task<DiscoverPage<Drama>> GetLiveDramaDiscoverPageAsync(
        IEnumerable<string>? filterItemIds = null,
        string? cursor = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取新剧专属推荐的一页数据.
    /// </summary>
    Task<NewDramaRecommendationPage> GetNewDramaRecommendationsAsync(
        int offset = 0,
        string? sessionId = null,
        CancellationToken cancellationToken = default
    );
}
