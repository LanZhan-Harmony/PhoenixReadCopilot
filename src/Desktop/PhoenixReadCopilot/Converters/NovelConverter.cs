using FluentIcons.Common;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Strings;
using Windows.UI;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    public static string NovelReaderModeToText(NovelReaderMode mode) =>
        mode switch
        {
            NovelReaderMode.Paged => Resources.NovelModePaged,
            NovelReaderMode.Scroll => Resources.NovelModeScroll,
            _ => Resources.NovelModePaged,
        };

    public static string NovelColumnLayoutToText(NovelColumnLayout layout) =>
        layout switch
        {
            NovelColumnLayout.Auto => Resources.Automatic,
            NovelColumnLayout.Single => Resources.NovelColumnSingle,
            NovelColumnLayout.Double => Resources.NovelColumnDouble,
            _ => Resources.Automatic,
        };

    public static string NovelPageTransitionToText(NovelPageTransition transition) =>
        transition switch
        {
            NovelPageTransition.Slide => Resources.NovelTransitionSlide,
            NovelPageTransition.Fade => Resources.NovelTransitionFade,
            NovelPageTransition.None => Resources.NovelTransitionNone,
            _ => Resources.NovelTransitionSlide,
        };

    public static string NovelTextAlignmentToText(NovelTextAlignment alignment) =>
        alignment switch
        {
            NovelTextAlignment.Justify => Resources.NovelAlignJustify,
            NovelTextAlignment.Left => Resources.NovelAlignLeft,
            _ => Resources.NovelAlignJustify,
        };

    public static string NovelThemePresetToText(NovelThemePreset preset) =>
        preset switch
        {
            NovelThemePreset.System => Resources.NovelThemeTransparent,
            NovelThemePreset.Parchment => Resources.NovelThemeParchment,
            NovelThemePreset.Mint => Resources.NovelThemeMint,
            NovelThemePreset.Sepia => Resources.NovelThemeSepia,
            NovelThemePreset.Dark => Resources.NovelThemeDark,
            NovelThemePreset.White => Resources.NovelThemeWhite,
            NovelThemePreset.Custom => Resources.NovelThemeCustom,
            _ => Resources.NovelThemeTransparent,
        };

    public static string NovelFavoriteButtonText(bool isFavorited) =>
        isFavorited ? Resources.InBookshelf : Resources.AddToBookshelf;

    public static string NovelTotalChapterCountText(int count) =>
        FormatHelper.FormatPlural(
            count,
            Resources.TotalChapterCountSingularFormat,
            Resources.TotalChapterCountFormat
        );

    public static string NovelWordStatText(long wordCount) =>
        wordCount > 0
            ? FormatHelper.FormatCompactPlural(
                wordCount,
                Resources.NovelTotalWordCountSingularFormat,
                Resources.NovelTotalWordCountFormat
            )
            : string.Empty;

    public static string ActiveReaderCountText(long readCount) =>
        readCount > 0
            ? string.Format(Resources.NovelReadCountFormat, FormatHelper.FormatCount(readCount))
            : string.Empty;

    public static string NovelSerialStatText(int count) =>
        count > 0
            ? FormatHelper.FormatPlural(
                count,
                Resources.ChapterCountSingularFormat,
                Resources.ChapterCountFormat
            )
            : string.Empty;

    public static string NovelScoreText(double score) =>
        score > 0 ? score.ToString("0.0") : string.Empty;

    public static string PublishedTimeText(long unixSeconds)
    {
        string formatted = FormatHelper.FormatUnixSeconds(unixSeconds);
        return string.IsNullOrEmpty(formatted)
            ? string.Empty
            : string.Format(Resources.PublishedTimeFormat, formatted);
    }

    public static string UpdatedTimeText(long unixSeconds)
    {
        string formatted = FormatHelper.FormatUnixSeconds(unixSeconds);
        return string.IsNullOrEmpty(formatted)
            ? string.Empty
            : string.Format(Resources.UpdatedTimeFormat, formatted);
    }

    public static Symbol NovelExitHostModeSymbol(bool isCompactOverlay, bool isFullWindow) =>
        isCompactOverlay ? CompactOverlaySymbol(true)
        : isFullWindow ? FullWindowSymbol(true)
        : FullScreenSymbol(true);

    public static string NovelExitHostModeTooltip(bool isCompactOverlay, bool isFullWindow) =>
        isCompactOverlay ? Resources.ExitCompactOverlay
        : isFullWindow ? Resources.ExitFullWindow
        : Resources.ExitFullScreen;

    public static Color ArgbUintToColor(uint argb) =>
        Color.FromArgb(
            (byte)((argb >> 24) & 0xFF),
            (byte)((argb >> 16) & 0xFF),
            (byte)((argb >> 8) & 0xFF),
            (byte)(argb & 0xFF)
        );
}
