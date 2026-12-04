using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.AppLifecycle;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Helpers;

namespace PhoenixReadCopilot.Controls.Dialog;

internal sealed partial class ClearAuthenticationCredentialDialog : ContentDialog
{
    private readonly string _authFolderPath;

    public ClearAuthenticationCredentialDialog()
    {
        XamlRoot = App.GetMainWindow()?.Content.XamlRoot;
        RequestedTheme = Ioc
            .Default.GetRequiredService<IThemeSelectorService>()
            .RequestedElementTheme;
        DialogHelper.EnableLightDismiss(this);
        InitializeComponent();
        _authFolderPath = Ioc.Default.GetRequiredService<IPathService>().AuthFolderPath;
    }

    private async void OnClearDataButtonClick(
        ContentDialog sender,
        ContentDialogButtonClickEventArgs args
    )
    {
        try
        {
            Directory.Delete(_authFolderPath, true);
        }
        catch { }
        AppInstance.Restart("--reset-completed");
    }
}
