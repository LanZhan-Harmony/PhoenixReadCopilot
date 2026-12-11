using PhoenixReadApi;
using PhoenixReadCopilot.Strings;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    /// <summary>
    /// 评论排序方式转换为可读文本.
    /// </summary>
    public static string SortOrderToText(SortOrder sortOrder) =>
        sortOrder switch
        {
            SortOrder.Hot => Resources.HotReply,
            SortOrder.Latest => Resources.LatestReply,
            _ => string.Empty,
        };
}
