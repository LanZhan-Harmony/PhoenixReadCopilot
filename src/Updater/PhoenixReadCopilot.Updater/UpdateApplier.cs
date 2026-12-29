using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using PhoenixReadCopilot.Updater.Enums;
using PhoenixReadCopilot.Updater.Models;

namespace PhoenixReadCopilot.Updater;

/// <summary>
/// 更新应用引擎：负责将下载的 zip 包解压并替换当前程序目录.
/// <para>
/// 更新流程:
/// 1. 优先在目标目录内创建暂存目录（不可写时回退至 %TEMP%）并下载、解压 zip 包
/// 2. 用户点击“重启并更新”后启动新版本的 exe 执行替换操作 (handoff)
/// 3. 旧进程退出后，同盘优先通过顶层 Move 原子切换（失败自动回滚）；跨盘则按大小 + SHA-256 增量同步
/// 4. 立即重新启动应用，并在新进程启动后由后台异步清理暂存与备份目录
/// </para>
/// </summary>
public static class UpdateApplier
{
    /// <summary>
    /// 要在目录替换时保留（不删除）的文件夹名称.
    /// exe 所在目录的 AppData 是用户数据存储路径，更新时必须保留.
    /// </summary>
    private static readonly HashSet<string> PreservedDirectories =
    [
        with(StringComparer.OrdinalIgnoreCase),
        "AppData",
    ];

    private const string TempStagingPrefix = "PhoenixReadCopilot-update-";
    private const string LocalStagingPrefix = ".phoenix-update-staging-";
    private const string LocalBackupPrefix = ".phoenix-update-old-";

    private static readonly Lock ActiveStagingLock = new();
    private static readonly HashSet<string> ActiveStagingDirectories =
    [
        with(StringComparer.OrdinalIgnoreCase),
    ];

    // 命令行参数常量
    public const string HandoffVerb = "apply-update";
    public const string DestOption = "--dest";
    public const string PidOption = "--pid";
    public const string SourceDirOption = "--source-dir";
    public const string RelaunchOption = "--relaunch";

    /// <summary>
    /// 下载并解压更新包，验证可执行文件存在后返回就绪状态（不立即启动替换进程）.
    /// </summary>
    public static async Task<PrepareUpdateResult> DownloadAndPrepareAsync(
        GitHubUpdater updater,
        AppRelease release,
        string targetDirectory,
        IProgress<(long Downloaded, long Total)>? progress = null,
        CancellationToken ct = default
    )
    {
        targetDirectory = Path.GetFullPath(targetDirectory);

        string exePath = Environment.ProcessPath ?? string.Empty;
        if (string.IsNullOrEmpty(exePath))
        {
            Logger.Log("无法确定当前可执行文件路径.", LogLevel.Error);
            return new PrepareUpdateResult(
                UpdateOutcome.Failed,
                ErrorMessage: "无法确定当前可执行文件路径。"
            );
        }

        // 确认 exe 在目标目录内
        string relExe = Path.GetRelativePath(targetDirectory, Path.GetFullPath(exePath));
        if (relExe.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relExe))
        {
            Logger.Log("当前可执行文件不在目标目录内.", LogLevel.Error);
            return new PrepareUpdateResult(
                UpdateOutcome.Failed,
                ErrorMessage: "当前可执行文件不在目标目录内。"
            );
        }

        // 1. 优先在目标目录内创建暂存目录（确保同盘原子 Move），不可写时回退至 %TEMP%
        string stagingDir = CreateStagingDirectory(targetDirectory);
        RegisterActiveStagingDirectory(stagingDir);

        string zipPath = Path.Combine(stagingDir, release.Asset.Name);

        bool downloaded;
        try
        {
            downloaded = await updater
                .DownloadUpdateAsync(release, zipPath, progress, ct)
                .ConfigureAwait(false);
        }
        catch
        {
            UnregisterActiveStagingDirectory(stagingDir);
            TryDeleteDirectory(stagingDir);
            throw;
        }

        if (!downloaded)
        {
            UnregisterActiveStagingDirectory(stagingDir);
            TryDeleteDirectory(stagingDir);
            return new PrepareUpdateResult(
                UpdateOutcome.Failed,
                ErrorMessage: "下载更新包失败，请检查网络连接后重试。"
            );
        }

        // 2. 解压（指定 GB18030 作为非 UTF-8 标志条目的回退编码，防止中文文件名乱码碰撞）
        string extractDir = Path.Combine(stagingDir, "extracted");
        try
        {
            Encoding entryNameEncoding = GetFallbackZipEntryEncoding();
            await ZipFile.ExtractToDirectoryAsync(
                zipPath,
                extractDir,
                entryNameEncoding,
                overwriteFiles: true,
                ct
            );
        }
        catch (Exception ex)
        {
            Logger.Log($"解压失败: {ex.Message}", LogLevel.Error);
            UnregisterActiveStagingDirectory(stagingDir);
            TryDeleteDirectory(stagingDir);
            return new PrepareUpdateResult(
                UpdateOutcome.Failed,
                ErrorMessage: $"解压失败: {ex.Message}"
            );
        }
        finally
        {
            // 解压完成后即可删除压缩包释放空间
            TryDeleteFile(zipPath);
        }

        // 检查解压结果: 如果解压出的是单一目录，则使用该目录作为源
        string[] dirs = Directory.GetDirectories(extractDir);
        string[] files = Directory.GetFiles(extractDir);
        string sourceDir = dirs.Length == 1 && files.Length == 0 ? dirs[0] : extractDir;

        // 3. 验证新版本中存在对应的 exe
        string stagedExe = Path.Combine(sourceDir, relExe);
        if (!File.Exists(stagedExe))
        {
            Logger.Log($"新版本中未找到可执行文件: {relExe}", LogLevel.Error);
            UnregisterActiveStagingDirectory(stagingDir);
            TryDeleteDirectory(stagingDir);
            return new PrepareUpdateResult(
                UpdateOutcome.Failed,
                ErrorMessage: "新版本更新包中未找到可执行文件。"
            );
        }

        return new PrepareUpdateResult(
            UpdateOutcome.Staged,
            new StagedUpdateInfo(release.Version, stagedExe, targetDirectory, sourceDir)
        );
    }

    /// <summary>
    /// 启动已准备就绪的新版本可执行文件执行目录替换.
    /// </summary>
    public static bool LaunchHandoff(StagedUpdateInfo staged)
    {
        ProcessStartInfo psi = new()
        {
            FileName = staged.StagedExe,
            ArgumentList =
            {
                HandoffVerb,
                DestOption,
                staged.TargetDirectory,
                PidOption,
                Environment.ProcessId.ToString(),
                SourceDirOption,
                staged.SourceDir,
                RelaunchOption,
            },
        };

        return Process.Start(psi) is not null;
    }

    /// <summary>
    /// Handoff 端: 由新版本 exe 调用，等待旧进程退出后替换目标目录.
    /// 保留 <see cref="PreservedDirectories"/> 中列出的文件夹.
    /// </summary>
    /// <param name="destDir">目标应用程序目录.</param>
    /// <param name="sourceDir">解压后的新版本目录.</param>
    /// <param name="oldPid">旧进程 PID (等待其退出).</param>
    /// <param name="relaunch">替换完成后是否重新启动应用.</param>
    /// <returns>退出代码 (0=成功, 1=失败).</returns>
    public static int ApplySwap(string destDir, string sourceDir, int oldPid, bool relaunch = true)
    {
        destDir = Path.GetFullPath(destDir);
        sourceDir = Path.GetFullPath(sourceDir);

        // 确定可执行文件的相对路径（用于替换后重新启动）
        string? processPath = Environment.ProcessPath;
        string? relExe = null;
        if (!string.IsNullOrEmpty(processPath))
        {
            string rel = Path.GetRelativePath(sourceDir, Path.GetFullPath(processPath));
            if (
                !Path.IsPathRooted(rel)
                && !rel.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && rel != ".."
            )
            {
                relExe = rel;
            }
        }

        // 等待旧进程退出
        WaitForExit(oldPid);

        try
        {
            if (IsSameVolume(sourceDir, destDir))
            {
                Logger.Log("检测到同盘暂存目录，使用原子 Move 切换更新文件.", LogLevel.Information);
                SwapSameVolume(destDir, sourceDir);
            }
            else
            {
                Logger.Log("检测到跨盘暂存目录，使用增量对比同步更新文件.", LogLevel.Information);
                SyncDirectoryIncremental(sourceDir, destDir);
            }
        }
        catch (Exception ex)
        {
            Logger.Log($"替换失败: {ex.Message}", LogLevel.Error);
            return 1;
        }

        // 重新启动
        if (relaunch && relExe is not null)
        {
            string launchExe = Path.Combine(destDir, relExe);
            if (File.Exists(launchExe))
            {
                Process.Start(new ProcessStartInfo { FileName = launchExe });
            }
        }

        return 0;
    }

    /// <summary>
    /// 优先在目标目录内创建暂存目录（保证与目标目录同盘同权限），失败时回退到系统 %TEMP%.
    /// </summary>
    private static string CreateStagingDirectory(string targetDirectory)
    {
        string localCandidate = Path.Combine(
            targetDirectory,
            $"{LocalStagingPrefix}{Path.GetRandomFileName()}"
        );
        try
        {
            Directory.CreateDirectory(localCandidate);
            return localCandidate;
        }
        catch (Exception ex)
        {
            Logger.Log(
                $"无法在目标目录创建暂存目录，回退至系统临时目录: {ex.Message}",
                LogLevel.Warning
            );
        }

        string tempCandidate = Path.Combine(
            Path.GetTempPath(),
            $"{TempStagingPrefix}{Path.GetRandomFileName()}"
        );
        Directory.CreateDirectory(tempCandidate);
        return tempCandidate;
    }

    private static bool IsSameVolume(string pathA, string pathB)
    {
        string? rootA = Path.GetPathRoot(Path.GetFullPath(pathA));
        string? rootB = Path.GetPathRoot(Path.GetFullPath(pathB));
        return !string.IsNullOrEmpty(rootA)
            && string.Equals(rootA, rootB, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsUpdateWorkDirectory(string dirName)
    {
        return dirName.StartsWith(LocalStagingPrefix, StringComparison.OrdinalIgnoreCase)
            || dirName.StartsWith(LocalBackupPrefix, StringComparison.OrdinalIgnoreCase);
    }

    private static bool ShouldSkipEntryInDest(string name, bool isDirectory)
    {
        return isDirectory && (PreservedDirectories.Contains(name) || IsUpdateWorkDirectory(name));
    }

    /// <summary>
    /// 同盘主路径：将旧项整体 Move 到备份目录，再将新项整体 Move 到目标目录.
    /// 任一步失败时自动回滚，保留 AppData 和更新工作目录.
    /// </summary>
    private static void SwapSameVolume(string destDir, string sourceDir)
    {
        Directory.CreateDirectory(destDir);

        string backupDir = Path.Combine(destDir, $"{LocalBackupPrefix}{Path.GetRandomFileName()}");
        Directory.CreateDirectory(backupDir);

        List<(string OldPath, string BackupPath)> movedOut = [];
        List<(string SourcePath, string DestPath)> movedIn = [];

        try
        {
            // 1. 移走目标目录中的旧文件和旧子目录（跳过 AppData 和 .phoenix-update-*）
            foreach (string entry in Directory.EnumerateFileSystemEntries(destDir))
            {
                string name = Path.GetFileName(entry);
                bool isDir = Directory.Exists(entry);
                if (ShouldSkipEntryInDest(name, isDir))
                {
                    continue;
                }

                string backupPath = Path.Combine(backupDir, name);
                MoveEntry(entry, backupPath, isDir);
                movedOut.Add((entry, backupPath));
            }

            // 2. 移入新版本文件和子目录（跳过目标目录已存在的保留目录）
            foreach (string entry in Directory.EnumerateFileSystemEntries(sourceDir))
            {
                string name = Path.GetFileName(entry);
                bool isDir = Directory.Exists(entry);
                string targetPath = Path.Combine(destDir, name);

                if (isDir && PreservedDirectories.Contains(name) && Directory.Exists(targetPath))
                {
                    continue;
                }

                MoveEntry(entry, targetPath, isDir);
                movedIn.Add((entry, targetPath));
            }
        }
        catch
        {
            // 3. 失败回滚：先撤回已移入的新项，再恢复已移走的旧项
            for (int i = movedIn.Count - 1; i >= 0; i--)
            {
                (string sourcePath, string destPath) = movedIn[i];
                TryMoveEntry(destPath, sourcePath);
            }

            for (int i = movedOut.Count - 1; i >= 0; i--)
            {
                (string oldPath, string backupPath) = movedOut[i];
                TryMoveEntry(backupPath, oldPath);
            }

            TryDeleteDirectory(backupDir);
            throw;
        }
    }

    private static void MoveEntry(string sourcePath, string destPath, bool isDirectory)
    {
        if (isDirectory)
        {
            Directory.Move(sourcePath, destPath);
        }
        else
        {
            File.Move(sourcePath, destPath, overwrite: true);
        }
    }

    private static void TryMoveEntry(string sourcePath, string destPath)
    {
        try
        {
            if (Directory.Exists(sourcePath))
            {
                Directory.Move(sourcePath, destPath);
            }
            else if (File.Exists(sourcePath))
            {
                File.Move(sourcePath, destPath, overwrite: true);
            }
        }
        catch (Exception ex)
        {
            Logger.Log(
                $"回滚移动失败 {Path.GetFileName(sourcePath)}: {ex.Message}",
                LogLevel.Warning
            );
        }
    }

    /// <summary>
    /// 跨盘降级路径：按文件大小与 SHA-256 跳过未变化文件，覆盖变化文件并删除已废弃项.
    /// </summary>
    private static void SyncDirectoryIncremental(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);

        // 1. 仅复制新增或内容变化的文件
        foreach (string file in Directory.GetFiles(sourceDir))
        {
            string destFile = Path.Combine(destDir, Path.GetFileName(file));
            if (FilesAreEqual(file, destFile))
            {
                continue;
            }

            File.Copy(file, destFile, overwrite: true);
        }

        // 2. 递归同步子目录（跳过保留目录与更新工作目录）
        foreach (string dir in Directory.GetDirectories(sourceDir))
        {
            string dirName = Path.GetFileName(dir);
            string destSubDir = Path.Combine(destDir, dirName);

            if (PreservedDirectories.Contains(dirName) && Directory.Exists(destSubDir))
            {
                continue;
            }

            SyncDirectoryIncremental(dir, destSubDir);
        }

        // 3. 删除目标目录中已不存在于新版本的废弃文件
        foreach (string destFile in Directory.GetFiles(destDir))
        {
            string sourceFile = Path.Combine(sourceDir, Path.GetFileName(destFile));
            if (!File.Exists(sourceFile))
            {
                try
                {
                    File.Delete(destFile);
                }
                catch (Exception ex)
                {
                    Logger.Log(
                        $"删除废弃文件失败 {Path.GetFileName(destFile)}: {ex.Message}",
                        LogLevel.Warning
                    );
                }
            }
        }

        // 4. 删除目标目录中已不存在于新版本的废弃子目录
        foreach (string destSubDir in Directory.GetDirectories(destDir))
        {
            string dirName = Path.GetFileName(destSubDir);
            if (ShouldSkipEntryInDest(dirName, isDirectory: true))
            {
                continue;
            }

            string sourceSubDir = Path.Combine(sourceDir, dirName);
            if (!Directory.Exists(sourceSubDir))
            {
                TryDeleteDirectory(destSubDir);
            }
        }
    }

    private static bool FilesAreEqual(string pathA, string pathB)
    {
        if (!File.Exists(pathB))
        {
            return false;
        }

        FileInfo infoA = new(pathA);
        FileInfo infoB = new(pathB);
        if (infoA.Length != infoB.Length)
        {
            return false;
        }

        using FileStream streamA = File.OpenRead(pathA);
        using FileStream streamB = File.OpenRead(pathB);
        Span<byte> hashA = stackalloc byte[SHA256.HashSizeInBytes];
        Span<byte> hashB = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(streamA, hashA);
        SHA256.HashData(streamB, hashB);
        return hashA.SequenceEqual(hashB);
    }

    /// <summary>
    /// 清理程序目录及 %TEMP% 目录下残留的更新暂存与备份目录.
    /// </summary>
    public static void CleanupTempUpdateDirectories()
    {
        string? currentProcessPath = Environment.ProcessPath;
        string? fullProcessPath = string.IsNullOrEmpty(currentProcessPath)
            ? null
            : Path.GetFullPath(currentProcessPath);

        CleanupMatchingDirectories(
            AppContext.BaseDirectory,
            $"{LocalStagingPrefix}*",
            fullProcessPath
        );
        CleanupMatchingDirectories(
            AppContext.BaseDirectory,
            $"{LocalBackupPrefix}*",
            fullProcessPath
        );
        CleanupMatchingDirectories(Path.GetTempPath(), $"{TempStagingPrefix}*", fullProcessPath);
    }

    private static void CleanupMatchingDirectories(
        string rootDir,
        string searchPattern,
        string? fullProcessPath
    )
    {
        try
        {
            if (!Directory.Exists(rootDir))
            {
                return;
            }

            foreach (string dir in Directory.GetDirectories(rootDir, searchPattern))
            {
                string fullDir = Path.GetFullPath(dir);

                // 安全保护：绝不删除当前正在下载/已就绪的暂存目录
                if (IsActiveStagingDirectory(fullDir))
                {
                    continue;
                }

                // 安全保护：绝不删除当前正在运行的进程所在目录
                if (
                    fullProcessPath is not null
                    && fullProcessPath.StartsWith(
                        fullDir + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    continue;
                }

                TryDeleteDirectory(dir);
            }
        }
        catch { }
    }

    private static void RegisterActiveStagingDirectory(string dir)
    {
        lock (ActiveStagingLock)
        {
            ActiveStagingDirectories.Add(Path.GetFullPath(dir));
        }
    }

    private static void UnregisterActiveStagingDirectory(string dir)
    {
        lock (ActiveStagingLock)
        {
            ActiveStagingDirectories.Remove(Path.GetFullPath(dir));
        }
    }

    private static bool IsActiveStagingDirectory(string fullDir)
    {
        lock (ActiveStagingLock)
        {
            return ActiveStagingDirectories.Contains(fullDir);
        }
    }

    private static Encoding GetFallbackZipEntryEncoding()
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(936);
        }
        catch
        {
            return Encoding.UTF8;
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch { }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch { }
    }

    private static void WaitForExit(int oldPid)
    {
        if (oldPid <= 0)
        {
            return;
        }

        try
        {
            using Process old = Process.GetProcessById(oldPid);
            if (!old.WaitForExit(30_000))
            {
                Logger.Log("旧进程超时未退出，尝试强制替换.", LogLevel.Warning);
            }
        }
        catch (ArgumentException)
        {
            // 进程已退出
        }
    }
}
