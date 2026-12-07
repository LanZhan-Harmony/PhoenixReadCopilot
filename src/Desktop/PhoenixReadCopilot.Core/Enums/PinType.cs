namespace PhoenixReadCopilot.Core.Enums;

/// <summary>
/// 固定内容类型.
/// </summary>
public enum PinType
{
    /// <summary>
    /// 用户/创作者/演员.
    /// </summary>
    User = 0,

    /// <summary>
    /// 短剧.
    /// </summary>
    Drama = 1,

    /// <summary>
    /// 视频合集.
    /// </summary>
    VideoAlbum = 2,

    /// <summary>
    /// 独立短视频.
    /// </summary>
    ShortVideo = 3,

    /// <summary>
    /// 图文/动态.
    /// </summary>
    Post = 4,

    /// <summary>
    /// 书籍（小说与漫画统一，当前预留）.
    /// </summary>
    Book = 5,

    /// <summary>
    /// 有声书（当前预留）.
    /// </summary>
    Audiobook = 6,
}
