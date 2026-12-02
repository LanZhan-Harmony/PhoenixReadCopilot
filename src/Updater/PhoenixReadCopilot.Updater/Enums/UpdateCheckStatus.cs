namespace PhoenixReadCopilot.Updater.Enums;

/// <summary>
/// 更新检查状态.
/// </summary>
public enum UpdateCheckStatus
{
    /// <summary>已经是最新版本.</summary>
    UpToDate,

    /// <summary>发现新版本.</summary>
    UpdateAvailable,

    /// <summary>检查更新失败（网络错误或无法获取发布信息）.</summary>
    Failed,
}
