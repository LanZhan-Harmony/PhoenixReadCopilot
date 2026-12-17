namespace PhoenixReadCopilot.Core.Enums;

/// <summary>
/// MPV 解码与硬件加速模式.
/// </summary>
public enum MpvDecodeMode
{
    /// <summary>
    /// D3D11 硬件解码（零拷贝）.
    /// </summary>
    D3D11,

    /// <summary>
    /// NVIDIA NVDEC 硬件解码.
    /// </summary>
    Nvdec,

    /// <summary>
    /// Vulkan 硬件解码.
    /// </summary>
    Vulkan,

    /// <summary>
    /// 纯软件解码.
    /// </summary>
    Software,

    /// <summary>
    /// 自定义 mpv.conf 配置文件.
    /// </summary>
    Custom,
}

/// <summary>
/// MPV 视频输出渲染后端.
/// </summary>
public enum MpvVideoOutputMode
{
    /// <summary>
    /// 经典 GPU 渲染（省电推荐）.
    /// </summary>
    Gpu,

    /// <summary>
    /// 现代 libplacebo 渲染管线（--vo=gpu-next）.
    /// </summary>
    GpuNext,
}

/// <summary>
/// MPV 内置画质/性能配置档.
/// </summary>
public enum MpvProfileMode
{
    /// <summary>
    /// 快速低功耗（--profile=fast）.
    /// </summary>
    Fast,

    /// <summary>
    /// 默认配置（--profile=default）.
    /// </summary>
    Default,

    /// <summary>
    /// 高画质（--profile=high-quality）.
    /// </summary>
    HighQuality,
}

/// <summary>
/// MPV 精确跳转模式（--hr-seek）.
/// </summary>
public enum MpvHrSeekMode
{
    Default,
    Yes,
    No,
    Absolute,
}

/// <summary>
/// MPV 日志等级.
/// </summary>
public enum MpvLogVerbosity
{
    None,
    Fatal,
    Error,
    Warn,
    Info,
    V,
    Debug,
}
