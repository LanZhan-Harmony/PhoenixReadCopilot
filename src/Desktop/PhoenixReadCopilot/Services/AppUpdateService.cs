using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.Updater;
using PhoenixReadCopilot.Updater.Enums;
using PhoenixReadCopilot.Updater.Models;
using PhoenixReadCopilot.Windows;
using ZLogger;

namespace PhoenixReadCopilot.Services;

/// <summary>
/// 应用更新服务，负责检查 GitHub Release 更新并在发现新版本时通过 <see cref="IDialogService"/> 弹窗提示用户.
/// 仅在非 MSIX 打包环境下工作；MSIX 环境下由 Microsoft Store 自动更新.
/// </summary>
public sealed class AppUpdateService(
    ILogger<AppUpdateService> logger,
    DispatcherQueue dispatcherQueue,
    IDialogService dialogService,
    ISettingsService settingsService,
    INotificationService notificationService
)
{
    private readonly ILogger<AppUpdateService> _logger = logger;
    private readonly DispatcherQueue _dispatcherQueue = dispatcherQueue;
    private readonly IDialogService _dialogService = dialogService;
    private readonly ISettingsService _settingsService = settingsService;
    private readonly INotificationService _notificationService = notificationService;
    private readonly GitHubUpdater _updater = new(logger: logger);

    /// <summary>
    /// 在应用启动时调用，异步检查更新并在发现新版本（且未被忽略）时弹出提示.
    /// MSIX 打包环境下直接跳过.
    /// </summary>
    public async Task CheckForUpdateOnStartupAsync()
    {
        if (RuntimeHelper.IsMSIX)
        {
            return;
        }

        // 延迟清理 %TEMP% 下残留的更新暂存目录（确保更新接力进程已完全退出）
        _ = Task.Run(async () =>
        {
            await Task.Delay(2000);
            UpdateApplier.CleanupTempUpdateDirectories();
        });

        try
        {
            Version currentVersion = GetCurrentVersion();
            UpdateCheckResult result = await _updater.CheckForUpdateDetailedAsync(currentVersion);
            if (result.Status != UpdateCheckStatus.UpdateAvailable || result.Release is null)
            {
                return;
            }

            if (
                string.Equals(
                    result.Release.Version.ToString(),
                    _settingsService.Settings.IgnoredUpdateVersion,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                _logger.ZLogInformation(
                    $"版本 {result.Release.Version} 已被用户忽略，跳过启动提示."
                );
                return;
            }

            _dispatcherQueue.TryEnqueue(async () =>
            {
                await ShowUpdateDialogAsync(result.Release);
            });
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"检查更新失败.");
        }
    }

    /// <summary>
    /// 手动检查更新（由设置页触发）。若发现新版本则弹窗，否则通过应用内通知提示结果.
    /// </summary>
    public async Task CheckForUpdateManualAsync()
    {
        if (RuntimeHelper.IsMSIX)
        {
            return;
        }

        // 延迟清理 %TEMP% 下残留的更新暂存目录（确保更新接力进程已完全退出）
        _ = Task.Run(async () =>
        {
            await Task.Delay(2000);
            UpdateApplier.CleanupTempUpdateDirectories();
        });

        try
        {
            Version currentVersion = GetCurrentVersion();
            UpdateCheckResult result = await _updater.CheckForUpdateDetailedAsync(currentVersion);

            if (result is { Status: UpdateCheckStatus.UpdateAvailable, Release: not null })
            {
                await ShowUpdateDialogAsync(result.Release);
            }
            else if (result.Status == UpdateCheckStatus.UpToDate)
            {
                _notificationService.ShowInAppNotification(
                    Resources.AlreadyUpToDate,
                    NotificationType.Success
                );
            }
            else
            {
                _notificationService.ShowInAppNotification(
                    Resources.CheckUpdateFailed,
                    NotificationType.Error
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"手动检查更新失败.");
            _notificationService.ShowInAppNotification(
                Resources.CheckUpdateFailed,
                NotificationType.Error
            );
        }
    }

    /// <summary>
    /// 弹出更新提示对话框并处理用户选择.
    /// </summary>
    private async Task ShowUpdateDialogAsync(AppRelease release)
    {
        try
        {
            UpdateDialogAction action = await _dialogService.ShowUpdateDialogAsync(
                release.Version.ToString(),
                release.ReleaseNotes
            );

            switch (action)
            {
                case UpdateDialogAction.UpdateNow:
                    OpenUpdateWindow(release);
                    break;
                case UpdateDialogAction.IgnoreVersion:
                    _settingsService.Settings.IgnoredUpdateVersion = release.Version.ToString();
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"显示更新对话框失败.");
        }
    }

    private void OpenUpdateWindow(AppRelease release)
    {
        IWindowService windowService = Ioc.Default.GetRequiredService<IWindowService>();
        if (windowService.GetWindow<UpdateWindow>() is { } existingWindow)
        {
            existingWindow.Activate();
            return;
        }

        new UpdateWindow(_updater, release).Activate();
    }

    private static Version GetCurrentVersion()
    {
        string versionStr = RuntimeHelper.AppVersion;
        return Version.TryParse(versionStr, out Version? version)
            ? version
            : new Version(0, 0, 0, 0);
    }
}
