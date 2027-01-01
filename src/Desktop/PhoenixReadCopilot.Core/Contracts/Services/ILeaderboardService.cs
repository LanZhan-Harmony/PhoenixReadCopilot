using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 榜单服务接口，提供短剧排行榜与演职员排行榜查询.
/// </summary>
public interface ILeaderboardService
{
    /// <summary>
    /// 获取短剧排行榜动态一级分类列表（内嵌各自支持的二级榜单、筛选面板与历史期数）.
    /// </summary>
    /// <param name="cancellationToken">取消请求的令牌.</param>
    /// <returns>短剧排行榜一级分类列表.</returns>
    Task<IReadOnlyList<ShortDramaLeaderboardCategory>> GetShortDramaLeaderboardCategoriesAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取短剧排行榜的一页数据.
    /// </summary>
    /// <param name="categoryId">一级分类 ID（空或 null 默认为 "all"）.</param>
    /// <param name="boardId">二级榜单 ID（空或 null 默认为当前分类首个榜单）.</param>
    /// <param name="filterItemId">可选的三级互斥筛选选项 ID；为空或 null 表示不筛选.</param>
    /// <param name="historyPeriodId">可选的历史期数 ID；为空或 null 表示默认最新期.</param>
    /// <param name="offset">分页偏移量，首次请求传 0，后续传上一页的 NextOffset.</param>
    /// <param name="sessionId">跨页会话 ID，首次请求可传 null，后续传上一页返回的值.</param>
    /// <param name="seenIds">已展示过的剧集 ID 集合，用于服务端跳过去重.</param>
    /// <param name="cancellationToken">取消请求的令牌.</param>
    /// <returns>短剧排行榜分页结果.</returns>
    Task<ShortDramaLeaderboardPage> GetShortDramaLeaderboardAsync(
        string? categoryId = null,
        string? boardId = null,
        string? filterItemId = null,
        string? historyPeriodId = null,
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

    /// <summary>
    /// 获取小说排行榜动态一级分类列表及每个分类下支持的二级榜单列表.
    /// </summary>
    /// <param name="cancellationToken">取消请求的令牌.</param>
    /// <returns>小说排行榜一级分类列表.</returns>
    Task<IReadOnlyList<NovelLeaderboardCategory>> GetNovelLeaderboardCategoriesAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取小说排行榜数据（支持动态分类、榜单 ID、男女频筛选及“换一换”）.
    /// </summary>
    /// <param name="categoryId">一级顶部分类 ID（null、空或 "0" 表示“全部”）. </param>
    /// <param name="boardId">二级榜单 ID（null 或空默认为当前分类首个榜单）.</param>
    /// <param name="audience">可选男生/女生筛选（Male、Female 或 null）.</param>
    /// <param name="sessionId">上一页返回的会话标识；传入时触发“换一换”.</param>
    /// <param name="cancellationToken">取消请求的令牌.</param>
    /// <returns>小说排行榜页面结果.</returns>
    Task<NovelLeaderboardPage> GetNovelLeaderboardAsync(
        string? categoryId = null,
        string? boardId = null,
        AudienceChannel? audience = null,
        string? sessionId = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取经典排行榜动态一级分类列表及每个分类下支持的二级榜单列表.
    /// </summary>
    Task<IReadOnlyList<NovelLeaderboardCategory>> GetClassicLeaderboardCategoriesAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取经典排行榜数据（不分男女频，支持“换一换”）.
    /// </summary>
    Task<NovelLeaderboardPage> GetClassicLeaderboardAsync(
        string? categoryId = null,
        string? boardId = null,
        string? sessionId = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取知识排行榜动态一级分类列表及每个分类下支持的二级榜单列表.
    /// </summary>
    Task<IReadOnlyList<NovelLeaderboardCategory>> GetKnowledgeLeaderboardCategoriesAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取知识排行榜数据（不分男女频，支持“换一换”）.
    /// </summary>
    Task<NovelLeaderboardPage> GetKnowledgeLeaderboardAsync(
        string? categoryId = null,
        string? boardId = null,
        string? sessionId = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取漫画排行榜数据（推荐榜、男生榜、女生榜，固定 Top 30）.
    /// </summary>
    Task<IReadOnlyList<Comic>> GetComicLeaderboardAsync(
        ComicLeaderboardType type = ComicLeaderboardType.Recommend,
        CancellationToken cancellationToken = default
    );
}
