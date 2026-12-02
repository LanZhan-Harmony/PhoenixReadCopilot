using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Strings;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    /// <summary>
    /// 应用主题类型转换为可读文本.
    /// </summary>
    public static string AppThemeToText(AppTheme theme) =>
        theme switch
        {
            AppTheme.Light => Resources.LightTheme,
            AppTheme.Dark => Resources.DarkTheme,
            _ => Resources.SystemDefault,
        };
}
