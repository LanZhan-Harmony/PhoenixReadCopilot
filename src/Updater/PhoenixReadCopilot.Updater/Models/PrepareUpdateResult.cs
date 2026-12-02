using PhoenixReadCopilot.Updater.Enums;

namespace PhoenixReadCopilot.Updater.Models;

/// <summary>
/// 下载并准备更新的结果.
/// </summary>
public sealed record PrepareUpdateResult(
    UpdateOutcome Outcome,
    StagedUpdateInfo? Staged = null,
    string? ErrorMessage = null
);
