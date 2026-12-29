using CommunityToolkit.Mvvm.ComponentModel;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Helpers;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 图文详情页关联短剧卡片视图模型（区分待播预约与已上线播放）.
/// </summary>
internal sealed partial class ArticleRelatedDramaItemViewModel : ObservableObject
{
    public ArticleRelatedDramaItemViewModel(Drama drama, bool isReserved = false)
    {
        Drama = drama;
        Title = drama.Title;
        CoverUri = UriHelper.TryCreateAbsolute(drama.CoverUrl);
        CanReserve =
            drama.Status == ReleaseStatus.Upcoming
            || drama is { EpisodeCount: 0, Status: ReleaseStatus.Unknown };
        CanPlay = !CanReserve;
        IsReserved = isReserved;
    }

    /// <summary>
    /// 原始短剧数据.
    /// </summary>
    public Drama Drama { get; }

    /// <summary>
    /// 短剧标题.
    /// </summary>
    public string Title { get; }

    /// <summary>
    /// 短剧封面地址.
    /// </summary>
    public Uri? CoverUri { get; }

    /// <summary>
    /// 是否为待播可预约短剧.
    /// </summary>
    public bool CanReserve { get; }

    /// <summary>
    /// 是否为已上线可播放短剧.
    /// </summary>
    public bool CanPlay { get; }

    /// <summary>
    /// 是否已预约.
    /// </summary>
    [ObservableProperty]
    public partial bool IsReserved { get; set; }

    /// <summary>
    /// 是否正在提交预约变更.
    /// </summary>
    [ObservableProperty]
    public partial bool IsReserving { get; set; }
}
