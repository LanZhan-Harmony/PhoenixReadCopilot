using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Controls.Dialog;
using PhoenixReadCopilot.Core.Models.Settings;
using PhoenixReadCopilot.Helpers.Animations;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Pages;

/// <summary>
/// 设置页面.
/// </summary>
internal sealed partial class SettingsPage : Page
{
    private readonly IBossKeyService _bossKeyService =
        Ioc.Default.GetRequiredService<IBossKeyService>();
    private IReadOnlyList<KeyVisualInfo>? _pendingBossKeyInfos;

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

        int totalAnimationMs = delayMs + durationMs;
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

    private void OnBossKeyOpenedContentDialog(object? sender, ContentDialogOpenedEventArgs e)
    {
        _pendingBossKeyInfos = null;
        _bossKeyService.Suspend();
    }

    private void OnBossKeyClosedContentDialog(object? sender, ContentDialogClosedEventArgs e)
    {
        _pendingBossKeyInfos = null;
        _bossKeyService.Resume();
    }

    private void OnBossKeyValidateShortcut(object? sender, ShortcutValidationEventArgs e)
    {
        bool isValid = _bossKeyService.IsValidKeys(e.KeysInfo);
        _pendingBossKeyInfos = isValid ? e.KeysInfo : null;
        e.ContentDialog.IsPrimaryButtonEnabled = isValid;

        if (e.ContentDialog is ShortcutDialog dialog)
        {
            dialog.IsError = !isValid;
            dialog.IsWarning = false;
            dialog.IsInfo = isValid;
        }
    }

    private void OnBossKeyPrimaryButtonClick(object? sender, ContentDialogButtonClickEventArgs e)
    {
        if (_pendingBossKeyInfos is { Count: > 0 } keys)
        {
            string formatted = _bossKeyService.FormatShortcutKeys(keys);
            if (!string.IsNullOrEmpty(formatted))
            {
                ViewModel.Settings.BossKey = formatted;
            }
        }

        BossKeyShortcut.CloseContentDialog();
    }

    private void OnBossKeySecondaryButtonClick(object? sender, ContentDialogButtonClickEventArgs e)
    {
        ViewModel.Settings.BossKey = AppSettings.DefaultBossKey;
        BossKeyShortcut.CloseContentDialog();
    }
}
