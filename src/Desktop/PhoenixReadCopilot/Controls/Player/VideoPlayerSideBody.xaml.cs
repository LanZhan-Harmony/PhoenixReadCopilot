using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Player;

/// <summary>
/// 视频播放页侧边栏.
/// </summary>
internal sealed partial class VideoPlayerSideBody : UserControl
{
    public VideoPlayerSectionsViewModel? ViewModel
    {
        get => (VideoPlayerSectionsViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(VideoPlayerSectionsViewModel),
        typeof(VideoPlayerSideBody),
        new PropertyMetadata(null)
    );

    public VideoPlayerSideBody()
    {
        InitializeComponent();
    }
}
