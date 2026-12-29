namespace PhoenixReadCopilot.Core.Models.Reading;

/// <summary>
/// 小说章节段落语义类型.
/// </summary>
public enum NovelParagraphKind
{
    Title = 0,
    Heading = 1,
    Body = 2,
    AuthorSpeak = 3,
}

/// <summary>
/// 段落内联样式区间（为粗体、斜体等基础排版服务）.
/// </summary>
public sealed record NovelInlineSpan(int Start, int Length, bool IsBold, bool IsItalic);

/// <summary>
/// 解析后的小说段落（保留 0 基索引，对齐 ReadingPosition 与 AudiobookTimepoint）.
/// </summary>
public sealed class NovelParagraph
{
    /// <summary>
    /// 正文 0 基段落索引（标题与作者说分别为 -1 / -2，不占用正文段落序号）.
    /// </summary>
    public int Index { get; init; }

    /// <summary>
    /// 服务端原始 0 基段落索引（保留被去重标题段落前的序号，用于精准对齐 AudiobookTimepoint）.
    /// </summary>
    public int RawIndex { get; init; }

    /// <summary>
    /// 段落类型.
    /// </summary>
    public NovelParagraphKind Kind { get; init; } = NovelParagraphKind.Body;

    /// <summary>
    /// 段落纯文本.
    /// </summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>
    /// 段内样式区间.
    /// </summary>
    public IReadOnlyList<NovelInlineSpan> Spans { get; init; } = [];
}

/// <summary>
/// 结构化的小说章节文档.
/// </summary>
public sealed class NovelChapterDocument
{
    /// <summary>
    /// 小说 ID.
    /// </summary>
    public string NovelId { get; init; } = string.Empty;

    /// <summary>
    /// 章节 ID.
    /// </summary>
    public string ChapterId { get; init; } = string.Empty;

    /// <summary>
    /// 章节展示标题.
    /// </summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>
    /// 从 1 开始的章节序号.
    /// </summary>
    public int ChapterNumber { get; init; }

    /// <summary>
    /// 结构化正文段落列表（仅包含 Heading/Body，按 0 基顺序排列）.
    /// </summary>
    public IReadOnlyList<NovelParagraph> Paragraphs { get; init; } = [];

    /// <summary>
    /// 作者说/本章附言.
    /// </summary>
    public string AuthorSpeak { get; init; } = string.Empty;

    /// <summary>
    /// 正文字数统计.
    /// </summary>
    public int WordCount { get; init; }
}
