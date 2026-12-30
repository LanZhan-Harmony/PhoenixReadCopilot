using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Pages;

/// <summary>
/// 漫画发现页（榜单与动态热门推荐分类）.
/// </summary>
internal sealed partial class ComicDiscoverPage : Page
{
    /// <summary>
    /// 视图模型.
    /// </summary>
    public ComicDiscoverPageViewModel ViewModel { get; } =
        Ioc.Default.GetRequiredService<ComicDiscoverPageViewModel>();

    public ComicDiscoverPage()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => _ = ViewModel.InitializeAsync();
}
