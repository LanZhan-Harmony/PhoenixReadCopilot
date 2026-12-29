using PhoenixReadApi;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Core.Models.Reading;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 漫画离线下载（解密图片目录）与 CBZ 导出服务契约.
/// </summary>
public interface IComicDownloadService
{
    /// <summary>
    /// 获取当前下载根目录.
    /// </summary>
    string DownloadFolderPath { get; }

    /// <summary>
    /// 获取指定漫画下载目录.
    /// </summary>
    string GetComicFolderPath(string title, string comicId);

    /// <summary>
    /// 下载单个话次到本地目录（chapters/001/001.jpg + chapter.json）.
    /// </summary>
    Task<string?> DownloadSingleChapterAsync(
        ComicDetails details,
        ComicChapter chapter,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 批量下载多个话次到本地目录（跳过已完成图片，支持 2 轮退避重试与取消）.
    /// </summary>
    Task DownloadChaptersAsync(
        ComicDetails details,
        IReadOnlyList<ComicChapter> chapters,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 下载漫画封面图.
    /// </summary>
    Task<string?> DownloadCoverAsync(
        ComicDetails details,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 将指定话次导出为标准 CBZ 归档（有序图片 + ComicInfo.xml）.
    /// </summary>
    Task<string?> ExportCbzAsync(
        ComicDetails details,
        IReadOnlyList<ComicChapter> chapters,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 读取本地离线话次清单（chapters/001/chapter.json）.
    /// </summary>
    Task<ComicChapterLocalManifest?> TryLoadLocalChapterManifestAsync(
        LocalLibraryEntry entry,
        string chapterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 解析本地离线图片绝对路径.
    /// </summary>
    string ResolveLocalImagePath(LocalLibraryEntry entry, int chapterNumber, string fileName);

    /// <summary>
    /// 根据本地元数据构建离线 ComicDetails.
    /// </summary>
    ComicDetails BuildLocalDetails(LocalLibraryEntry entry);
}
