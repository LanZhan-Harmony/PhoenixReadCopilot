using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using Windows.Foundation.Diagnostics;
using ZLogger;

namespace Danmaku.Core;

internal static class Logger
{
    private static ILogger<DanmakuRenderer>? _logger;

    public static void SetLogger(ILogger<DanmakuRenderer>? logger)
    {
        _logger = logger;
    }

    internal static void Log(
        string message,
        LoggingLevel level = LoggingLevel.Information,
        [CallerMemberName] string? memberName = null
    )
    {
        string formatted = $"{memberName ?? "Unknown"}: {message ?? string.Empty}";

        if (_logger is { } logger)
        {
            if (level == LoggingLevel.Error)
            {
                logger.ZLogError($"{formatted}");
            }
            else if (level == LoggingLevel.Warning)
            {
                logger.ZLogWarning($"{formatted}");
            }
            else
            {
                logger.ZLogInformation($"{formatted}");
            }
        }
    }
}
