using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.Components;
using PhoenixReadCopilot.ViewModels.View;
using PhoenixReadCopilot.Windows;

namespace PhoenixReadCopilot.Controls.Comic;

/// <summary>
/// 漫画详情分区控件.
/// </summary>
internal sealed partial class ComicInfoSection : UserControl
{
    private readonly SearchBoxViewModel _searchBoxViewModel =
        Ioc.Default.GetRequiredService<SearchBoxViewModel>();

    public ComicInfoSectionViewModel? ViewModel
    {
        get => (ComicInfoSectionViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(ComicInfoSectionViewModel),
        typeof(ComicInfoSection),
        new PropertyMetadata(null)
    );

    public ComicInfoSection()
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
