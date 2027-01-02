using System.Globalization;
using PhoenixReadCopilot.Strings;
using Windows.Globalization;

namespace PhoenixReadCopilot.Helpers;

internal static class FormatHelper
{
    private static readonly bool _isChineseCulture;

    static FormatHelper()
    {
        string lang =
            ApplicationLanguages.Languages.Count > 0
                ? ApplicationLanguages.Languages[0]
                : CultureInfo.CurrentUICulture.Name;
        _isChineseCulture = lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 格式化时长.
    /// </summary>
    /// <returns>时长文本，如 01:33.</returns>
    public static string FormatDuration(TimeSpan duration) =>
        duration.TotalHours >= 1
            ? duration.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture)
            : duration.ToString(@"mm\:ss", CultureInfo.InvariantCulture);

    /// <summary>
    /// 格式化数量（中文使用万/亿，英文等语言使用 K/M/B）.
    /// </summary>
    /// <returns>数量文本，如 233万 或 2.33M.</returns>
    public static string FormatCount(long count)
    {
        if (count < 0)
        {
            return string.Empty;
        }

        if (_isChineseCulture)
        {
            if (count >= 100_000_000)
            {
                string unit = Resources.Billion;
                return Math.Round(count / 100_000_000d, 2).ToString(CultureInfo.InvariantCulture)
                    + unit;
            }
            if (count >= 10_000)
            {
                string unit = Resources.TenThousands;
                return Math.Round(count / 10_000d, 2).ToString(CultureInfo.InvariantCulture) + unit;
            }

            return count.ToString(CultureInfo.InvariantCulture);
        }

        if (count >= 1_000_000_000)
        {
            return Math.Round(count / 1_000_000_000d, 2).ToString(CultureInfo.InvariantCulture)
                + "B";
        }
        if (count >= 1_000_000)
        {
            return Math.Round(count / 1_000_000d, 2).ToString(CultureInfo.InvariantCulture) + "M";
        }
        if (count >= 1_000)
        {
            return Math.Round(count / 1_000d, 2).ToString(CultureInfo.InvariantCulture) + "K";
        }

        return count.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// 按当前区域设置将 Unix 秒时间戳格式化为本地完整日期时间（精确到秒）.
    /// </summary>
    public static string FormatUnixSeconds(long unixSeconds)
    {
        if (unixSeconds <= 0)
        {
            return string.Empty;
        }

        return DateTimeOffset
            .FromUnixTimeSeconds(unixSeconds)
            .ToLocalTime()
            .ToString("G", CultureInfo.CurrentCulture);
    }

    /// <summary>
    /// 按单复数格式化文本（数量为 1 时使用单数格式）.
    /// </summary>
    public static string FormatPlural(long count, string singularFormat, string pluralFormat) =>
        string.Format(
            CultureInfo.InvariantCulture,
            count == 1 ? singularFormat : pluralFormat,
            count
        );

    /// <summary>
    /// 按原始数量选择单复数，再使用本地化缩写显示统计值.
    /// </summary>
    public static string FormatCompactPlural(
        long count,
        string singularFormat,
        string pluralFormat
    ) =>
        string.Format(
            CultureInfo.InvariantCulture,
            count == 1 ? singularFormat : pluralFormat,
            FormatCount(count)
        );
}
