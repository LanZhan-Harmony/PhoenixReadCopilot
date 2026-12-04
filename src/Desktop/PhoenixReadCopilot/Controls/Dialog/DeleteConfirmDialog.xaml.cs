using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Helpers;

namespace PhoenixReadCopilot.Controls.Dialog;

internal sealed partial class DeleteConfirmDialog : ContentDialog
{
    public DeleteConfirmDialog(string title, string message, string? primaryButtonText = null)
    {
        XamlRoot = App.GetMainWindow()?.Content.XamlRoot;
        RequestedTheme = Ioc
            .Default.GetRequiredService<IThemeSelectorService>()
            .RequestedElementTheme;
        DialogHelper.EnableLightDismiss(this);
        InitializeComponent();

        Title = title;
        Content = message;
        PrimaryButtonText = primaryButtonText ?? Strings.Resources.Delete;
    }
}
