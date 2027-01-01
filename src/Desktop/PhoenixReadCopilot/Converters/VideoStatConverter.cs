using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Strings;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    public static string VideoPlayStatText(double count) =>
        FormatHelper.FormatCompactPlural(
            (long)count,
            Resources.VideoPlayStatSingularFormat,
            Resources.VideoPlayStatFormat
        );

    public static string VideoCommentStatText(double count) =>
        FormatHelper.FormatCompactPlural(
            (long)count,
            Resources.CommentCountSingularFormat,
            Resources.CommentCountFormat
        );

    public static string VideoHeatStatText(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? string.Empty
            : string.Format(Resources.VideoHeatStatFormat, text);

    public static string VideoDurationStatText(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? string.Empty
            : string.Format(Resources.VideoDurationStatFormat, text);

    public static string VideoPublishedTimeStatText(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? string.Empty
            : string.Format(Resources.PublishedTimeFormat, text);
}
