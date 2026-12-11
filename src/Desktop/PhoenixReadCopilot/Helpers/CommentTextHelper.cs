namespace PhoenixReadCopilot.Helpers;

/// <summary>
/// 评论文本辅助工具类.
/// </summary>
internal static class CommentTextHelper
{
    /// <summary>
    /// 评论中用于占位（如 AI 标识）的 Unicode 对象替换字符 (U+FFFC).
    /// </summary>
    private const string ObjectReplacementSymbol = "\uFFFC";

    private const string AiReplacementText = "AI";

    /// <summary>
    /// 格式化用于展示的评论文本（将非表情类特殊占位符替换为可读文本）.
    /// </summary>
    public static string FormatDisplayText(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        return text.Contains(ObjectReplacementSymbol, StringComparison.Ordinal)
            ? text.Replace(ObjectReplacementSymbol, AiReplacementText, StringComparison.Ordinal)
            : text;
    }
}
