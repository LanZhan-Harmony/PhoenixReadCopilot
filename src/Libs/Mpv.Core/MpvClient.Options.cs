using System.Globalization;
using Mpv.Core.Enums;
using Mpv.Core.Interop;

namespace Mpv.Core;

public sealed partial class MpvClient
{
    /// <summary>
    /// 设置视频输出类型.
    /// </summary>
    /// <param name="type">类型.</param>
    /// <returns><see cref="Task"/>.</returns>
    /// <exception cref="NotImplementedException">使用了未受支持的视频输出类型.</exception>
    public async Task SetVideoOutputAsync(VideoOutputType type)
    {
        MpvError errorCode = MpvError.Success;
        string output = type switch
        {
            VideoOutputType.Null => "null",
            VideoOutputType.Gpu => "gpu",
            VideoOutputType.GpuNext => "gpu-next",
            VideoOutputType.Direct3D => "direct3d",
            VideoOutputType.SDL => "sdl",
            _ => throw new NotImplementedException(),
        };
        await Task.Run(() => errorCode = MpvNative.SetOptionString(_handle, "vo", output));
        ThrowIfFailed(errorCode, "Mpv | set video output failed");
    }

    /// <summary>
    /// 设置 GPU API.
    /// </summary>
    /// <param name="type">API 类型.</param>
    /// <returns><see cref="Task"/>.</returns>
    /// <exception cref="NotImplementedException"></exception>
    public async Task SetGpuApiAsync(GpuApiType type)
    {
        MpvError errorCode = MpvError.Success;
        string api = type switch
        {
            GpuApiType.Auto => "auto",
            GpuApiType.OpenGL => "opengl",
            GpuApiType.Vulkan => "vulkan",
            GpuApiType.D3D11 => "d3d11",
            _ => throw new NotImplementedException(),
        };
        await Task.Run(() => errorCode = MpvNative.SetOptionString(_handle, "gpu-api", api));
        ThrowIfFailed(errorCode, "Mpv | set gpu-api failed");
    }

    /// <summary>
    /// 设置 GPU 后端类型.
    /// </summary>
    /// <param name="type">类型.</param>
    /// <returns><see cref="Task"/>.</returns>
    /// <exception cref="NotImplementedException"></exception>
    public async Task SetGpuContextAsync(GpuContextType type)
    {
        MpvError errorCode = MpvError.Success;
        string context = type switch
        {
            GpuContextType.Auto => "auto",
            GpuContextType.Windows => "win",
            GpuContextType.WindowsVulkan => "winvk",
            GpuContextType.Angle => "angle",
            GpuContextType.DxInterop => "dxinterop",
            GpuContextType.D3D11 => "d3d11",
            _ => throw new NotImplementedException(),
        };
        await Task.Run(() =>
            errorCode = MpvNative.SetOptionString(_handle, "gpu-context", context)
        );
        ThrowIfFailed(errorCode, "Mpv | set gpu-context failed");
    }

    /// <summary>
    /// 设置硬件解码类型.
    /// </summary>
    /// <returns><see cref="Task"/>.</returns>
    /// <exception cref="NotImplementedException"></exception>
    public async Task SetHardwareDecodeAsync(HardwareDecodeType type)
    {
        MpvError errorCode = MpvError.Success;
        string decode = type switch
        {
            HardwareDecodeType.Auto => "auto",
            HardwareDecodeType.None => "no",
            HardwareDecodeType.AutoUnsafe => "auto-unsafe",
            HardwareDecodeType.D3D11va => "d3d11va",
            HardwareDecodeType.D3D11vaCopy => "d3d11va-copy",
            HardwareDecodeType.Nvdec => "nvdec",
            HardwareDecodeType.NvdecCopy => "nvdec-copy",
            HardwareDecodeType.Vulkan => "vulkan",
            HardwareDecodeType.VulkanCopy => "vulkan-copy",
            HardwareDecodeType.Dxva2 => "dxva2",
            HardwareDecodeType.Dxva2Copy => "dxva2-copy",
            _ => throw new NotImplementedException(),
        };
        await Task.Run(() => errorCode = MpvNative.SetOptionString(_handle, "hwdec", decode));
        ThrowIfFailed(errorCode, "Mpv | set hwdec failed");
    }

    /// <summary>
    /// 设置HTTP请求头.
    /// </summary>
    /// <returns><see cref="Task"/>.</returns>
    public async Task SetHttpHeadersAsync(Dictionary<string, string> headers)
    {
        MpvError errorCode = MpvError.Success;
        string headerStr = string.Join('\n', headers.Select(p => $"{p.Key}: {p.Value}"));
        await Task.Run(() =>
            errorCode = MpvNative.SetOptionString(_handle, "http-header-fields", headerStr)
        );
        ThrowIfFailed(errorCode, "Mpv | set http-header-fields failed");
    }

    /// <summary>
    /// 设置截图输出目录.
    /// </summary>
    /// <param name="directory">目录路径.</param>
    /// <returns><see cref="Task"/>.</returns>
    public async Task SetScreenshotDirectoryAsync(string directory)
    {
        MpvError errorCode = MpvError.Success;
        await Task.Run(() =>
            errorCode = MpvNative.SetOptionString(_handle, "screenshot-dir", directory)
        );
        ThrowIfFailed(errorCode, "Mpv | set screenshot-dir failed");
    }

    /// <summary>
    /// 设置截图命名模板.
    /// </summary>
    /// <param name="template">命名模板</param>
    /// <returns><see cref="Task"/>.</returns>
    public async Task SetScreenshotTemplateAsync(string template = "mpv-shot%n")
    {
        MpvError errorCode = MpvError.Success;
        await Task.Run(() =>
            errorCode = MpvNative.SetOptionString(_handle, "screenshot-template", template)
        );
        ThrowIfFailed(errorCode, "Mpv | set screenshot-template failed");
    }

    /// <summary>
    /// 设置截图格式.
    /// </summary>
    /// <param name="format">文件格式.</param>
    /// <returns><see cref="Task"/>.</returns>
    public async Task SetScreenshotFormatAsync(ScreenshotFormat format)
    {
        string formatStr = format switch
        {
            ScreenshotFormat.Png => "png",
            ScreenshotFormat.Webp => "webp",
            ScreenshotFormat.Jxl => "jxl",
            ScreenshotFormat.Avif => "avif",
            _ => "jpg",
        };

        await SetStringOptionAsync(
            "screenshot-format",
            formatStr,
            "Mpv | set screenshot-format failed"
        );
    }

    /// <summary>
    /// 设置内置配置档（如 fast / high-quality / default）.
    /// </summary>
    public Task SetBuiltInProfileAsync(string profile) =>
        SetStringOptionAsync("profile", profile, "Mpv | set profile failed");

    /// <summary>
    /// 设置是否自动加载配置文件.
    /// </summary>
    public Task SetLoadAutoProfilesAsync(bool enable) =>
        SetStringOptionAsync(
            "load-auto-profiles",
            enable ? "yes" : "no",
            "Mpv | set load-auto-profiles failed"
        );

    /// <summary>
    /// 设置精确跳转模式（--hr-seek）.
    /// </summary>
    public Task SetHrSeekAsync(string mode) =>
        SetStringOptionAsync("hr-seek", mode, "Mpv | set hr-seek failed");

    /// <summary>
    /// 设置最大前向缓存大小（--demuxer-max-bytes）.
    /// </summary>
    public Task SetDemuxerMaxBytesAsync(string maxBytes) =>
        SetStringOptionAsync("demuxer-max-bytes", maxBytes, "Mpv | set demuxer-max-bytes failed");

    /// <summary>
    /// 设置最大后向缓存大小（--demuxer-max-back-bytes）.
    /// </summary>
    public Task SetDemuxerMaxBackBytesAsync(string maxBackBytes) =>
        SetStringOptionAsync(
            "demuxer-max-back-bytes",
            maxBackBytes,
            "Mpv | set demuxer-max-back-bytes failed"
        );

    /// <summary>
    /// 设置预读缓冲时长秒数（--demuxer-readahead-secs）.
    /// </summary>
    public Task SetDemuxerReadaheadSecondsAsync(int seconds) =>
        SetStringOptionAsync(
            "demuxer-readahead-secs",
            seconds.ToString(),
            "Mpv | set demuxer-readahead-secs failed"
        );

    /// <summary>
    /// 设置是否启用视频轨（--vid，设为 <c>false</c> 等价于 --vid=no，可禁用视频与内嵌封面图渲染）.
    /// </summary>
    public Task SetVideoEnabledAsync(bool enable) =>
        SetStringOptionAsync("vid", enable ? "auto" : "no", "Mpv | set vid failed");

    /// <summary>
    /// 设置是否在音频文件中显示内嵌封面图（--audio-display）.
    /// </summary>
    public Task SetAudioDisplayAsync(bool enable) =>
        SetStringOptionAsync(
            "audio-display",
            enable ? "embedded-first" : "no",
            "Mpv | set audio-display failed"
        );

    /// <summary>
    /// 设置音频独占模式（--audio-exclusive）.
    /// </summary>
    public Task SetAudioExclusiveAsync(bool enable) =>
        SetStringOptionAsync(
            "audio-exclusive",
            enable ? "yes" : "no",
            "Mpv | set audio-exclusive failed"
        );

    /// <summary>
    /// 设置 TLS 证书验证（--tls-verify）.
    /// </summary>
    public Task SetTlsVerifyAsync(bool enable) =>
        SetStringOptionAsync("tls-verify", enable ? "yes" : "no", "Mpv | set tls-verify failed");

    /// <summary>
    /// 设置网络读取超时时间（--network-timeout，单位：秒）.
    /// </summary>
    public Task SetNetworkTimeoutAsync(double seconds) =>
        SetStringOptionAsync(
            "network-timeout",
            Math.Max(0, seconds).ToString("0.###", CultureInfo.InvariantCulture),
            "Mpv | set network-timeout failed"
        );

    /// <summary>
    /// 设置是否自动创建同目录播放列表（--autocreate-playlist）.
    /// </summary>
    public Task SetAutoCreatePlaylistAsync(bool enable) =>
        SetStringOptionAsync(
            "autocreate-playlist",
            enable ? "filter" : "no",
            "Mpv | set autocreate-playlist failed"
        );

    private async Task SetStringOptionAsync(string optionName, string value, string errorMessage)
    {
        MpvError errorCode = MpvError.Success;
        await Task.Run(() => errorCode = MpvNative.SetOptionString(_handle, optionName, value));
        ThrowIfFailed(errorCode, errorMessage);
    }
}
