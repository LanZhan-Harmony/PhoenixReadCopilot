using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Dialog;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;

namespace PhoenixReadCopilot.Services;

internal class DialogService : IDialogService
{
    public async Task<UpdateDialogAction> ShowUpdateDialogAsync(string version, string releaseNotes)
    {
        ContentDialogResult result = await new UpdateDialog(version, releaseNotes).ShowAsync();
        return result switch
        {
            ContentDialogResult.Primary => UpdateDialogAction.UpdateNow,
            ContentDialogResult.Secondary => UpdateDialogAction.IgnoreVersion,
            _ => UpdateDialogAction.Cancel,
        };
    }

    public async Task ShowResetApplicationDialog()
    {
        await new ResetApplicationDialog().ShowAsync();
    }

    public async Task ShowClearAuthenticationCredentialDialog()
    {
        await new ClearAuthenticationCredentialDialog().ShowAsync();
    }

    public async Task<bool> ShowDeleteConfirmDialogAsync(
        string title,
        string message,
        string? primaryButtonText = null
    )
    {
        ContentDialogResult result = await new DeleteConfirmDialog(
            title,
            message,
            primaryButtonText
        ).ShowAsync();
        return result == ContentDialogResult.Primary;
    }
}
