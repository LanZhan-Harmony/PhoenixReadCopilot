using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Pin;
using PhoenixReadCopilot.Pages;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 演员排行榜项视图模型.
/// </summary>
internal sealed partial class ActorLeaderboardItemViewModel : ViewModelBase
{
    /// <summary>
    /// 演员榜单数据实体.
    /// </summary>
    public ActorLeaderboardItem Data { get; }

    /// <summary>
    /// 演员标识 ID.
    /// </summary>
    public string ActorId { get; }

    /// <summary>
    /// 关联的用户 ID（用于跳转用户空间）.
    /// </summary>
    public string UserId { get; }

    /// <summary>
    /// 去重唯一键（优先使用 <see cref="ActorId"/>，缺失时回退至 <see cref="UserId"/>）.
    /// </summary>
    public string DeduplicationKey => !string.IsNullOrEmpty(ActorId) ? ActorId : UserId;

    /// <summary>
    /// 演员姓名.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// 演员头像 Uri.
    /// </summary>
    public Uri? AvatarUri { get; }

    /// <summary>
    /// 人气热度文案 (如 "700万人气").
    /// </summary>
    public string Popularity { get; }

    /// <summary>
    /// 代表作品名称.
    /// </summary>
    public string RepresentativeWork { get; }

    /// <summary>
    /// 代表作品格式化文案 (带书名号).
    /// </summary>
    public string RepresentativeWorkDisplay =>
        !string.IsNullOrWhiteSpace(RepresentativeWork)
            ? (
                RepresentativeWork.StartsWith('《')
                    ? RepresentativeWork
                    : $"《{RepresentativeWork}》"
            )
            : string.Empty;

    /// <summary>
    /// 副标题标签列表 (如 ["10部作品", "双周追剧200万人"]).
    /// </summary>
    public List<string> Subtitles { get; }

    /// <summary>
    /// 副标题拼接文本.
    /// </summary>
    public string SubtitlesText =>
        Subtitles is { Count: > 0 } ? string.Join(" • ", Subtitles) : string.Empty;

    /// <summary>
    /// 排名变化类型 (0: 维持不变, 1: 上升, 2: 下降).
    /// </summary>
    public int RankChangeType { get; }

    /// <summary>
    /// 排名变化数值.
    /// </summary>
    public int RankChangeValue { get; }

    /// <summary>
    /// 是否排名上升.
    /// </summary>
    public bool IsRankUp => RankChangeType == 1 && RankChangeValue > 0;

    /// <summary>
    /// 是否排名下降.
    /// </summary>
    public bool IsRankDown => RankChangeType == 2 && RankChangeValue > 0;

    /// <summary>
    /// 是否排名持平或无变化.
    /// </summary>
    public bool IsRankSame => !IsRankUp && !IsRankDown;

    /// <summary>
    /// 排名变化数值文本.
    /// </summary>
    public string RankChangeValueText =>
        RankChangeValue > 0 ? RankChangeValue.ToString() : string.Empty;

    /// <summary>
    /// 榜单排名.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTopRank))]
    public partial int Position { get; set; }

    /// <summary>
    /// 是否为前三名.
    /// </summary>
    public bool IsTopRank => Position is >= 1 and <= 3;

    /// <param name="data">演员排行榜条目原始数据.</param>
    public ActorLeaderboardItemViewModel(ActorLeaderboardItem data)
    {
        Data = data;
        ActorId = data.ActorId;
        UserId = data.UserId;
        Name = data.Name;
        Position = data.Position;

        if (
            !string.IsNullOrEmpty(data.AvatarUrl)
            && Uri.TryCreate(data.AvatarUrl, UriKind.Absolute, out Uri? avatarUri)
        )
        {
            AvatarUri = avatarUri;
        }

        Popularity = data.Popularity;
        RepresentativeWork = data.RepresentativeWork;
        Subtitles = data.Subtitles.ToList() ?? [];
        RankChangeType = data.RankChangeType;
        RankChangeValue = data.RankChangeValue;
    }

    [RelayCommand]
    private void ShowUserSpace()
    {
        ItemServices.Navigation.NavigateToOver(typeof(UserSpacePage), Data);
    }

    [RelayCommand]
    private void Pin()
    {
        string coverUri = AvatarUri?.ToString() ?? string.Empty;
        string pinId = !string.IsNullOrEmpty(UserId) ? UserId : ActorId;
        PinItem pinItem = new(pinId, Name, coverUri, PinType.User);
        ItemServices.Pinner.AddItem(pinItem);
    }
}
