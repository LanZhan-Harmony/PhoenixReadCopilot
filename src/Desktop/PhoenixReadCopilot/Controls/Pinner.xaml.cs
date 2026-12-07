using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Core.Models.Pin;
using PhoenixReadCopilot.Pages;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.ViewModels.Core;

namespace PhoenixReadCopilot.Controls;

/// <summary>
/// 固定器.
/// </summary>
internal sealed partial class Pinner : UserControl
{
    private readonly INavigationService _navigationService =
        Ioc.Default.GetRequiredService<INavigationService>();

    public PinnerViewModel ViewModel { get; } = Ioc.Default.GetRequiredService<PinnerViewModel>();

    public Pinner()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => _ = ViewModel.InitializeAsync();

    private void OnItemClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not PinItem item)
        {
            return;
        }

        INavigationService navService = _navigationService;
        if (item.Type == PinType.User)
        {
            PhoenixReadCopilot.Core.Models.User.User user = new()
            {
                Id = item.Id,
                Name = item.Title,
                AvatarUri = Uri.TryCreate(item.CoverUrl, UriKind.Absolute, out Uri? coverUri)
                    ? coverUri
                    : null,
            };
            navService.NavigateToOver(typeof(UserSpacePage), user);
        }
        else if (item.Type is PinType.Drama or PinType.VideoAlbum or PinType.ShortVideo)
        {
            PhoenixReadCopilot.Core.Enums.MediaType mediaType = item.Type switch
            {
                PinType.VideoAlbum => PhoenixReadCopilot.Core.Enums.MediaType.VideoAlbum,
                PinType.ShortVideo => PhoenixReadCopilot.Core.Enums.MediaType.ShortVideo,
                _ => PhoenixReadCopilot.Core.Enums.MediaType.Drama,
            };
            PlayableMedia playable = new(
                item.Id,
                item.Title,
                UriHelper.TryCreateAbsolute(item.CoverUrl),
                Type: mediaType
            );
            navService.NavigateToOver(typeof(VideoPlayerPage), playable);
        }

        ItemsFlyout.Hide();
    }

    private void OnRemoveItemClick(object sender, RoutedEventArgs e)
    {
        bool isLastItem = ViewModel.Items.Count == 1;
        if (sender is FrameworkElement { DataContext: PinItem item })
        {
            ViewModel.RemoveItem(item);
        }

        if (isLastItem)
        {
            ItemsFlyout.Hide();
        }
    }
}
