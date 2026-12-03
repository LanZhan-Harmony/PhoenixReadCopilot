using PhoenixReadCopilot.Core.Enums;

namespace PhoenixReadCopilot.Core.Models.Download;

/// <summary>
/// 下载作品上下文信息（适用于短剧、合集与短视频）.
/// </summary>
public sealed record DownloadWorkInfo(
    MediaType MediaType,
    string MediaId,
    string Title,
    string Author = "",
    string Description = "",
    Uri? CoverUri = null,
    int TotalEpisodeCount = 0
);

/// <summary>
/// 待下载分集或单条视频项信息.
/// </summary>
public sealed record DownloadEpisodeItem(
    int Index,
    string VideoId,
    string Title,
    long DurationMs = 0
);
