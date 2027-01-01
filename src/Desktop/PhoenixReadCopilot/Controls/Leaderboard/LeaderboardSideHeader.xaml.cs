using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Leaderboard;

/// <summary>
/// 流榜单页面侧边栏头部.
/// </summary>
internal sealed partial class LeaderboardSideHeader : UserControl
{
    public LeaderboardPageViewModel? ViewModel
    {
        get => (LeaderboardPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(LeaderboardPageViewModel),
        typeof(LeaderboardSideHeader),
        new PropertyMetadata(null)
    );

    public LeaderboardSideHeader()
    {
        InitializeComponent();
    }
}
