using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Core.Models.Appearance;
using PhoenixReadCopilot.ViewModels.Components;
using PhoenixReadCopilot.ViewModels.Items;
using PhoenixReadCopilot.ViewModels.View;
using PhoenixReadCopilot.Windows;

namespace PhoenixReadCopilot.Controls.Player;

/// <summary>
/// 视频信息区域.
/// </summary>
internal sealed partial class VideoInfoSection : UserControl
{
    private readonly SearchBoxViewModel _searchBoxViewModel =
        Ioc.Default.GetRequiredService<SearchBoxViewModel>();

    public VideoPlayerPageViewModel? ViewModel
    {
        get => (VideoPlayerPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(VideoPlayerPageViewModel),
        typeof(VideoInfoSection),
        new PropertyMetadata(null)
    );

    public VideoInfoSection()
    {
        InitializeComponent();
    }

    private void OnCoverClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel?.CoverUri is { } coverUri)
        {
            AppImage image = new(coverUri);
            new GalleryWindow(image, [image]).Activate();
        }
    }

    private void OnTagButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: string data })
        {
            _searchBoxViewModel.Search(data);
        }
    }

    private void OnCreditItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is DramaCreditItemViewModel vm)
        {
            vm.ShowUserSpace();
        }
    }

    private void DramaCreditRepeater_ElementPrepared(
        ItemsRepeater sender,
        ItemsRepeaterElementPreparedEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, ListViewRevealFocusPanel);
        }
    }

    private void DramaCreditRepeater_ElementClearing(
        ItemsRepeater sender,
        ItemsRepeaterElementClearingEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, null);
        }
    }
}
