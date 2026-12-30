using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Pages;

/// <summary>
/// 小说发现页（推荐与动态排行榜）.
/// </summary>
internal sealed partial class NovelDiscoverPage : Page
{
    /// <summary>
    /// 视图模型.
    /// </summary>
    public NovelDiscoverPageViewModel ViewModel { get; } =
        Ioc.Default.GetRequiredService<NovelDiscoverPageViewModel>();

    public NovelDiscoverPage()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => _ = ViewModel.InitializeAsync();
}
