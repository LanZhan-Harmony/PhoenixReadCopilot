using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Helpers;

namespace PhoenixReadCopilot.Controls.Dialog;

internal sealed partial class UpdateDialog : ContentDialog
{
    public UpdateDialog(string version, string releaseNotes)
    {
        XamlRoot = App.GetMainWindow()?.Content.XamlRoot;
        RequestedTheme = Ioc
            .Default.GetRequiredService<IThemeSelectorService>()
            .RequestedElementTheme;
        DialogHelper.EnableLightDismiss(this);
        InitializeComponent();

        Title = string.Format(Strings.Resources.UpdateFoundTitleFormat, version);
        ReleaseNotesTextBlock.Text = releaseNotes;
    }
}
