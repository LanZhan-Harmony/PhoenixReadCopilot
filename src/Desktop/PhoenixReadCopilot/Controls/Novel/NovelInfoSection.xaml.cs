using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.Components;
using PhoenixReadCopilot.ViewModels.View;
using PhoenixReadCopilot.Windows;

namespace PhoenixReadCopilot.Controls.Novel;

/// <summary>
/// 小说详情分区控件（封面、标题、作者、简介与收藏按钮）.
/// </summary>
internal sealed partial class NovelInfoSection : UserControl
{
    private readonly SearchBoxViewModel _searchBoxViewModel =
        Ioc.Default.GetRequiredService<SearchBoxViewModel>();

    public NovelInfoSectionViewModel? ViewModel
    {
        get => (NovelInfoSectionViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(NovelInfoSectionViewModel),
        typeof(NovelInfoSection),
        new PropertyMetadata(null)
    );

    public NovelInfoSection()
    {
        InitializeComponent();
    }

    private void OnCoverClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel?.CoverUri is { } coverUri)
        {
            new GalleryWindow(coverUri, [coverUri]).Activate();
        }
    }

    private void OnTagButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: string data })
        {
            _searchBoxViewModel.Search(data);
        }
    }
}
