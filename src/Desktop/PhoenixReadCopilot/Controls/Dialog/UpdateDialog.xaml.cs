using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Contracts.Services;

namespace PhoenixReadCopilot.Controls.Dialog;

internal sealed partial class UpdateDialog : ContentDialog
{
    public UpdateDialog()
    {
        XamlRoot = App.GetMainWindow()?.Content.XamlRoot;
        RequestedTheme = Ioc
            .Default.GetRequiredService<IThemeSelectorService>()
            .RequestedElementTheme;
        InitializeComponent();
    }
}
