using CommunityToolkit.Mvvm.ComponentModel;
using PhoenixReadApi;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 短剧筛选维度视图模型.
/// </summary>
internal sealed partial class ShortDramaFilterGroupViewModel : ViewModelBase
{
    private readonly Action? _reloadAction;

    /// <summary>
    /// 筛选维度原始数据实体.
    /// </summary>
    public ShortDramaFilterGroup Data { get; }

    [ObservableProperty]
    public partial List<ShortDramaFilterItem>? Items { get; set; }

    [ObservableProperty]
    public partial ShortDramaFilterItem? SelectedItem { get; set; }

    /// <summary>
    /// 维度标识键.
    /// </summary>
    public string Key => Data.Key;

    /// <summary>
    /// 维度显示名称.
    /// </summary>
    public string Name { get; }

    public ShortDramaFilterGroupViewModel(
        ShortDramaFilterGroup group,
        string displayName,
        IReadOnlyList<ShortDramaFilterItem> items,
        Action? reloadAction
    )
    {
        Data = group;
        Name = displayName;
        Items = [.. items];
        SelectedItem = Items.FirstOrDefault();
        _reloadAction = reloadAction;
    }

    partial void OnSelectedItemChanged(ShortDramaFilterItem? value)
    {
        _reloadAction?.Invoke();
    }

    public void SelectItem(ShortDramaFilterItem item)
    {
        if (item is null || item == SelectedItem)
        {
            return;
        }

        SelectedItem = item;
    }
}
