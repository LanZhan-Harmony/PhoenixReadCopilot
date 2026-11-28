using PhoenixReadApi;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 播放器统一分集项模型（兼容短剧分集与视频合集子视频）.
/// </summary>
internal sealed record PlayerPartItem(
    string VideoId,
    int Number,
    string Title,
    TimeSpan Duration,
    bool IsVertical,
    Episode? Episode = null,
    ShortVideo? ShortVideo = null
);
