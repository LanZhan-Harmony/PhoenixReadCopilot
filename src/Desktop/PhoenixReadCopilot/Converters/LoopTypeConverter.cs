using FluentIcons.Common;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Strings;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    /// <summary>
    /// 视频循环类型转换为可读文本.
    /// </summary>
    public static string LoopTypeToText(VideoLoopType loopType) =>
        loopType switch
        {
            VideoLoopType.Single => Resources.SingleLoop,
            VideoLoopType.List => Resources.ListLoop,
            _ => Resources.NoLoop,
        };

    /// <summary>
    /// 视频循环类型转换为对应图标.
    /// </summary>
    public static Symbol LoopTypeToSymbol(VideoLoopType loopType) =>
        loopType switch
        {
            VideoLoopType.Single => Symbol.ArrowRepeat1,
            VideoLoopType.List => Symbol.ArrowRepeatAll,
            _ => Symbol.ArrowRepeatAllOff,
        };
}
