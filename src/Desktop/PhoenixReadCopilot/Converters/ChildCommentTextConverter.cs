using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Strings;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    /// <summary>
    /// 回复数转换为展开提示文本.
    /// </summary>
    public static string ReplyCommentText(long count) =>
        FormatHelper.FormatPlural(
            count,
            Resources.MoreReplyDisplaySingular,
            Resources.MoreReplyDisplay
        );
}
