using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Player;

/// <summary>
/// 播放器短视频“关联视频”播放列表面板.
/// </summary>
internal sealed partial class VideoPlaylistSection : UserControl
{
    /// <summary>
    /// 视图模型.
    /// </summary>
    public VideoPlayerPlaylistSectionViewModel? ViewModel
    {
        get => (VideoPlayerPlaylistSectionViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(VideoPlayerPlaylistSectionViewModel),
        typeof(VideoPlaylistSection),
        new PropertyMetadata(null)
    );

    public VideoPlaylistSection()
    {
        InitializeComponent();
    }
}
