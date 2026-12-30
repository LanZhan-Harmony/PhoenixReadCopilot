using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 小说详情、推荐、改编与章节正文缓存/预加载服务契约.
/// </summary>
public interface INovelService
{
    /// <summary>
    /// 获取小说完整详情与章节目录.
    /// </summary>
    Task<NovelDetails> GetNovelDetailsAsync(
        string novelId,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取同作者其他小说（支持分页）.
    /// </summary>
    Task<NovelPage> GetSameAuthorNovelsAsync(
        string novelId,
        int offset = 0,
        int count = 31,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取同出品方 / 版权方其他小说（支持分页）.
    /// </summary>
    Task<NovelPage> GetSameCopyrightOwnerNovelsAsync(
        string novelId,
        int offset = 0,
        int count = 31,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取“还在读”相关推荐小说.
    /// </summary>
    Task<IReadOnlyList<Novel>> GetRelatedNovelsAsync(
        string novelId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取改编作品列表（短剧或有声听书）.
    /// </summary>
    Task<IReadOnlyList<NovelAdaptationItem>> GetAdaptationsAsync(
        string novelId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 尝试从内存缓存同步读取章节正文.
    /// </summary>
    NovelChapterContent? TryGetCachedChapterContent(string novelId, string chapterId);

    /// <summary>
    /// 获取单个章节正文（内存 LRU → 磁盘缓存 → 在线解密接口）.
    /// </summary>
    Task<NovelChapterContent> GetChapterContentAsync(
        string novelId,
        string chapterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 节流批量预加载后续章节（自动跳过已缓存项，单批最多 10 章，避免触发服务端静默截断）.
    /// </summary>
    Task PrefetchChaptersAsync(
        string novelId,
        IEnumerable<string> chapterIds,
        CancellationToken cancellationToken = default
    );
}
