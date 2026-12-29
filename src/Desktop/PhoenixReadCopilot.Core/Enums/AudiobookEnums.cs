namespace PhoenixReadCopilot.Core.Enums;

/// <summary>
/// 有声听书舞台背景模式.
/// </summary>
public enum AudiobookBackgroundMode
{
    /// <summary>
    /// 跟随系统透明材质（默认）.
    /// </summary>
    System = 0,

    /// <summary>
    /// 封面八叉树取色渐变.
    /// </summary>
    Gradient = 1,

    /// <summary>
    /// 封面高斯模糊.
    /// </summary>
    Blur = 2,
}

/// <summary>
/// 有声听书右侧栏标签类型.
/// </summary>
public enum AudiobookSectionType
{
    Catalog = 0,
    Info = 1,
    Tone = 2,
    NarratorOthers = 3,
    Recommended = 4,
}
