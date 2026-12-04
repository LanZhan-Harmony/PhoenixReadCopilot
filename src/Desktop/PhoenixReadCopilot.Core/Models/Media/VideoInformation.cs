namespace PhoenixReadCopilot.Core.Models.Media;

/// <summary>
/// 视频/短剧信息模型.
/// </summary>
public sealed class VideoInformation(
    MediaIdentifier identifier,
    double? duration = null,
    DateTime? publishTime = null,
    double? danmakuCount = null,
    double? playCount = null
)
{
    /// <summary>
    /// 基础媒体标识.
    /// </summary>
    public MediaIdentifier Identifier { get; init; } = identifier;

    /// <summary>
    /// 时长（秒）.
    /// </summary>
    public double? Duration { get; init; } = duration;

    /// <summary>
    /// 发布时间.
    /// </summary>
    public DateTime? PublishTime { get; init; } = publishTime;

    /// <summary>
    /// 弹幕数.
    /// </summary>
    public double? DanmakuCount { get; init; } = danmakuCount;

    /// <summary>
    /// 播放量.
    /// </summary>
    public double? PlayCount { get; init; } = playCount;
}
