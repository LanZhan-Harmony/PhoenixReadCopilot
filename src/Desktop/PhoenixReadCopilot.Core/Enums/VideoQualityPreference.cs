namespace PhoenixReadCopilot.Core.Enums;

/// <summary>
/// 清晰度偏好枚举（按短边分辨率）.
/// </summary>
public enum VideoQualityPreference
{
    /// <summary>
    /// 1080P 超清.
    /// </summary>
    P1080 = 1080,

    /// <summary>
    /// 720P 高清.
    /// </summary>
    P720 = 720,

    /// <summary>
    /// 540P 准高清.
    /// </summary>
    P540 = 540,

    /// <summary>
    /// 480P 标清.
    /// </summary>
    P480 = 480,

    /// <summary>
    /// 360P 流畅.
    /// </summary>
    P360 = 360,
}
