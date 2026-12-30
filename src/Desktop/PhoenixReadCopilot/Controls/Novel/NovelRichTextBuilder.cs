using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Reading;
using Windows.UI.Text;

namespace PhoenixReadCopilot.Controls.Novel;

/// <summary>
/// 纯无状态小说章节 RichTextBlock 排版构建器（分页与滚动共用）.
/// </summary>
internal static class NovelRichTextBuilder
{
    public static RichTextBlock Build(
        NovelChapterDocument doc,
        NovelReaderSettings settings,
        List<Paragraph>? recordedParagraphs,
        bool includeAuthorSpeak
    )
    {
        RichTextBlock rtb = new()
        {
            IsTextSelectionEnabled = true,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        Populate(rtb, doc, settings, recordedParagraphs, includeAuthorSpeak);
        return rtb;
    }

    public static void Populate(
        RichTextBlock rtb,
        NovelChapterDocument doc,
        NovelReaderSettings settings,
        List<Paragraph>? recordedParagraphs,
        bool includeAuthorSpeak
    )
    {
        rtb.Blocks.Clear();
        FontFamily fontFamily = !string.IsNullOrWhiteSpace(settings.FontFamily)
            ? new FontFamily(settings.FontFamily)
            : new FontFamily("Microsoft YaHei UI");
        double fontSize = Math.Clamp(settings.FontSize, 12, 48);
        double lineHeight = Math.Max(fontSize * 1.15, fontSize * settings.LineHeightMultiplier);
        FontWeight baseWeight = settings.IsBold ? FontWeights.SemiBold : FontWeights.Normal;
        TextAlignment alignment =
            settings.TextAlignment == NovelTextAlignment.Justify
                ? TextAlignment.Justify
                : TextAlignment.Left;
        double indentPx = Math.Max(0, settings.FirstLineIndentChars * fontSize);

        rtb.FontFamily = fontFamily;
        rtb.FontSize = fontSize;
        rtb.FontWeight = baseWeight;
        rtb.LineHeight = lineHeight;
        rtb.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;

        if (!string.IsNullOrWhiteSpace(doc.Title))
        {
            Paragraph titlePara = new()
            {
                FontSize = fontSize * 1.55,
                FontWeight = FontWeights.Bold,
                LineHeight = fontSize * 2.0,
                Margin = new Thickness(0, fontSize * 0.4, 0, fontSize * 1.1),
                TextAlignment = TextAlignment.Left,
            };
            titlePara.Inlines.Add(new Run { Text = doc.Title });
            rtb.Blocks.Add(titlePara);
        }

        foreach (NovelParagraph p in doc.Paragraphs)
        {
            Paragraph para = new()
            {
                TextAlignment =
                    p.Kind == NovelParagraphKind.Heading ? TextAlignment.Left : alignment,
                TextIndent = p.Kind == NovelParagraphKind.Heading ? 0 : indentPx,
                Margin = new Thickness(0, 0, 0, settings.ParagraphSpacing),
                LineHeight = lineHeight,
            };

            if (p.Kind == NovelParagraphKind.Heading)
            {
                para.FontSize = fontSize * 1.2;
                para.FontWeight = FontWeights.SemiBold;
                para.Margin = new Thickness(0, fontSize * 0.6, 0, settings.ParagraphSpacing);
            }

            AppendInlines(para, p);
            rtb.Blocks.Add(para);
            if (recordedParagraphs is not null)
            {
                recordedParagraphs.Add(para);
            }
        }

        if (includeAuthorSpeak && !string.IsNullOrWhiteSpace(doc.AuthorSpeak))
        {
            Paragraph noteHeader = new()
            {
                FontSize = fontSize * 0.92,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, fontSize * 1.1, 0, 4),
                TextAlignment = TextAlignment.Left,
            };
            noteHeader.Inlines.Add(new Run { Text = Strings.Resources.NovelAuthorSpeak });
            rtb.Blocks.Add(noteHeader);

            Paragraph noteBody = new()
            {
                FontSize = fontSize * 0.88,
                LineHeight = fontSize * 1.5,
                Margin = new Thickness(0, 0, 0, settings.ParagraphSpacing),
                TextAlignment = TextAlignment.Left,
            };
            noteBody.Inlines.Add(new Run { Text = doc.AuthorSpeak });
            rtb.Blocks.Add(noteBody);
        }
    }

    private static void AppendInlines(Paragraph target, NovelParagraph paragraph)
    {
        string text = paragraph.Text;
        if (paragraph.Spans.Count == 0)
        {
            target.Inlines.Add(new Run { Text = text });
            return;
        }

        int cursor = 0;
        foreach (NovelInlineSpan span in paragraph.Spans.OrderBy(s => s.Start))
        {
            if (span.Start > cursor)
            {
                target.Inlines.Add(new Run { Text = text[cursor..span.Start] });
            }

            int start = Math.Max(cursor, span.Start);
            int end = Math.Min(text.Length, span.Start + span.Length);
            if (end > start)
            {
                Run run = new() { Text = text[start..end] };
                if (span.IsBold)
                {
                    run.FontWeight = FontWeights.Bold;
                }

                if (span.IsItalic)
                {
                    run.FontStyle = FontStyle.Italic;
                }

                target.Inlines.Add(run);
                cursor = end;
            }
        }

        if (cursor < text.Length)
        {
            target.Inlines.Add(new Run { Text = text[cursor..] });
        }
    }
}
