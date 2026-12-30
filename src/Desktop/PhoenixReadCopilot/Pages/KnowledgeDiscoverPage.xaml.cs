using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Pages;

/// <summary>
/// 知识发现页（推荐与动态排行榜，不分男女频）.
/// </summary>
internal sealed partial class KnowledgeDiscoverPage : Page
{
    /// <summary>
    /// 视图模型.
    /// </summary>
    public NovelDiscoverPageViewModel ViewModel { get; } =
        NovelDiscoverPageViewModel.Create(BookDiscoverChannel.Knowledge);

    public KnowledgeDiscoverPage()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => _ = ViewModel.InitializeAsync();
}
