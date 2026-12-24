using Microsoft.Extensions.Logging;
using PhoenixReadCopilot.Core.Helpers;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 下载目录文件变更监听器（内置 Debouncer 防抖，自动过滤临时文件）.
/// </summary>
public sealed class DownloadFolderWatcher(ILogger? logger = null) : IDisposable
{
    private readonly ILogger? _logger = logger;
    private readonly Debouncer _debouncer = new(TimeSpan.FromMilliseconds(350));
    private FileSystemWatcher? _watcher;

    /// <summary>
    /// 当下载目录发生有效变更（防抖后）时触发.
    /// </summary>
    public event EventHandler? FolderChanged;

    /// <summary>
    /// 启动监听指定下载根目录；若目录不存在则不启动.
    /// </summary>
    public void Start(string? rootFolder)
    {
        Stop();

        if (string.IsNullOrWhiteSpace(rootFolder) || !Directory.Exists(rootFolder))
        {
            return;
        }

        try
        {
            FileSystemWatcher watcher = new(rootFolder)
            {
                IncludeSubdirectories = true,
                NotifyFilter =
                    NotifyFilters.DirectoryName | NotifyFilters.FileName | NotifyFilters.LastWrite,
                EnableRaisingEvents = true,
            };
            watcher.Created += OnFsChanged;
            watcher.Deleted += OnFsChanged;
            watcher.Renamed += OnFsChanged;
            watcher.Changed += OnFsChanged;
            _watcher = watcher;
        }
        catch (Exception ex)
        {
            _logger?.ZLogWarning(ex, $"启动下载目录监听失败: {rootFolder}");
        }
    }

    /// <summary>
    /// 停止监听并取消待执行的防抖回调.
    /// </summary>
    public void Stop()
    {
        _debouncer.Cancel();
        if (_watcher is not null)
        {
            _watcher.EnableRaisingEvents = false;
            _watcher.Created -= OnFsChanged;
            _watcher.Deleted -= OnFsChanged;
            _watcher.Renamed -= OnFsChanged;
            _watcher.Changed -= OnFsChanged;
            _watcher.Dispose();
            _watcher = null;
        }
    }

    private void OnFsChanged(object sender, FileSystemEventArgs e)
    {
        if (
            e.Name?.Contains(".temp_", StringComparison.OrdinalIgnoreCase) == true
            || e.Name?.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) == true
        )
        {
            return;
        }

        _debouncer.Debounce(() => FolderChanged?.Invoke(this, EventArgs.Empty));
    }

    public void Dispose()
    {
        Stop();
        _debouncer.Dispose();
    }
}
