using PhoenixReadApi;
using PhoenixReadCopilot.Core.Models.Download;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 小说离线下载与 EPUB / TXT 导出服务契约.
/// </summary>
public interface INovelDownloadService
{
    /// <summary>
    /// 获取当前下载根目录.
    /// </summary>
    string DownloadFolderPath { get; }

    /// <summary>
    /// 获取指定小说下载目录.
    /// </summary>
    string GetNovelFolderPath(string title, string novelId);

    /// <summary>
    /// 下载单个章节为本地 JSON（同时维护 metadata.json）.
    /// </summary>
    Task<string?> DownloadSingleChapterAsync(
        NovelDetails details,
        NovelChapter chapter,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 批量节流下载多个章节为本地 JSON（跳过已下载项，支持取消）.
    /// </summary>
    Task DownloadChaptersAsync(
        NovelDetails details,
        IReadOnlyList<NovelChapter> chapters,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 下载小说封面图.
    /// </summary>
    Task<string?> DownloadCoverAsync(
        NovelDetails details,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 将指定章节（默认全本或已选章）导出为标准 EPUB 3 文件.
    /// </summary>
    Task<string?> ExportEpubAsync(
        NovelDetails details,
        IReadOnlyList<NovelChapter> chapters,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 将指定章节导出为 UTF-8 纯文本 TXT 文件.
    /// </summary>
    Task<string?> ExportTxtAsync(
        NovelDetails details,
        IReadOnlyList<NovelChapter> chapters,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 读取本地离线小说章节 JSON.
    /// </summary>
    Task<NovelChapterContent?> TryLoadLocalChapterAsync(
        LocalLibraryEntry entry,
        string chapterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 根据本地元数据构建离线 NovelDetails（供离线阅读展示目录与详情）.
    /// </summary>
    NovelDetails BuildLocalDetails(LocalLibraryEntry entry);
}
