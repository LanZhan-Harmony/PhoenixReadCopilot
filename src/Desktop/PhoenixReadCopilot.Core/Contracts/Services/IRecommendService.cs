using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 推荐服务接口，提供首页信息流推荐与新剧推荐.
/// </summary>
public interface IRecommendService
{
    /// <summary>
    /// 获取首页指定频道的发现页内容列表及流式翻页游标.
    /// </summary>
    Task<DiscoverPage> GetDiscoverPageAsync(
        DiscoverChannel channel = DiscoverChannel.Recommend,
        string? cursor = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取个性化信息流推荐短剧的一页数据.
    /// </summary>
    Task<RecommendationPage> GetRecommendationsAsync(
        RecommendationGenre genre = RecommendationGenre.ShortDrama,
        int offset = 0,
        string? sessionId = null,
        IEnumerable<string>? seen = null,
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
