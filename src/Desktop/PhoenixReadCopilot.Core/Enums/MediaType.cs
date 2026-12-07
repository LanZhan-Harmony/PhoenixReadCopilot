namespace PhoenixReadCopilot.Core.Enums;

/// <summary>
/// 媒体与离线下载资源类型.
/// </summary>
public enum MediaType
{
    /// <summary>
    /// 短剧.
    /// </summary>
    Drama = 0,

    /// <summary>
    /// 单个视频.
    /// </summary>
    ShortVideo = 1,

    /// <summary>
    /// 合集.
    /// </summary>
    VideoAlbum = 2,

    /// <summary>
    /// 图文（当前预留）.
    /// </summary>
    Post = 3,

    /// <summary>
    /// 小说（下载拆分子目录，当前预留）.
    /// </summary>
    Novel = 4,

    /// <summary>
    /// 漫画（下载拆分子目录，当前预留）.
    /// </summary>
    Comic = 5,

    /// <summary>
    /// 有声书（当前预留）.
    /// </summary>
    Audiobook = 6,
}
