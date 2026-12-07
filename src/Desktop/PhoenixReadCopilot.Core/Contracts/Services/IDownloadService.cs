using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Download;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 短剧、视频合集与短视频媒体下载服务契约.
/// </summary>
public interface IDownloadService
{
    /// <summary>
    /// 获取当前配置的本地下载保存根目录（不主动创建）.
    /// </summary>
    string DownloadFolderPath { get; }

    /// <summary>
    /// 计算指定作品专属下载目录路径（不主动创建）.
    /// </summary>
    string GetWorkFolderPath(MediaType mediaType, string title, string mediaId);

    /// <summary>
    /// 下载单个短剧分集、合集子视频或独立短视频，并在需要时进行 CENC 解密.
    /// </summary>
    Task<string?> DownloadSingleVideoAsync(
        DownloadWorkInfo work,
        DownloadEpisodeItem episode,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 批量下载多个短剧或合集分集并在通知中报告进度（支持取消）.
    /// </summary>
    Task BatchDownloadVideosAsync(
        DownloadWorkInfo work,
        IReadOnlyList<DownloadEpisodeItem> episodes,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 下载作品封面图.
    /// </summary>
    Task<string?> DownloadCoverAsync(
        DownloadWorkInfo work,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 下载单个分集或短视频弹幕并导出为标准 XML 文件.
    /// </summary>
    Task<string?> DownloadSingleDanmakuAsync(
        DownloadWorkInfo work,
        DownloadEpisodeItem episode,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 批量下载短剧或合集弹幕并导出为标准 XML 文件（支持取消）.
    /// </summary>
    Task BatchDownloadDanmakuAsync(
        DownloadWorkInfo work,
        IReadOnlyList<DownloadEpisodeItem> episodes,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 下载图文帖子（保存图片、article.md 与 metadata.json）.
    /// </summary>
    Task<string?> DownloadPostAsync(
        Post post,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 扫描指定媒体类型的本地已下载作品列表.
    /// </summary>
    Task<IReadOnlyList<LocalLibraryEntry>> GetDownloadedLibraryAsync(
        MediaType mediaType,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 删除指定本地已下载作品目录及其全部文件.
    /// </summary>
    Task DeleteLocalWorkAsync(string folderPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// 使用纯 C# 在独立后台线程中解密包含 CENC AES-128 加密的 MP4 视频文件.
    /// </summary>
    Task DecryptVideoAsync(
        string inputFilePath,
        string outputFilePath,
        string hexKey,
        CancellationToken cancellationToken = default
    );
}
