using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Core.Models.Pin;
using PhoenixReadCopilot.ViewModels.Core;
using PhoenixReadCopilot.Windows;
using Windows.ApplicationModel.DataTransfer;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 播放器顶部主标题栏视图模型.
/// </summary>
internal sealed partial class VideoPlayerHeaderViewModel : ViewModelBase
{
    private readonly LayoutPageViewModelBase _layout;
    private readonly PinnerViewModel _pinnerViewModel;
    private readonly INotificationService _notificationService;
    private readonly Func<PlayableMedia> _buildPlayableSnapshot;
    private readonly Action _beforeOpenInNewWindow;

    public VideoPlayerMetadataViewModel Metadata { get; }
    public VideoInteractionViewModel Interaction { get; }

    [ObservableProperty]
    public partial bool IsNavColumnHidden { get; set; }

    public VideoPlayerHeaderViewModel(
        LayoutPageViewModelBase layout,
        VideoPlayerMetadataViewModel metadata,
        VideoInteractionViewModel interaction,
        PinnerViewModel pinnerViewModel,
        INotificationService notificationService,
        Func<PlayableMedia> buildPlayableSnapshot,
        Action beforeOpenInNewWindow
    )
    {
        _layout = layout;
        Metadata = metadata;
        Interaction = interaction;
        _pinnerViewModel = pinnerViewModel;
        _notificationService = notificationService;
        _buildPlayableSnapshot = buildPlayableSnapshot;
        _beforeOpenInNewWindow = beforeOpenInNewWindow;
        IsNavColumnHidden = layout.IsNavColumnHidden;

        layout.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LayoutPageViewModelBase.IsNavColumnHidden))
            {
                IsNavColumnHidden = _layout.IsNavColumnHidden;
            }
        };
    }

    partial void OnIsNavColumnHiddenChanged(bool value)
    {
        if (_layout.IsNavColumnHidden != value)
        {
            _layout.IsNavColumnHidden = value;
        }
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        _beforeOpenInNewWindow();
        new PlayerWindow().OpenPlayable(_buildPlayableSnapshot());
    }

    [RelayCommand]
    private void Pin()
    {
        PinType pinType = Metadata.CurrentMediaType switch
        {
            MediaType.VideoAlbum => PinType.VideoAlbum,
            MediaType.ShortVideo => PinType.ShortVideo,
            _ => PinType.Drama,
        };
        PinItem pinItem = new(
            Metadata.DramaId,
            Metadata.Title,
            Metadata.CoverUri?.AbsoluteUri ?? string.Empty,
            pinType
        );
        _pinnerViewModel.AddItem(pinItem);
    }

    [RelayCommand]
    private void CopyTitle()
    {
        DataPackage dp = new();
        dp.SetText(Metadata.Title);
        Clipboard.SetContent(dp);
        _notificationService.ShowInAppNotification(
            Strings.Resources.Copied,
            NotificationType.Success
        );
    }
}
