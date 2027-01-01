using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;
using PhoenixReadCopilot.Windows;

namespace PhoenixReadCopilot.Controls.User;

/// <summary>
/// 用户空间顶部资料卡片控件.
/// </summary>
internal sealed partial class UserProfileCard : UserControl
{
    /// <summary>
    /// 视图模型.
    /// </summary>
    public UserSpacePageViewModel? ViewModel
    {
        get => (UserSpacePageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(UserSpacePageViewModel),
        typeof(UserProfileCard),
        new PropertyMetadata(null)
    );

    public UserProfileCard()
    {
        InitializeComponent();
    }

    private void OnBackgroundCoverClick(object sender, RoutedEventArgs e)
    {
        if (
            ViewModel?.BackgroundCoverUrl is not null
            && Uri.TryCreate(ViewModel.BackgroundCoverUrl, UriKind.Absolute, out Uri? uri)
        )
        {
            new GalleryWindow(uri, [uri]).Activate();
        }
    }

    private void OnAvatarClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        string avatarUrl = !string.IsNullOrWhiteSpace(ViewModel.LargeAvatarUrl)
            ? ViewModel.LargeAvatarUrl
            : ViewModel.AvatarUrl;
        if (Uri.TryCreate(avatarUrl, UriKind.Absolute, out Uri? uri))
        {
            new GalleryWindow(uri, [uri]).Activate();
        }
    }
}
