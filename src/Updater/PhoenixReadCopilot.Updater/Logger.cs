using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using ZLogger;

namespace PhoenixReadCopilot.Updater;

/// <summary>
/// 更新器日志桥接器，将更新流程日志转发至宿主注入的 <see cref="ILogger"/>.
/// </summary>
public static class Logger
{
    private static ILogger? _logger;

    /// <summary>
    /// 设置更新器使用的日志记录器.
    /// </summary>
    public static void SetLogger(ILogger? logger)
    {
        _logger = logger;
    }

    internal static void Log(
        string message,
        LogLevel level = LogLevel.Information,
        [CallerMemberName] string? memberName = null,
        [CallerFilePath] string? filePath = null,
        [CallerLineNumber] int lineNumber = 0
    )
    {
        if (_logger is not { } logger)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(filePath))
        {
            filePath = Path.GetFileName(filePath);
        }

        string formatted =
            $"[Updater] {filePath ?? string.Empty}({lineNumber})->{memberName ?? string.Empty}(): {message ?? string.Empty}";

        switch (level)
        {
            case LogLevel.Error:
                logger.ZLogError($"{formatted}");
                break;
            case LogLevel.Warning:
                logger.ZLogWarning($"{formatted}");
                break;
            default:
                logger.ZLogInformation($"{formatted}");
                break;
        }
    }
}
