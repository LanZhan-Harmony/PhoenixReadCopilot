using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Pages;

/// <summary>
/// 榜单页.
/// </summary>
internal sealed partial class LeaderboardPage : Page
{
    /// <summary>
    /// 视图模型.
    /// </summary>
    public LeaderboardPageViewModel ViewModel { get; } =
        Ioc.Default.GetRequiredService<LeaderboardPageViewModel>();

    public LeaderboardPage()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => _ = ViewModel.InitializeAsync();
}
