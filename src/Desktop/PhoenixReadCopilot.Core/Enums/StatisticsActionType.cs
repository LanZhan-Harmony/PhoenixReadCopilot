namespace PhoenixReadCopilot.Core.Enums;

/// <summary>
/// 统计计数动作类型.
/// </summary>
public enum StatisticsActionType
{
    /// <summary>
    /// 点赞.
    /// </summary>
    Like = 0,

    /// <summary>
    /// 收藏.
    /// </summary>
    Favorite = 1,

    /// <summary>
    /// 关注.
    /// </summary>
    Follow = 2,

    /// <summary>
    /// 预约剧集.
    /// </summary>
    Reservation = 3,

    /// <summary>
    /// 分享.
    /// </summary>
    Share = 4,

    /// <summary>
    /// 发送弹幕.
    /// </summary>
    DanmakuSent = 5,

    /// <summary>
    /// 发表评论或回复.
    /// </summary>
    CommentSent = 6,

    /// <summary>
    /// 发表剧评.
    /// </summary>
    DramaReviewSent = 7,

    /// <summary>
    /// 完成下载.
    /// </summary>
    DownloadCompleted = 8,

    /// <summary>
    /// 播放器截图.
    /// </summary>
    Screenshot = 9,
}
