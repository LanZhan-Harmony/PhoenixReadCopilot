using FluentIcons.Common;
using Microsoft.UI.Xaml;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Strings;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    public static string AudiobookBackgroundModeToText(AudiobookBackgroundMode mode) =>
        mode switch
        {
            AudiobookBackgroundMode.Gradient => Resources.AudiobookBackgroundGradient,
            AudiobookBackgroundMode.Blur => Resources.AudiobookBackgroundBlur,
            _ => Resources.AudiobookBackgroundSystem,
        };

    public static string AudiobookChapterCountText(int count) =>
        string.Format(Resources.AudiobookChapterCountFormat, count);

    public static string AudiobookSerialStatText(int count) =>
        count > 0
            ? FormatHelper.FormatPlural(
                count,
                Resources.ChapterCountSingularFormat,
                Resources.ChapterCountFormat
            )
            : string.Empty;

    public static string AudiobookDurationText(TimeSpan value)
    {
        if (value <= TimeSpan.Zero)
        {
            return "00:00";
        }

        return value.TotalHours >= 1
            ? $"{(int)value.TotalHours}:{value.Minutes:D2}:{value.Seconds:D2}"
            : $"{value.Minutes:D2}:{value.Seconds:D2}";
    }

    public static string AudiobookDurationSecondsStatText(int totalSeconds)
    {
        if (totalSeconds <= 0)
        {
            return string.Empty;
        }

        TimeSpan span = TimeSpan.FromSeconds(totalSeconds);
        return span.TotalHours >= 1
            ? string.Format(
                Resources.AudiobookDurationHoursFormat,
                (int)span.TotalHours,
                span.Minutes
            )
            : string.Format(
                Resources.AudiobookDurationMinutesFormat,
                Math.Max(1, (int)Math.Ceiling(span.TotalMinutes))
            );
    }

    public static string AudiobookToneDurationText(long durationMs)
    {
        if (durationMs <= 0)
        {
            return string.Empty;
        }

        return AudiobookDurationText(TimeSpan.FromMilliseconds(durationMs));
    }

    public static string ActiveListenerCountText(long count) =>
        string.Format(Resources.AudiobookListenStatFormat, LongCountToText(count));

    public static string AudiobookTotalListenStatText(long count) =>
        string.Format(Resources.AudiobookTotalListenStatFormat, LongCountToText(count));

    public static string AudiobookFavoriteButtonText(bool isFavorited) =>
        isFavorited ? Resources.AudiobookFavorited : Resources.AudiobookAddFavorite;

    public static string AudiobookPlayPauseTooltip(bool isPlaying) =>
        isPlaying ? Resources.Pause : Resources.Play;

    public static Symbol AudiobookPlayPauseSymbol(bool isPlaying) =>
        isPlaying ? Symbol.Pause : Symbol.Play;

    public static Symbol AudiobookVolumeSymbol(int volume, bool isMuted)
    {
        if (isMuted || volume <= 0)
        {
            return Symbol.SpeakerMute;
        }

        return volume < 50 ? Symbol.Speaker1 : Symbol.Speaker2;
    }

    public static string AudiobookSpeedText(double speed) => $"{speed:0.0}×";

    public static string AudiobookSubtitleMetaText(string bookTitle, string toneTitle)
    {
        if (string.IsNullOrWhiteSpace(bookTitle))
        {
            return toneTitle;
        }

        return string.IsNullOrWhiteSpace(toneTitle) ? bookTitle : $"{bookTitle} · {toneTitle}";
    }

    public static string AudiobookOrderText(bool isDescending) =>
        isDescending ? Resources.AudiobookOrderDescending : Resources.AudiobookOrderAscending;

    public static string AudiobookToggleNavColumnTooltip(bool isHidden) =>
        isHidden ? Resources.Show : Resources.Hide;

    public static string AudiobookCompactOverlayTooltip(bool isCompactOverlay) =>
        isCompactOverlay
            ? Resources.AudiobookExitCompactOverlay
            : Resources.AudiobookEnterCompactOverlay;

    public static string AudiobookFullWindowTooltip(bool isFullWindow) =>
        isFullWindow ? Resources.AudiobookExitFullWindow : Resources.AudiobookEnterFullWindow;

    public static string AudiobookExitHostModeTooltip(bool isCompactOverlay, bool isFullWindow)
    {
        if (isCompactOverlay)
        {
            return Resources.AudiobookExitCompactOverlay;
        }

        return isFullWindow ? Resources.AudiobookExitFullWindow : Resources.ExitFullScreen;
    }

    public static Symbol AudiobookExitHostModeSymbol(bool isCompactOverlay, bool isFullWindow)
    {
        if (isCompactOverlay)
        {
            return Symbol.PictureInPictureExit;
        }

        return isFullWindow ? Symbol.ContractUpRight : Symbol.FullScreenMinimize;
    }

    public static Visibility AudiobookToneBadgeVisibility(bool isUpgraded) =>
        isUpgraded ? Visibility.Visible : Visibility.Collapsed;

    public static string AudiobookScoreText(double score) =>
        score > 0
            ? score.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            : string.Empty;

    public static string AudiobookToneGenderIcon(ToneGender gender) =>
        gender switch
        {
            ToneGender.Male => "♂",
            ToneGender.Female => "♀",
            _ => string.Empty,
        };
}
