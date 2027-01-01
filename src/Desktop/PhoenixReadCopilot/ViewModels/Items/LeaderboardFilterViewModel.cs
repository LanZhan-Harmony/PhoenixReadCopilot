using CommunityToolkit.Mvvm.ComponentModel;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 排行榜三级互斥筛选选项视图模型.
/// </summary>
internal sealed partial class LeaderboardFilterItemViewModel(string name, string value)
    : ObservableObject
{
    /// <summary>
    /// 选项显示名称.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// 选项标识（空字符串表示总榜/不筛选）.
    /// </summary>
    public string Value { get; } = value;

    /// <summary>
    /// 当前是否选中.
    /// </summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>
/// 排行榜三级互斥筛选分组视图模型.
/// </summary>
internal sealed class LeaderboardFilterGroupViewModel(
    string name,
    IReadOnlyList<LeaderboardFilterItemViewModel> items
)
{
    /// <summary>
    /// 分组标题.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// 分组下的筛选选项集合.
    /// </summary>
    public IReadOnlyList<LeaderboardFilterItemViewModel> Items { get; } = items;
}
