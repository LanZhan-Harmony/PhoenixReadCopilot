using PhoenixReadCopilot.Strings;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    /// <summary>
    /// 播放/暂停状态转换为提示文本.
    /// </summary>
    public static string PlayPauseTooltip(bool isPaused) =>
        isPaused ? Resources.Play : Resources.Pause;
}
