using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Strings;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    /// <summary>
    /// MPV 解码模式转换为可读文本.
    /// </summary>
    public static string MpvDecodeModeToText(MpvDecodeMode mode) =>
        mode switch
        {
            MpvDecodeMode.D3D11 => Resources.MpvDecodeD3D11,
            MpvDecodeMode.Nvdec => Resources.MpvDecodeNvdec,
            MpvDecodeMode.Vulkan => Resources.MpvDecodeVulkan,
            MpvDecodeMode.Software => Resources.MpvDecodeSoftware,
            MpvDecodeMode.Custom => Resources.MpvDecodeCustom,
            _ => Resources.MpvDecodeD3D11,
        };

    /// <summary>
    /// MPV 视频输出后端转换为可读文本.
    /// </summary>
    public static string MpvVideoOutputToText(MpvVideoOutputMode mode) =>
        mode switch
        {
            MpvVideoOutputMode.Gpu => Resources.MpvVideoOutputGpu,
            MpvVideoOutputMode.GpuNext => Resources.MpvVideoOutputGpuNext,
            _ => Resources.MpvVideoOutputGpu,
        };

    /// <summary>
    /// MPV 配置档转换为可读文本.
    /// </summary>
    public static string MpvProfileToText(MpvProfileMode mode) =>
        mode switch
        {
            MpvProfileMode.Fast => Resources.MpvProfileFast,
            MpvProfileMode.Default => Resources.MpvProfileDefault,
            MpvProfileMode.HighQuality => Resources.MpvProfileHighQuality,
            _ => Resources.MpvProfileFast,
        };

    /// <summary>
    /// MPV 精确跳转模式转换为可读文本.
    /// </summary>
    public static string MpvHrSeekToText(MpvHrSeekMode mode) =>
        mode switch
        {
            MpvHrSeekMode.Default => Resources.MpvHrSeekDefault,
            MpvHrSeekMode.Yes => Resources.MpvHrSeekYes,
            MpvHrSeekMode.No => Resources.MpvHrSeekNo,
            MpvHrSeekMode.Absolute => Resources.MpvHrSeekAbsolute,
            _ => Resources.MpvHrSeekDefault,
        };

    /// <summary>
    /// MPV 日志等级转换为可读文本.
    /// </summary>
    public static string MpvLogVerbosityToText(MpvLogVerbosity level) =>
        level switch
        {
            MpvLogVerbosity.None => Resources.MpvLogNone,
            MpvLogVerbosity.Fatal => Resources.MpvLogFatal,
            MpvLogVerbosity.Error => Resources.MpvLogError,
            MpvLogVerbosity.Warn => Resources.MpvLogWarn,
            MpvLogVerbosity.Info => Resources.MpvLogInfo,
            MpvLogVerbosity.V => Resources.MpvLogVerbose,
            MpvLogVerbosity.Debug => Resources.MpvLogDebug,
            _ => Resources.MpvLogWarn,
        };
}
