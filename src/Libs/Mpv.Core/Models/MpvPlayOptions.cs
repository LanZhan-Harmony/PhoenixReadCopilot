namespace Mpv.Core.Models;

/// <summary>
/// MPV 播放选项.
/// </summary>
public sealed class MpvPlayOptions
{
    /// <summary>
    /// 播放窗口句柄.
    /// </summary>
    public nint? WindowHandle { get; set; }

    /// <summary>
    /// 起始位置.
    /// </summary>
    public double? StartPosition { get; set; }

    /// <summary>
    /// 初始音量.
    /// </summary>
    public double? InitialVolume { get; set; }

    /// <summary>
    /// 初始播放速度.
    /// </summary>
    public double? InitialSpeed { get; set; }

    /// <summary>
    /// 请求头，通常用于鉴权.
    /// </summary>
    public Dictionary<string, string>? HttpHeaders { get; set; }

    /// <summary>
    /// User agent，最好单独设置而不是合并在 HttpHeaders 属性中.
    /// </summary>
    public string? UserAgent { get; set; }

    /// <summary>
    /// 启用 Cookies.
    /// </summary>
    public bool? EnableCookies { get; set; }

    /// <summary>
    /// 启用 ytdl.
    /// </summary>
    public bool? EnableYtdl { get; set; }

    /// <summary>
    /// 附加音轨 URL.
    /// </summary>
    public string? ExtraAudioUrl { get; set; }

    /// <summary>
    /// 自定义 Referer.
    /// </summary>
    public string? Referer { get; set; }

    /// <summary>
    /// 起播时是否保持暂停.
    /// </summary>
    public bool? StartPaused { get; set; }

    /// <summary>
    /// 是否启用视频轨（设为 <c>false</c> 时仅以文件级选项下发 <c>vid=no</c>，不解码视频或内嵌封面图且不影响全局设置）.
    /// </summary>
    public bool? EnableVideo { get; set; }

    /// <summary>
    /// CENC 解密密钥.
    /// </summary>
    public string? DecryptionKey { get; set; }
}
