namespace PhoenixReadCopilot.Updater.Models;

/// <summary>
/// 已下载并解压就绪的更新包信息，等待用户确认重启后执行替换.
/// </summary>
public sealed class StagedUpdateInfo
{
    internal StagedUpdateInfo(
        Version version,
        string stagedExe,
        string targetDirectory,
        string sourceDir
    )
    {
        Version = version;
        StagedExe = stagedExe;
        TargetDirectory = targetDirectory;
        SourceDir = sourceDir;
    }

    /// <summary>新版本号.</summary>
    public Version Version { get; }

    /// <summary>临时目录中的新版本可执行文件路径.</summary>
    internal string StagedExe { get; }

    /// <summary>需要被替换的当前应用程序目录.</summary>
    internal string TargetDirectory { get; }

    /// <summary>解压后的新版本根目录.</summary>
    internal string SourceDir { get; }
}
