using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using PhoenixReadCopilot.Helpers.Animations;
using PhoenixReadCopilot.ViewModels.View;
using Windows.ApplicationModel.Contacts;
using Windows.Devices.Enumeration;

namespace PhoenixReadCopilot.Pages;

/// <summary>
/// 设置页面.
/// </summary>
internal sealed partial class SettingsPage : Page
{
    /// <summary>
    /// 视图模型.
    /// </summary>
    public SettingsPageViewModel ViewModel { get; } =
        Ioc.Default.GetRequiredService<SettingsPageViewModel>();

    public SettingsPage()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        const int delayMs = 10;
        const int fromOffsetY = 80;
        const int durationMs = 300;
        const int staggerMs = 50;

        List<UIElement> targets = [.. ContentPanel.Children.OfType<UIElement>()];
        ContentScroller.ChangeView(null, 0, null, true);
        CompositionFactory.PlayEntrance(
            targets,
            delayMs,
            fromOffsetY,
            durationMs: durationMs,
            staggerMs: staggerMs
        );

        ContentPanel.Opacity = 1;

        var totalAnimationMs = delayMs + durationMs;
        if (targets.Count > 1)
        {
            totalAnimationMs += (targets.Count - 1) * staggerMs;
        }
        await Task.Delay(totalAnimationMs);
        ContentPanel.ChildrenTransitions =
        [
            new RepositionThemeTransition { IsStaggeringEnabled = false },
        ];
    }
}
