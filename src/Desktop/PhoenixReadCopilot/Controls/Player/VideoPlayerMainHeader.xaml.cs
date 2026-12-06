using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Player;

/// <summary>
/// 视频播放页头部.
/// </summary>
internal sealed partial class VideoPlayerMainHeader : UserControl
{
    public VideoPlayerHeaderViewModel? ViewModel
    {
        get => (VideoPlayerHeaderViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(VideoPlayerHeaderViewModel),
        typeof(VideoPlayerMainHeader),
        new PropertyMetadata(null)
    );

    public VideoPlayerMainHeader()
    {
        InitializeComponent();
    }
}
