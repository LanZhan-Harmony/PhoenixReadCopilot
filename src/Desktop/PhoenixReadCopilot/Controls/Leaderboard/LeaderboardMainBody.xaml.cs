using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Leaderboard;

/// <summary>
/// 榜单页面主体容器.
/// </summary>
internal sealed partial class LeaderboardMainBody : UserControl
{
    public LeaderboardPageViewModel? ViewModel
    {
        get => (LeaderboardPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(LeaderboardPageViewModel),
        typeof(LeaderboardMainBody),
        new PropertyMetadata(null)
    );

    public LeaderboardMainBody()
    {
        InitializeComponent();
    }
}
