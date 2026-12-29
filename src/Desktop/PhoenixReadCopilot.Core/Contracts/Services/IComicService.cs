using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 漫画详情、缩略图、话次内容与解密图片缓存/预加载服务契约.
/// </summary>
public interface IComicService
{
    /// <summary>
    /// 获取漫画完整详情与话次目录.
    /// </summary>
    Task<ComicDetails> GetComicDetailsAsync(
        string comicId,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 批量获取并缓存漫画各话次缩略图 URL（每批最多 100 话）.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> GetChapterThumbnailsAsync(
        IReadOnlyList<ComicChapter> chapters,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 尝试从内存 LRU 缓存同步读取话次图片列表.
    /// </summary>
    ComicChapterContent? TryGetCachedChapterContent(string comicId, string chapterId);

    /// <summary>
    /// 获取单个话次内容元数据（内存 LRU → 在线接口；密钥不落盘）.
    /// </summary>
    Task<ComicChapterContent> GetChapterContentAsync(
        string comicId,
        string chapterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 节流批量预加载后续话次元数据（单批最多 10 话，避免服务端静默截断）.
    /// </summary>
    Task PrefetchChaptersAsync(
        string comicId,
        IEnumerable<string> chapterIds,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取解密后的漫画图片字节（内存 LRU → 解密磁盘缓存 → 在线下载解密，并发去重）.
    /// </summary>
    Task<byte[]> GetImageBytesAsync(
        ComicChapterContent chapter,
        ComicImage image,
        bool isThumbnail = false,
        CancellationToken cancellationToken = default
    );
}
