using PhoenixReadCopilot.Core.Enums;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    /// <summary>
    /// 清晰度偏好转换为可读文本.
    /// </summary>
    public static string VideoQualityToText(VideoQualityPreference quality) =>
        quality switch
        {
            VideoQualityPreference.P1080 => "1080P",
            VideoQualityPreference.P720 => "720P",
            VideoQualityPreference.P540 => "540P",
            VideoQualityPreference.P480 => "480P",
            VideoQualityPreference.P360 => "360P",
            _ => "1080P",
        };
}
