using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 榜单服务接口，提供短剧排行榜与演职员排行榜查询.
/// </summary>
public interface IRankService
{
    /// <summary>
    /// 获取指定短剧排行榜分类与榜单类型下可用的互斥筛选分组.
    /// </summary>
    /// <param name="category">一级顶层分类.</param>
    /// <param name="type">二级排行榜类型.</param>
    /// <param name="cancellationToken">取消请求的令牌.</param>
    /// <returns>筛选分组列表；无筛选面板时返回空列表.</returns>
    Task<IReadOnlyList<ShortDramaFilterGroup>> GetShortDramaLeaderboardFiltersAsync(
        ShortDramaLeaderboardCategory category,
        ShortDramaLeaderboardType type,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取短剧排行榜的一页数据.
    /// </summary>
    /// <param name="category">一级顶层分类.</param>
    /// <param name="type">二级排行榜类型.</param>
    /// <param name="filterItemId">可选的三级互斥筛选选项 ID；为空或 null 表示总榜.</param>
    /// <param name="offset">分页偏移量，首次请求传 0，后续传上一页的 NextOffset.</param>
    /// <param name="sessionId">跨页会话 ID，首次请求可传 null，后续传上一页返回的值.</param>
    /// <param name="seenIds">已展示过的剧集 ID 集合，用于服务端跳过去重.</param>
    /// <param name="cancellationToken">取消请求的令牌.</param>
    /// <returns>短剧排行榜分页结果.</returns>
    Task<ShortDramaLeaderboardPage> GetShortDramaLeaderboardAsync(
        ShortDramaLeaderboardCategory category,
        ShortDramaLeaderboardType type,
        string? filterItemId = null,
        int offset = 0,
        string? sessionId = null,
        IEnumerable<string>? seenIds = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取演职员排行榜的一页数据.
    /// </summary>
    /// <param name="offset">分页偏移量，首次请求传 0，后续传上一页的 NextOffset.</param>
    /// <param name="sessionId">跨页会话 ID，首次请求可传 null，后续传上一页返回的值.</param>
    /// <param name="cancellationToken">取消请求的令牌.</param>
    /// <returns>演职员排行榜分页结果.</returns>
    Task<ActorLeaderboardPage> GetActorLeaderboardAsync(
        int offset = 0,
        string? sessionId = null,
        CancellationToken cancellationToken = default
    );
}
