using PhoenixReadCopilot.Updater.Enums;

namespace PhoenixReadCopilot.Updater.Models;

/// <summary>
/// 更新检查结果.
/// </summary>
public sealed record UpdateCheckResult(
    UpdateCheckStatus Status,
    AppRelease? Release = null,
    string? ErrorMessage = null
);
