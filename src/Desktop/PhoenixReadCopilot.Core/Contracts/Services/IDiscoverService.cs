using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 发现频道服务接口，统一封装社区、小说、漫画、听书、经典、知识等发现流.
/// </summary>
public interface IDiscoverService
{
    /// <summary>
    /// 获取“社区”发现频道的流式内容列表（图文帖子与短视频）.
    /// </summary>
    Task<DiscoverPage<CommunityDiscoverItem>> GetCommunityDiscoverPageAsync(
        string? cursor = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取“小说”发现频道的“猜你喜欢”流式内容列表.
    /// </summary>
    Task<DiscoverPage<Novel>> GetNovelDiscoverPageAsync(
        string? cursor = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取“经典”发现频道的“猜你喜欢”流式内容列表.
    /// </summary>
    Task<DiscoverPage<Novel>> GetClassicDiscoverPageAsync(
        string? cursor = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取“知识”发现频道的“猜你喜欢”流式内容列表.
    /// </summary>
    Task<DiscoverPage<Novel>> GetKnowledgeDiscoverPageAsync(
        string? cursor = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取“漫画”发现频道“热门推荐”动态分类列表.
    /// </summary>
    Task<IReadOnlyList<ComicHotCategory>> GetComicDiscoverCategoriesAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取“漫画”发现频道“热门推荐”指定分类的内容列表.
    /// </summary>
    Task<DiscoverPage<Comic>> GetComicDiscoverPageAsync(
        string? categoryId = null,
        string? cursor = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取“听书”发现频道的流式内容列表.
    /// </summary>
    Task<DiscoverPage<Audiobook>> GetAudiobookDiscoverPageAsync(
        string? cursor = null,
        CancellationToken cancellationToken = default
    );
}
