using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Player;

/// <summary>
/// 视频播放器左侧面板.
/// </summary>
internal sealed partial class VideoPlayerTransportLeftPanel : UserControl
{
    public VideoPlayerPlaylistViewModel? ViewModel
    {
        get => (VideoPlayerPlaylistViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(VideoPlayerPlaylistViewModel),
        typeof(VideoPlayerTransportLeftPanel),
        new PropertyMetadata(null)
    );

    public VideoPlayerTransportLeftPanel()
    {
        InitializeComponent();
    }
}
