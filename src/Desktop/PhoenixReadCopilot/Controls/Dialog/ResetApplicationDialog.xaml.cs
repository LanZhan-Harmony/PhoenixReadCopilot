using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.AppLifecycle;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Helpers;

namespace PhoenixReadCopilot.Controls.Dialog;

internal sealed partial class ResetApplicationDialog : ContentDialog
{
    private readonly IPathService _pathService = Ioc.Default.GetRequiredService<IPathService>();

    public ResetApplicationDialog()
    {
        XamlRoot = App.GetMainWindow()?.Content.XamlRoot;
        RequestedTheme = Ioc
            .Default.GetRequiredService<IThemeSelectorService>()
            .RequestedElementTheme;
        DialogHelper.EnableLightDismiss(this);
        InitializeComponent();
    }

    private async void OnClearDataButtonClick(
        ContentDialog sender,
        ContentDialogButtonClickEventArgs args
    )
    {
        await _pathService.ClearAllData();
        AppInstance.Restart("--reset-completed");
    }
}
