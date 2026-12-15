using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Search;

namespace PhoenixReadCopilot.Contracts.ViewModels;

/// <summary>
/// 搜索分区详情视图模型.
/// </summary>
public interface ISearchSectionDetailViewModel : INotifyPropertyChanged
{
    /// <summary>
    /// 分区类型.
    /// </summary>
    SearchSectionType SectionType { get; }

    /// <summary>
    /// 是否为空.
    /// </summary>
    bool IsEmpty { get; }

    /// <summary>
    /// 是否正在加载.
    /// </summary>
    bool IsLoading { get; }

    /// <summary>
    /// 列表项数据源（供通用列表容器绑定，使用具体集合类型以兼容 Native AOT 封送）.
    /// </summary>
    ObservableCollection<object> ItemsSource { get; }

    /// <summary>
    /// 列表更新通知.
    /// </summary>
    event EventHandler? ListUpdated;

    /// <summary>
    /// 尝试首次加载.
    /// </summary>
    Task TryFirstLoadAsync();

    /// <summary>
    /// 分页加载更多.
    /// </summary>
    Task LoadItemsAsync();

    /// <summary>
    /// 刷新命令.
    /// </summary>
    IAsyncRelayCommand RefreshCommand { get; }

    /// <summary>
    /// 初始化.
    /// </summary>
    void Initialize(string keyword, SearchPartition partition);

    /// <summary>
    /// 清理数据.
    /// </summary>
    void Clear();
}
