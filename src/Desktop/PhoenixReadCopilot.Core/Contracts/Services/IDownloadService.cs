using PhoenixReadApi;
using PhoenixReadCopilot.Core.Models.Player;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 短剧与短视频媒体下载服务契约.
/// </summary>
public interface IDownloadService
{
    /// <summary>
    /// 获取当前配置的本地下载保存目录.
    /// </summary>
    string DownloadFolderPath { get; }

    /// <summary>
    /// 获取并确保指定作品专属下载目录存在.
    /// </summary>
    string GetDramaFolderPath(string dramaTitle);

    /// <summary>
    /// 下载单个短剧分集视频，并在需要时进行纯 C# CENC 解密.
    /// </summary>
    Task<string?> DownloadSingleEpisodeAsync(
        string dramaId,
        string videoId,
        int episodeNumber,
        string episodeTitle,
        string dramaTitle,
        PlayerFormatInformation? preferFormat = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 下载单个短视频或视频合集子视频.
    /// </summary>
    Task<string?> DownloadShortVideoAsync(
        string videoId,
        int index,
        string title,
        string folderTitle,
        PlayerFormatInformation? preferFormat = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 批量下载多个短剧分集并在通知中报告进度.
    /// </summary>
    Task BatchDownloadEpisodesAsync(
        string dramaId,
        string dramaTitle,
        IReadOnlyList<Episode> episodes,
        PlayerFormatInformation? preferFormat = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 下载封面图.
    /// </summary>
    Task<string?> DownloadCoverAsync(
        string coverUrl,
        string dramaTitle,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 下载短剧分集弹幕并导出为标准 XML 文件.
    /// </summary>
    Task<string?> DownloadDanmakuAsync(
        string dramaId,
        string videoId,
        int episodeNumber,
        string dramaTitle,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 下载短视频或合集子视频弹幕并导出为标准 XML 文件.
    /// </summary>
    Task<string?> DownloadShortVideoDanmakuAsync(
        string videoId,
        int index,
        string folderTitle,
        CancellationToken cancellationToken = default
    );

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
