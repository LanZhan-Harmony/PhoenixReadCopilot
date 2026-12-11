using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhoenixReadCopilot.Strings;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 支持在个人空间进行多选与删除管理的卡片项基类.
/// </summary>
internal abstract partial class UserSpaceManageableItemViewModel : ViewModelBase
{
    /// <summary>
    /// 当前是否处于批量选择模式.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCheckBox))]
    public partial bool IsSelectionMode { get; set; }

    /// <summary>
    /// 鼠标是否正悬停在当前卡片上.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCheckBox))]
    public partial bool IsPointerOver { get; set; }

    /// <summary>
    /// 当前项是否被选中.
    /// </summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>
    /// 上次观看时间文本（仅历史记录视图赋值，非空时替代底部标签/作者展示）.
    /// </summary>
    public string? LastWatchedText { get; init; }

    /// <summary>
    /// 是否处于历史记录展示模式.
    /// </summary>
    public bool IsHistoryItem => !string.IsNullOrEmpty(LastWatchedText);

    /// <summary>
    /// 当前卡片是否允许删除/管理（仅本人主页且处于可管理板块时为 true）.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCheckBox))]
    public partial bool CanManage { get; set; }

    /// <summary>
    /// 是否显示左上角多选框（允许管理且处于悬停或批量选择模式）.
    /// </summary>
    public bool ShowCheckBox => CanManage && (IsSelectionMode || IsPointerOver);

    /// <summary>
    /// 右键菜单是否显示“添加到稍后再看”（在稍后再看板块自身中隐藏）.
    /// </summary>
    [ObservableProperty]
    public partial bool CanAddToViewLater { get; set; } = true;

    /// <summary>
    /// 右键菜单删除项文案（如“从历史记录删除”、“取消收藏”等）.
    /// </summary>
    [ObservableProperty]
    public partial string DeleteMenuText { get; set; } = Resources.Delete;

    /// <summary>
    /// 选中状态变化回调.
    /// </summary>
    public Action<UserSpaceManageableItemViewModel>? SelectionChangedCallback { get; set; }

    /// <summary>
    /// 请求删除当前项的回调.
    /// </summary>
    public Func<UserSpaceManageableItemViewModel, Task>? DeleteRequestedCallback { get; set; }

    partial void OnIsSelectedChanged(bool value) => SelectionChangedCallback?.Invoke(this);

    /// <summary>
    /// 若处于批量选择模式则切换选中状态并返回 true.
    /// </summary>
    protected bool TryToggleSelection()
    {
        if (!IsSelectionMode)
        {
            return false;
        }

        IsSelected = !IsSelected;
        return true;
    }

    [RelayCommand]
    private async Task DeleteItemAsync()
    {
        if (DeleteRequestedCallback is not null)
        {
            await DeleteRequestedCallback(this);
        }
    }
}
