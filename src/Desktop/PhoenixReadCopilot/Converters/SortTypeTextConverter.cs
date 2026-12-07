using PhoenixReadApi;
using PhoenixReadCopilot.Strings;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    /// <summary>
    /// 评论排序方式转换为可读文本.
    /// </summary>
    public static string CommentSortOrderToText(CommentSortOrder sortOrder) =>
        sortOrder switch
        {
            CommentSortOrder.Hot => Resources.HotReply,
            CommentSortOrder.Latest => Resources.LatestReply,
            _ => string.Empty,
        };
}
