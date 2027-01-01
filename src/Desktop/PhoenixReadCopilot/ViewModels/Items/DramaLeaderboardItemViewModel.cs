using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Strings;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 排行榜短剧条目视图模型.
/// </summary>
internal sealed partial class DramaLeaderboardItemViewModel(
    Drama drama,
    int rank,
    VideoCardStyle style = VideoCardStyle.Rank
) : DramaItemViewModel(drama, style)
{
    /// <summary>
    /// 排行榜名次.
    /// </summary>
    public int Rank { get; } = rank;

    /// <summary>
    /// 排名文案 (如 TOP 1).
    /// </summary>
    public string? RankText => Rank > 0 ? $"TOP {Rank}" : null;

    /// <summary>
    /// 是否为前三名.
    /// </summary>
    public bool IsTopRank => Rank is >= 1 and <= 3;

    /// <summary>
    /// 未上线剧集角标文案（预告 / 待上线）.
    /// </summary>
    public string UpcomingStatusText => HasTrailers ? Resources.Trailer : Resources.Upcoming;

    /// <summary>
    /// 标题最大行数（未上线卡片需为预约按钮留出空间）.
    /// </summary>
    public int TitleMaxLines => IsUpcoming ? 1 : 2;
}
