using PhoenixReadCopilot.Updater.Enums;

namespace PhoenixReadCopilot.Updater.Models;

/// <summary>
/// 更新检查或执行更新后的结果.
/// </summary>
internal sealed record UpdateResult(
    UpdateOutcome Outcome,
    Version? Version = null,
    string? Message = null
);
