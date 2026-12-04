using PhoenixReadCopilot.Core.Enums;

namespace PhoenixReadCopilot.Core.Contracts.Services;

public interface IDialogService
{
    /// <summary>
    /// 显示发现新版本对话框.
    /// </summary>
    /// <param name="version">新版本号字符串.</param>
    /// <param name="releaseNotes">更新内容文本.</param>
    Task<UpdateDialogAction> ShowUpdateDialogAsync(string version, string releaseNotes);

    Task ShowResetApplicationDialog();

    Task ShowClearAuthenticationCredentialDialog();

    /// <summary>
    /// 显示删除确认对话框，返回用户是否确认删除.
    /// </summary>
    Task<bool> ShowDeleteConfirmDialogAsync(
        string title,
        string message,
        string? primaryButtonText = null
    );
}
