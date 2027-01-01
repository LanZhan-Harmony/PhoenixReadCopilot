using System.ComponentModel;

namespace PhoenixReadCopilot.Contracts.ViewModels;

/// <summary>
/// 榜单区块项视图模型.
/// </summary>
public interface ILeaderboardSectionItemViewModel : INotifyPropertyChanged
{
    /// <summary>
    /// 区块标题.
    /// </summary>
    string Title { get; }
}
