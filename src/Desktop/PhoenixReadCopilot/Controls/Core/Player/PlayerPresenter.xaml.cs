using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.Core;

namespace PhoenixReadCopilot.Controls.Core;

/// <summary>
/// 播放器.
/// </summary>
internal sealed partial class PlayerPresenter : UserControl
{
    public PlayerViewModelBase? ViewModel
    {
        get => (PlayerViewModelBase?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(PlayerViewModelBase),
        typeof(PlayerPresenter),
        new PropertyMetadata(null)
    );

    public PlayerPresenter()
    {
        InitializeComponent();
    }

    /// <summary>
    /// 附加覆盖层内容到当前 MPV 播放器控件.
    /// </summary>
    public bool TryAttachOverlay(UIElement overlayContent)
    {
        if (this.FindDescendant<MpvPlayer>() is { } mpvPlayer)
        {
            mpvPlayer.OverlayContent = overlayContent;
            return true;
        }

        return false;
    }
}
