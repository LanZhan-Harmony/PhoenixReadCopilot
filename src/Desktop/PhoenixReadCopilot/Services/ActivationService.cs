using Microsoft.Extensions.Logging;
using PhoenixReadCopilot.Activation;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using ZLogger;

namespace PhoenixReadCopilot.Services;

/// <summary>
/// 应用程序生命周期启动与激活路由服务实现.
/// 负责管理启动前的核心服务预热、分发特定激活处理器（通知激活、协议激活、文件激活等），以及常规应用界面的启动引导.
/// </summary>
internal sealed class ActivationService(
    IEnumerable<IActivationHandler> activationHandlers,
    ISettingsService settingsService,
    IThemeSelectorService themeSelectorService,
    IMaterialSelectorService materialSelectorService,
    AppUpdateService appUpdateService,
    IStatisticsService statisticsService,
    IPathService pathService,
    ILogger<ActivationService> logger
) : IActivationService
{
    private static readonly TimeSpan LogRetentionPeriod = TimeSpan.FromDays(7);

    private readonly IEnumerable<IActivationHandler> _activationHandlers = activationHandlers;
    private readonly ISettingsService _settingsService = settingsService;
    private readonly IThemeSelectorService _themeSelectorService = themeSelectorService;
    private readonly IMaterialSelectorService _materialSelectorService = materialSelectorService;
    private readonly AppUpdateService _appUpdateService = appUpdateService;
    private readonly IStatisticsService _statisticsService = statisticsService;
    private readonly IPathService _pathService = pathService;
    private readonly ILogger<ActivationService> _logger = logger;
    private int _hasRecordedLaunch;

    /// <inheritdoc/>
    public async Task ActivateAsync(object activationArgs)
    {
        try
        {
            // 1. 在激活前执行的预备工作（初始化设置等）
            await InitializeAsync();

            // 2. 调度匹配的 ActivationHandler 进行激活处理
            await HandleActivationAsync(activationArgs);

            // 3. 在激活之后执行的收尾任务
            await StartupAsync();
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"应用程序生命周期激活过程中发生异常");
            throw;
        }
    }

    private async Task InitializeAsync()
    {
        _ = _settingsService.Settings;
        _themeSelectorService.Initialize();
        _materialSelectorService.Initialize();
        await Task.CompletedTask;
    }

    private async Task HandleActivationAsync(object activationArgs)
    {
        IActivationHandler? activationHandler = _activationHandlers.FirstOrDefault(h =>
            h.CanHandle(activationArgs)
        );

        if (activationHandler is not null)
        {
            await activationHandler.HandleAsync(activationArgs);
        }
    }

    private async Task StartupAsync()
    {
        _ = _appUpdateService.CheckForUpdateOnStartupAsync();
        if (Interlocked.Exchange(ref _hasRecordedLaunch, 1) == 0)
        {
            _ = _statisticsService.RecordAppLaunchAsync();
            _ = Task.Run(CleanupExpiredLogs);
        }
        await Task.CompletedTask;
    }

    private void CleanupExpiredLogs()
    {
        string logFolder = _pathService.LogFolderPath;
        if (!Directory.Exists(logFolder))
        {
            return;
        }

        DateTime thresholdUtc = DateTime.UtcNow - LogRetentionPeriod;
        int deletedCount = 0;
        try
        {
            foreach (string file in Directory.EnumerateFiles(logFolder, "*.log"))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(file) < thresholdUtc)
                    {
                        File.Delete(file);
                        deletedCount++;
                    }
                }
                catch (Exception ex)
                {
                    _logger.ZLogWarning(ex, $"删除过期日志文件失败 file={Path.GetFileName(file)}");
                }
            }

            if (deletedCount > 0)
            {
                _logger.ZLogInformation(
                    $"已清理过期日志文件 count={deletedCount} retentionDays={LogRetentionPeriod.Days}"
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"清理过期日志目录失败 folder={logFolder}");
        }
    }
}
