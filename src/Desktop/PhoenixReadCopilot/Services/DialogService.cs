using PhoenixReadCopilot.Controls.Dialog;
using PhoenixReadCopilot.Core.Contracts.Services;

namespace PhoenixReadCopilot.Services;

internal class DialogService : IDialogService
{
    public Task ShowUpdateDialog() => throw new NotImplementedException();

    public async Task ShowResetApplicationDialog()
    {
        await new ResetApplicationDialog().ShowAsync();
    }
}
