namespace PhoenixReadCopilot.Core.Models.Search;

/// <summary>
/// 搜索建议条目.
/// </summary>
public class SearchSuggestionItem(string keyword, string text)
{
    /// <summary>
    /// 搜索关键词.
    /// </summary>
    public string Keyword { get; set; } = keyword;

    /// <summary>
    /// 建议文本.
    /// </summary>
    public string Text { get; set; } = text;
}
