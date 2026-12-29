using PhoenixReadApi;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Core.Models.Reading;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 有声听书离线下载服务契约（按音色分目录 chapters/{toneId}/001.m4a + 001.json）.
/// </summary>
public interface IAudiobookDownloadService
{
    /// <summary>
    /// 获取下载根目录.
    /// </summary>
    string DownloadFolderPath { get; }

    /// <summary>
    /// 获取指定有声书下载目录.
    /// </summary>
    string GetAudiobookFolderPath(string title, string audiobookId);

    /// <summary>
    /// 下载单个音频章节并就地解密为明文 .m4a（若存在时间轴则一并保存 001.json 与正文快照）.
    /// </summary>
    Task<string?> DownloadSingleChapterAsync(
        AudiobookDetails details,
        AudiobookChapter chapter,
        string playbackBookId,
        int toneId,
        string toneTitle,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 批量下载多个章节（跳过已完成文件，支持 2 轮退避重试与取消清理）.
    /// </summary>
    Task DownloadChaptersAsync(
        AudiobookDetails details,
        IReadOnlyList<AudiobookChapter> chapters,
        string playbackBookId,
        int toneId,
        string toneTitle,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 下载有声书封面图.
    /// </summary>
    Task<string?> DownloadCoverAsync(
        AudiobookDetails details,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 尝试读取本地指定音色与章节的离线清单.
    /// </summary>
    Task<AudiobookChapterLocalManifest?> TryLoadLocalChapterManifestAsync(
        LocalLibraryEntry entry,
        int toneId,
        string chapterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 解析本地音频文件绝对路径.
    /// </summary>
    string ResolveLocalAudioPath(LocalLibraryEntry entry, string relativeFileName);

    /// <summary>
    /// 获取指定本地作品已下载的音色 ID 列表.
    /// </summary>
    IReadOnlyList<int> GetDownloadedToneIds(LocalLibraryEntry entry);

    /// <summary>
    /// 根据本地元数据构建离线 AudiobookDetails（可选按音色筛选章节）.
    /// </summary>
    AudiobookDetails BuildLocalDetails(LocalLibraryEntry entry, int? toneId = null);
}
