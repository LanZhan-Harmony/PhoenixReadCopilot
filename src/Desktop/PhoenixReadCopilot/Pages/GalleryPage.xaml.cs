using System.Globalization;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Pages;

/// <summary>
/// 图片库页面.
/// </summary>
internal sealed partial class GalleryPage : Page
{
    /// <summary>
    /// 视图模型.
    /// </summary>
    public GalleryPageViewModel? ViewModel { get; private set; }

    public GalleryPage()
    {
        InitializeComponent();
    }

    /// <inheritdoc/>
    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (e.Parameter is (Uri image, List<Uri> list))
        {
            ViewModel = new GalleryPageViewModel(
                image,
                list,
                Ioc.Default.GetRequiredService<IWindowService>(),
                Ioc.Default.GetRequiredService<INotificationService>(),
                Ioc.Default.GetRequiredService<IHttpClientFactory>()
            );
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        FactoryBlock.Text = 1.ToString("p00");
        ImageScrollView.ZoomTo(0.8f, null);
        UpdateImageSelection();
    }

    private void OnScrollViewTapped(object sender, TappedRoutedEventArgs e)
    {
        ViewModel?.IsMenuHide = !ViewModel.IsMenuHide;
    }

    private void CheckButtonStatus()
    {
        ZoomOutButton.IsEnabled = ImageScrollView.ZoomFactor > 0.2;
        ZoomInButton.IsEnabled = ImageScrollView.ZoomFactor < 1.5;
    }

    private void OnScrollViewChanged(ScrollView sender, object args)
    {
        FactoryBlock.Text = ImageScrollView.ZoomFactor.ToString(
            "p00",
            CultureInfo.InvariantCulture
        );
        CheckButtonStatus();
    }

    private void OnZoomInButtonClick(object sender, RoutedEventArgs e) =>
        ImageScrollView.ZoomTo(ImageScrollView.ZoomFactor + 0.1f, null);

    private void OnZoomOutButtonClick(object sender, RoutedEventArgs e) =>
        ImageScrollView.ZoomTo(ImageScrollView.ZoomFactor - 0.1f, null);

    private void OnSettingToBackgroundClickAsync(object sender, RoutedEventArgs e) =>
        _ = ViewModel?.SetWallPaperOrLockScreenAsync(true);

    private void OnSettingToLockScreenClickAsync(object sender, RoutedEventArgs e) =>
        _ = ViewModel?.SetWallPaperOrLockScreenAsync(false);

    private void OnImageButtonClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null && sender is FrameworkElement { DataContext: Uri image })
        {
            ViewModel.ChangeImage(image);
            UpdateImageSelection();
        }
    }

    private void ImageRepeater_ElementPrepared(
        ItemsRepeater sender,
        ItemsRepeaterElementPreparedEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, ImageRevealFocusPanel);
            if (element is SelectableButton button)
            {
                button.IsSelected = Equals(button.DataContext, ViewModel?.SelectedImage);
            }
        }
    }

    private void ImageRepeater_ElementClearing(
        ItemsRepeater sender,
        ItemsRepeaterElementClearingEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, null);
        }
    }

    private void UpdateImageSelection()
    {
        if (ViewModel?.Images is null)
        {
            return;
        }

        SelectableButton.SyncRepeaterSelection(
            ImageRepeater,
            ViewModel.Images.Count,
            data => Equals(data, ViewModel.SelectedImage)
        );
    }
}
