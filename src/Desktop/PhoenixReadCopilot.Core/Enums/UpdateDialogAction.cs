namespace PhoenixReadCopilot.Core.Enums;

/// <summary>
/// 更新提示对话框的用户选择结果.
/// </summary>
public enum UpdateDialogAction
{
    /// <summary>取消.</summary>
    Cancel,

    /// <summary>立即更新.</summary>
    UpdateNow,

    /// <summary>忽略该版本.</summary>
    IgnoreVersion,
}
