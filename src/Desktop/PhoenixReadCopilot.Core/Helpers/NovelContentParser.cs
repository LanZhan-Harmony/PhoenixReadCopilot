using System.Net;
using System.Text;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Models.Reading;

namespace PhoenixReadCopilot.Core.Helpers;

/// <summary>
/// 将小说章节 XHTML/纯文本解析为结构化段落文档（纯托管、无正则、兼容 NativeAOT）.
/// </summary>
public static class NovelContentParser
{
    /// <summary>
    /// 解析章节正文为结构化文档.
    /// </summary>
    public static NovelChapterDocument Parse(
        NovelChapterContent content,
        NovelChapter? chapterMeta = null
    )
    {
        ArgumentNullException.ThrowIfNull(content);

        int chapterNumber = chapterMeta?.ChapterNumber ?? 0;
        string rawTitle = !string.IsNullOrWhiteSpace(content.Title)
            ? content.Title
            : chapterMeta?.Title ?? string.Empty;
        string displayTitle = FormatChapterDisplayTitle(chapterNumber, rawTitle);

        List<NovelParagraph> paragraphs = [];
        if (!string.IsNullOrWhiteSpace(content.HtmlContent))
        {
            ParseHtmlIntoParagraphs(content.HtmlContent, paragraphs);
        }

        if (paragraphs.Count == 0 && !string.IsNullOrWhiteSpace(content.Content))
        {
            ParsePlainTextIntoParagraphs(content.Content, paragraphs);
        }

        // 若首段与章节标题重复，移除首段以避免正文出现双标题，同时记录原始段落偏移供有声时间轴对齐
        int rawParagraphOffset = 0;
        if (paragraphs.Count > 0 && IsDuplicateTitle(paragraphs[0].Text, rawTitle, displayTitle))
        {
            paragraphs.RemoveAt(0);
            rawParagraphOffset = 1;
        }

        // 重新规范 0 基段落索引并统计字数
        int wordCount = 0;
        List<NovelParagraph> normalized = [with(paragraphs.Count)];
        for (int i = 0; i < paragraphs.Count; i++)
        {
            NovelParagraph p = paragraphs[i];
            wordCount += p.Text.Length;
            normalized.Add(
                new NovelParagraph
                {
                    Index = i,
                    RawIndex = i + rawParagraphOffset,
                    Kind = p.Kind,
                    Text = p.Text,
                    Spans = p.Spans,
                }
            );
        }

        return new NovelChapterDocument
        {
            NovelId = content.NovelId,
            ChapterId = content.Id,
            Title = displayTitle,
            ChapterNumber = chapterNumber,
            Paragraphs = normalized,
            AuthorSpeak = content.AuthorSpeak?.Trim() ?? string.Empty,
            WordCount = chapterMeta is { WordCount: > 0 } ? chapterMeta.WordCount : wordCount,
        };
    }

    /// <summary>
    /// 格式化章节展示标题（若原标题已包含章节序号则不重复拼接）.
    /// </summary>
    public static string FormatChapterDisplayTitle(int chapterNumber, string? rawTitle)
    {
        string trimmed = rawTitle?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(trimmed))
        {
            return chapterNumber > 0 ? $"第{chapterNumber}章" : string.Empty;
        }

        if (chapterNumber <= 0)
        {
            return trimmed;
        }

        if (
            trimmed.StartsWith('第')
            || trimmed.StartsWith("Chapter", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("序", StringComparison.Ordinal)
            || trimmed.StartsWith("楔子", StringComparison.Ordinal)
            || trimmed.StartsWith("番外", StringComparison.Ordinal)
            || trimmed.StartsWith("尾声", StringComparison.Ordinal)
            || trimmed.StartsWith("后记", StringComparison.Ordinal)
            || trimmed.StartsWith("引子", StringComparison.Ordinal)
        )
        {
            return trimmed;
        }

        return $"第{chapterNumber}章 {trimmed}";
    }

    private static bool IsDuplicateTitle(
        string firstParagraph,
        string rawTitle,
        string displayTitle
    )
    {
        string p = NormalizeTitleComparable(firstParagraph);
        if (string.IsNullOrEmpty(p))
        {
            return false;
        }

        string r = NormalizeTitleComparable(rawTitle);
        string d = NormalizeTitleComparable(displayTitle);
        return (!string.IsNullOrEmpty(r) && string.Equals(p, r, StringComparison.OrdinalIgnoreCase))
            || (
                !string.IsNullOrEmpty(d) && string.Equals(p, d, StringComparison.OrdinalIgnoreCase)
            );
    }

    private static string NormalizeTitleComparable(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        StringBuilder sb = new(text.Length);
        foreach (char c in text)
        {
            if (!char.IsWhiteSpace(c))
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }

    private static void ParsePlainTextIntoParagraphs(string plainText, List<NovelParagraph> output)
    {
        string normalized = plainText
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');
        string[] lines = normalized.Split('\n');
        foreach (string line in lines)
        {
            string trimmed = TrimParagraphWhitespace(line);
            if (trimmed.Length == 0)
            {
                continue;
            }

            output.Add(
                new NovelParagraph
                {
                    Index = output.Count,
                    Kind = NovelParagraphKind.Body,
                    Text = trimmed,
                }
            );
        }
    }

    private static void ParseHtmlIntoParagraphs(string html, List<NovelParagraph> output)
    {
        StringBuilder buffer = new(256);
        List<NovelInlineSpan> spans = [];
        int boldDepth = 0;
        int italicDepth = 0;
        bool inIgnoredTag = false;
        string ignoredTagName = string.Empty;
        NovelParagraphKind currentKind = NovelParagraphKind.Body;
        int boldStart = -1;
        int italicStart = -1;

        void FlushParagraph()
        {
            if (buffer.Length == 0)
            {
                spans.Clear();
                boldStart = boldDepth > 0 ? 0 : -1;
                italicStart = italicDepth > 0 ? 0 : -1;
                return;
            }

            if (boldStart >= 0 && buffer.Length > boldStart)
            {
                spans.Add(new NovelInlineSpan(boldStart, buffer.Length - boldStart, true, false));
            }

            if (italicStart >= 0 && buffer.Length > italicStart)
            {
                spans.Add(
                    new NovelInlineSpan(italicStart, buffer.Length - italicStart, false, true)
                );
            }

            string raw = buffer.ToString();
            int leading = 0;
            while (leading < raw.Length && IsTrimChar(raw[leading]))
            {
                leading++;
            }

            int trailing = raw.Length;
            while (trailing > leading && IsTrimChar(raw[trailing - 1]))
            {
                trailing--;
            }

            if (trailing > leading)
            {
                string text = raw[leading..trailing];
                List<NovelInlineSpan> adjustedSpans = [];
                foreach (NovelInlineSpan span in spans)
                {
                    int start = Math.Max(0, span.Start - leading);
                    int end = Math.Min(text.Length, span.Start + span.Length - leading);
                    if (end > start)
                    {
                        adjustedSpans.Add(
                            new NovelInlineSpan(start, end - start, span.IsBold, span.IsItalic)
                        );
                    }
                }

                output.Add(
                    new NovelParagraph
                    {
                        Index = output.Count,
                        Kind = currentKind,
                        Text = text,
                        Spans = adjustedSpans,
                    }
                );
            }

            buffer.Clear();
            spans.Clear();
            currentKind = NovelParagraphKind.Body;
            boldStart = boldDepth > 0 ? 0 : -1;
            italicStart = italicDepth > 0 ? 0 : -1;
        }

        int i = 0;
        while (i < html.Length)
        {
            char c = html[i];
            if (c == '<')
            {
                int close = html.IndexOf('>', i + 1);
                if (close < 0)
                {
                    break;
                }

                ReadOnlySpan<char> tagInner = html.AsSpan(i + 1, close - i - 1).Trim();
                bool isClosing = tagInner.StartsWith('/');
                if (isClosing)
                {
                    tagInner = tagInner[1..].TrimStart();
                }

                bool isSelfClosing = tagInner.EndsWith('/');
                int nameEnd = 0;
                while (
                    nameEnd < tagInner.Length
                    && !char.IsWhiteSpace(tagInner[nameEnd])
                    && tagInner[nameEnd] != '/'
                )
                {
                    nameEnd++;
                }

                ReadOnlySpan<char> tagName = tagInner[..nameEnd];
                if (inIgnoredTag)
                {
                    if (
                        isClosing
                        && tagName.Equals(ignoredTagName, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        inIgnoredTag = false;
                        ignoredTagName = string.Empty;
                    }
                }
                else if (
                    !isClosing
                    && !isSelfClosing
                    && (
                        tagName.Equals("head", StringComparison.OrdinalIgnoreCase)
                        || tagName.Equals("style", StringComparison.OrdinalIgnoreCase)
                        || tagName.Equals("script", StringComparison.OrdinalIgnoreCase)
                        || tagName.Equals("title", StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    inIgnoredTag = true;
                    ignoredTagName = tagName.ToString();
                }
                else if (tagName.Equals("br", StringComparison.OrdinalIgnoreCase))
                {
                    FlushParagraph();
                }
                else if (IsHeadingTag(tagName))
                {
                    if (isClosing)
                    {
                        FlushParagraph();
                    }
                    else
                    {
                        FlushParagraph();
                        currentKind = NovelParagraphKind.Heading;
                    }
                }
                else if (IsBlockTag(tagName))
                {
                    FlushParagraph();
                }
                else if (
                    tagName.Equals("b", StringComparison.OrdinalIgnoreCase)
                    || tagName.Equals("strong", StringComparison.OrdinalIgnoreCase)
                )
                {
                    if (!isClosing && !isSelfClosing)
                    {
                        if (boldDepth == 0)
                        {
                            boldStart = buffer.Length;
                        }

                        boldDepth++;
                    }
                    else if (isClosing && boldDepth > 0)
                    {
                        boldDepth--;
                        if (boldDepth == 0 && boldStart >= 0)
                        {
                            int len = buffer.Length - boldStart;
                            if (len > 0)
                            {
                                spans.Add(new NovelInlineSpan(boldStart, len, true, false));
                            }

                            boldStart = -1;
                        }
                    }
                }
                else if (
                    tagName.Equals("i", StringComparison.OrdinalIgnoreCase)
                    || tagName.Equals("em", StringComparison.OrdinalIgnoreCase)
                )
                {
                    if (!isClosing && !isSelfClosing)
                    {
                        if (italicDepth == 0)
                        {
                            italicStart = buffer.Length;
                        }

                        italicDepth++;
                    }
                    else if (isClosing && italicDepth > 0)
                    {
                        italicDepth--;
                        if (italicDepth == 0 && italicStart >= 0)
                        {
                            int len = buffer.Length - italicStart;
                            if (len > 0)
                            {
                                spans.Add(new NovelInlineSpan(italicStart, len, false, true));
                            }

                            italicStart = -1;
                        }
                    }
                }

                i = close + 1;
                continue;
            }

            if (!inIgnoredTag)
            {
                if (c == '&')
                {
                    int semi = html.IndexOf(';', i + 1);
                    if (semi > i && semi - i <= 12)
                    {
                        string entity = html[i..(semi + 1)];
                        string decoded = WebUtility.HtmlDecode(entity);
                        buffer.Append(decoded);
                        i = semi + 1;
                        continue;
                    }
                }

                if (c is '\r' or '\n')
                {
                    // 忽略标签内的源码换行
                    i++;
                    continue;
                }

                buffer.Append(c);
            }

            i++;
        }

        FlushParagraph();
    }

    private static bool IsHeadingTag(ReadOnlySpan<char> tagName) =>
        tagName.Equals("h1", StringComparison.OrdinalIgnoreCase)
        || tagName.Equals("h2", StringComparison.OrdinalIgnoreCase)
        || tagName.Equals("h3", StringComparison.OrdinalIgnoreCase);

    private static bool IsBlockTag(ReadOnlySpan<char> tagName) =>
        tagName.Equals("p", StringComparison.OrdinalIgnoreCase)
        || tagName.Equals("div", StringComparison.OrdinalIgnoreCase)
        || tagName.Equals("section", StringComparison.OrdinalIgnoreCase)
        || tagName.Equals("blockquote", StringComparison.OrdinalIgnoreCase);

    private static string TrimParagraphWhitespace(string line)
    {
        int start = 0;
        while (start < line.Length && IsTrimChar(line[start]))
        {
            start++;
        }

        int end = line.Length;
        while (end > start && IsTrimChar(line[end - 1]))
        {
            end--;
        }

        return end > start ? line[start..end] : string.Empty;
    }

    private static bool IsTrimChar(char c) =>
        char.IsWhiteSpace(c) || c == '\u3000' || c == '\u00A0';
}
