using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.Windows;
using ZLogger;

namespace PhoenixReadCopilot.Services;

/// <summary>
/// 跨平台/系统与应用内通知服务实现.
/// 通过后台单消费者串行队列调用 Windows AppNotification，避免在 UI 线程或 COM 回调线程发生同步 RPC 死锁.
/// </summary>
internal sealed class NotificationService : INotificationService
{
    private const string NotificationGroup = "downloads";
    private const long ClosedTagTtlMs = 60_000;

    private readonly record struct ProgressPayload(
        string HeaderTitle,
        string ProgressBarTitle,
        string Status,
        double Progress,
        bool IsCompleted,
        bool ShowCancelButton
    );

    private abstract record NotificationCommand;

    private sealed record ShowSystemCommand(string Title, string Message, string? FolderPath)
        : NotificationCommand;

    private sealed record FlushProgressCommand(string Tag) : NotificationCommand;

    private sealed record RemoveCommand(string Tag, TaskCompletionSource? Completion)
        : NotificationCommand;

    private readonly IWindowService _windowService;
    private readonly ILogger<NotificationService> _logger;
    private readonly bool _isAppNotificationSupported;
    private readonly Dictionary<string, uint> _progressSequenceMap = [];
    private readonly ConcurrentDictionary<string, ProgressPayload> _latestProgress = new();
    private readonly ConcurrentDictionary<string, byte> _pendingProgressTags = new();
    private readonly ConcurrentDictionary<string, long> _closedTags = new();
    private readonly Channel<NotificationCommand> _commandChannel =
        Channel.CreateUnbounded<NotificationCommand>(
            new UnboundedChannelOptions { SingleReader = true, SingleWriter = false }
        );
    private long _lastPruneTicks;

    /// <inheritdoc/>
    public event EventHandler<string>? CancelDownloadRequested;

    public NotificationService(IWindowService windowService, ILogger<NotificationService> logger)
    {
        _windowService = windowService;
        _logger = logger;

        try
        {
            _isAppNotificationSupported = AppNotificationManager.IsSupported();
            if (_isAppNotificationSupported)
            {
                AppNotificationManager.Default.NotificationInvoked += OnNotificationInvoked;
                AppNotificationManager.Default.Register();
                _ = Task.Run(ProcessQueueAsync);
            }
        }
        catch (Exception ex)
        {
            _isAppNotificationSupported = false;
            _logger.ZLogWarning(ex, $"初始化 Windows AppNotification 失败，将仅使用应用内通知.");
        }
    }

    public async Task ShowInAppNotificationAsync(
        string message,
        NotificationType type = NotificationType.Information
    )
    {
        try
        {
            ITipWindow? tipWindow = _windowService.GetTipWindow();
            if (tipWindow is null)
            {
                return;
            }

            InfoType infoType = type switch
            {
                NotificationType.Success => InfoType.Success,
                NotificationType.Warning => InfoType.Warning,
                NotificationType.Error => InfoType.Error,
                _ => InfoType.Information,
            };

            if (tipWindow is Window window && !window.DispatcherQueue.HasThreadAccess)
            {
                TaskCompletionSource tcs = new();
                window.DispatcherQueue.TryEnqueue(async () =>
                {
                    try
                    {
                        await tipWindow.ShowTipAsync(message, infoType);
                        tcs.TrySetResult();
                    }
                    catch (Exception ex)
                    {
                        tcs.TrySetException(ex);
                    }
                });
                await tcs.Task;
                return;
            }

            await tipWindow.ShowTipAsync(message, infoType);
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"显示应用内通知提示失败: {message}");
        }
    }

    /// <inheritdoc/>
    public void ShowInAppNotification(
        string message,
        NotificationType type = NotificationType.Information
    ) => _ = ShowInAppNotificationAsync(message, type);

    /// <inheritdoc/>
    public void ShowSystemNotification(string title, string message, string? folderPath = null)
    {
        if (!_isAppNotificationSupported)
        {
            return;
        }

        _commandChannel.Writer.TryWrite(new ShowSystemCommand(title, message, folderPath));
    }

    /// <inheritdoc/>
    public void UpdateProgressNotification(
        string tag,
        string headerTitle,
        string progressBarTitle,
        string status,
        double progress,
        bool isCompleted = false,
        bool showCancelButton = false
    )
    {
        if (!_isAppNotificationSupported || _closedTags.ContainsKey(tag))
        {
            return;
        }

        _latestProgress[tag] = new ProgressPayload(
            headerTitle,
            progressBarTitle,
            status,
            Math.Clamp(progress, 0.0, 1.0),
            isCompleted,
            showCancelButton
        );

        if (_pendingProgressTags.TryAdd(tag, 0))
        {
            _commandChannel.Writer.TryWrite(new FlushProgressCommand(tag));
        }
    }

    /// <inheritdoc/>
    public async Task RemoveNotificationAsync(string tag)
    {
        if (!_isAppNotificationSupported)
        {
            return;
        }

        MarkTagClosed(tag);
        TaskCompletionSource tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_commandChannel.Writer.TryWrite(new RemoveCommand(tag, tcs)))
        {
            return;
        }

        await tcs.Task;
    }

    /// <inheritdoc/>
    public void RemoveNotification(string tag)
    {
        if (!_isAppNotificationSupported)
        {
            return;
        }

        MarkTagClosed(tag);
        _commandChannel.Writer.TryWrite(new RemoveCommand(tag, null));
    }

    private void MarkTagClosed(string tag)
    {
        _closedTags[tag] = Environment.TickCount64;
        _latestProgress.TryRemove(tag, out _);
        _pendingProgressTags.TryRemove(tag, out _);
    }

    private async Task ProcessQueueAsync()
    {
        ChannelReader<NotificationCommand> reader = _commandChannel.Reader;
        while (await reader.WaitToReadAsync().ConfigureAwait(false))
        {
            while (reader.TryRead(out NotificationCommand? command))
            {
                switch (command)
                {
                    case ShowSystemCommand show:
                        ExecuteShowSystem(show);
                        break;
                    case FlushProgressCommand flush:
                        await ExecuteFlushProgressAsync(flush.Tag).ConfigureAwait(false);
                        break;
                    case RemoveCommand remove:
                        await ExecuteRemoveAsync(remove).ConfigureAwait(false);
                        break;
                }

                PruneClosedTagsIfNeeded();
            }
        }
    }

    private void ExecuteShowSystem(ShowSystemCommand command)
    {
        try
        {
            AppNotificationBuilder builder = new AppNotificationBuilder()
                .AddText(command.Title)
                .AddText(command.Message);

            if (
                !string.IsNullOrWhiteSpace(command.FolderPath)
                && Directory.Exists(command.FolderPath)
            )
            {
                builder.AddButton(
                    new AppNotificationButton(Resources.OpenFolder).SetInvokeUri(
                        new Uri(Path.GetFullPath(command.FolderPath))
                    )
                );
            }

            AppNotification notification = builder.BuildNotification();
            AppNotificationManager.Default.Show(notification);
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"发送 Windows 原生系统通知失败: {command.Title}");
        }
    }

    private async Task ExecuteFlushProgressAsync(string tag)
    {
        _pendingProgressTags.TryRemove(tag, out _);
        if (
            !_latestProgress.TryRemove(tag, out ProgressPayload payload)
            || _closedTags.ContainsKey(tag)
        )
        {
            return;
        }

        try
        {
            uint seq = _progressSequenceMap.TryGetValue(tag, out uint current) ? current + 1 : 1;
            _progressSequenceMap[tag] = seq;

            if (seq == 1)
            {
                AppNotificationBuilder builder = new AppNotificationBuilder()
                    .AddText(payload.HeaderTitle)
                    .AddProgressBar(
                        new AppNotificationProgressBar()
                            .BindTitle()
                            .BindValue()
                            .BindValueStringOverride()
                            .BindStatus()
                    )
                    .SetTag(tag)
                    .SetGroup(NotificationGroup);

                if (payload.ShowCancelButton)
                {
                    builder.AddButton(
                        new AppNotificationButton(Resources.CancelDownload)
                            .AddArgument("action", "cancelDownload")
                            .AddArgument("tag", tag)
                    );
                }

                AppNotification notification = builder.BuildNotification();
                notification.Progress = new AppNotificationProgressData(seq)
                {
                    Title = payload.ProgressBarTitle,
                    Value = payload.Progress,
                    ValueStringOverride = $"{Math.Round(payload.Progress * 100)}%",
                    Status = payload.Status,
                };

                AppNotificationManager.Default.Show(notification);
            }
            else
            {
                AppNotificationProgressData progressData = new(seq)
                {
                    Title = payload.ProgressBarTitle,
                    Value = payload.Progress,
                    ValueStringOverride = payload.IsCompleted
                        ? "100%"
                        : $"{Math.Round(payload.Progress * 100)}%",
                    Status = payload.Status,
                };

                await AppNotificationManager
                    .Default.UpdateAsync(progressData, tag, NotificationGroup)
                    .AsTask()
                    .ConfigureAwait(false);
            }

            if (payload.IsCompleted)
            {
                _progressSequenceMap.Remove(tag);
                _closedTags[tag] = Environment.TickCount64;
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"更新进度通知失败: tag={tag}");
        }
    }

    private async Task ExecuteRemoveAsync(RemoveCommand command)
    {
        _progressSequenceMap.Remove(command.Tag);
        _latestProgress.TryRemove(command.Tag, out _);
        _pendingProgressTags.TryRemove(command.Tag, out _);

        try
        {
            await AppNotificationManager
                .Default.RemoveByTagAndGroupAsync(command.Tag, NotificationGroup)
                .AsTask()
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"移除通知失败: tag={command.Tag}");
        }
        finally
        {
            command.Completion?.TrySetResult();
        }
    }

    private void PruneClosedTagsIfNeeded()
    {
        long now = Environment.TickCount64;
        if (now - _lastPruneTicks < ClosedTagTtlMs)
        {
            return;
        }

        _lastPruneTicks = now;
        foreach (KeyValuePair<string, long> kv in _closedTags)
        {
            if (now - kv.Value >= ClosedTagTtlMs)
            {
                _closedTags.TryRemove(kv.Key, out _);
            }
        }
    }

    private void OnNotificationInvoked(
        AppNotificationManager sender,
        AppNotificationActivatedEventArgs args
    )
    {
        try
        {
            if (!args.Arguments.TryGetValue("action", out string? action))
            {
                return;
            }

            if (
                action == "openFolder"
                && args.Arguments.TryGetValue("folder", out string? folder)
                && !string.IsNullOrWhiteSpace(folder)
                && Directory.Exists(folder)
            )
            {
                ThreadPool.QueueUserWorkItem(
                    static state =>
                    {
                        (NotificationService self, string targetFolder) = ((
                            NotificationService,
                            string
                        ))
                            state!;
                        try
                        {
                            Process.Start(
                                new ProcessStartInfo
                                {
                                    FileName = "explorer.exe",
                                    Arguments = $"\"{targetFolder}\"",
                                    UseShellExecute = true,
                                }
                            );
                        }
                        catch (Exception ex)
                        {
                            self._logger.ZLogError(ex, $"处理系统通知按钮点击打开文件夹失败");
                        }
                    },
                    (this, folder)
                );
            }
            else if (
                action == "cancelDownload"
                && args.Arguments.TryGetValue("tag", out string? tag)
                && !string.IsNullOrWhiteSpace(tag)
            )
            {
                MarkTagClosed(tag);
                // 切出 AppNotificationManager 的 COM 回调线程，避免同步 Cancel/Remove 引发死锁或静默崩溃
                ThreadPool.QueueUserWorkItem(
                    static state =>
                    {
                        (NotificationService self, string downloadTag) = ((
                            NotificationService,
                            string
                        ))
                            state!;
                        try
                        {
                            self.CancelDownloadRequested?.Invoke(self, downloadTag);
                        }
                        catch (Exception ex)
                        {
                            self._logger.ZLogError(
                                ex,
                                $"处理系统通知取消下载失败: tag={downloadTag}"
                            );
                        }
                    },
                    (this, tag)
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"处理系统通知按钮点击失败");
        }
    }

    /// <summary>
    /// 注销 Windows 原生系统通知服务.
    /// </summary>
    public void Unregister()
    {
        try
        {
            _commandChannel.Writer.TryComplete();
            if (_isAppNotificationSupported)
            {
                AppNotificationManager.Default.NotificationInvoked -= OnNotificationInvoked;
                AppNotificationManager.Default.Unregister();
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"注销 Windows AppNotification 失败.");
        }
    }
}
