using Microsoft.UI.Xaml;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Strings;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    public static string ComicWidthModeToText(ComicWidthMode mode) =>
        mode switch
        {
            ComicWidthMode.FitWidth => Resources.ComicWidthFit,
            ComicWidthMode.CustomPercent => Resources.ComicWidthPercent,
            ComicWidthMode.MaxPixelWidth => Resources.ComicWidthMaxPixel,
            _ => Resources.ComicWidthFit,
        };

    public static string ComicCanvasThemeToText(ComicCanvasTheme theme) =>
        theme switch
        {
            ComicCanvasTheme.System => Resources.ComicCanvasSystem,
            ComicCanvasTheme.Light => Resources.ComicCanvasLight,
            ComicCanvasTheme.Dark => Resources.ComicCanvasDark,
            ComicCanvasTheme.Black => Resources.ComicCanvasBlack,
            ComicCanvasTheme.Custom => Resources.ComicCanvasCustom,
            _ => Resources.ComicCanvasSystem,
        };

    public static string ComicWheelScrollSpeedText(double speed) => $"{speed:0.#}×";

    public static string ComicFavoriteButtonText(bool isFavorited) =>
        isFavorited ? Resources.InBookshelf : Resources.AddToBookshelf;

    public static string ComicTotalChapterCountText(int count) =>
        FormatHelper.FormatPlural(
            count,
            Resources.ComicChapterCountSingularFormat,
            Resources.ComicChapterCountFormat
        );

    public static string ComicSerialStatText(int count) =>
        count > 0
            ? FormatHelper.FormatPlural(
                count,
                Resources.ComicChapterCountCompactSingularFormat,
                Resources.ComicChapterCountCompactFormat
            )
            : string.Empty;

    public static string TotalReadCountText(long totalReadCount) =>
        totalReadCount > 0
            ? FormatHelper.FormatCompactPlural(
                totalReadCount,
                Resources.ComicTotalReadCountSingularFormat,
                Resources.ComicTotalReadCountFormat
            )
            : string.Empty;

    public static string ComicFavoriteStatText(long favoriteCount) =>
        favoriteCount > 0
            ? FormatHelper.FormatCompactPlural(
                favoriteCount,
                Resources.ComicFavoriteCountSingularFormat,
                Resources.ComicFavoriteCountFormat
            )
            : string.Empty;

    public static string ComicWidthPercentText(double percent) => $"{percent:0}%";

    public static string ComicNightDimText(double opacity) => $"{opacity * 100d:0}%";

    public static string ComicBookmarkPageText(int imageIndex, int imageCount) =>
        imageCount > 0
            ? string.Format(Resources.ComicPageIndexFormat, imageIndex + 1, imageCount)
            : string.Empty;

    public static Visibility ComicWidthPercentVisibility(ComicWidthMode mode) =>
        mode == ComicWidthMode.CustomPercent ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility ComicWidthMaxPixelVisibility(ComicWidthMode mode) =>
        mode == ComicWidthMode.MaxPixelWidth ? Visibility.Visible : Visibility.Collapsed;
}
