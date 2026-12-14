using CommunityToolkit.Mvvm.ComponentModel;
using PhoenixReadApi;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 播放器统一分集项视图模型（兼容短剧分集与视频合集子视频）.
/// </summary>
internal sealed partial class PlayerPartItem(
    string VideoId,
    int Number,
    string Title,
    TimeSpan Duration,
    bool IsVertical,
    Episode? Episode = null,
    ShortVideo? ShortVideo = null
) : ObservableObject
{
    public string VideoId { get; } = VideoId;

    public int Number { get; } = Number;

    public string Title { get; } = Title;

    public TimeSpan Duration { get; } = Duration;

    public bool IsVertical { get; } = IsVertical;

    public Episode? Episode { get; } = Episode;

    public ShortVideo? ShortVideo { get; } = ShortVideo;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}
