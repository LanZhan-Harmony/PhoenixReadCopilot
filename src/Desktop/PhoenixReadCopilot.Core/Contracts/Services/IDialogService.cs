namespace PhoenixReadCopilot.Core.Contracts.Services;

public interface IDialogService
{
    Task ShowUpdateDialog();
    Task ShowResetApplicationDialog();
}
