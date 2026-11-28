using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 弹幕服务契约，支持短剧分集、独立短视频与视频合集子视频弹幕的拉取、发送与互动操作.
/// </summary>
public interface IDanmakuService
{
    /// <summary>
    /// 获取短剧分集在指定时间窗口内的弹幕.
    /// </summary>
    Task<DanmakuPage> GetDramaEpisodeDanmakuAsync(
        string dramaId,
        string videoId,
        long startMs = 0,
        long durationMs = 3600000,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取独立短视频或视频合集分集在指定时间窗口内的弹幕.
    /// </summary>
    Task<DanmakuPage> GetShortVideoDanmakuAsync(
        string videoId,
        long startMs = 0,
        long durationMs = 3600000,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 为短剧分集发送一条弹幕（需要登录）.
    /// </summary>
    Task<DanmakuItem> SendDramaEpisodeDanmakuAsync(
        string dramaId,
        string videoId,
        string text,
        long offsetMs = 0,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 为独立短视频或视频合集分集发送一条弹幕（需要登录）.
    /// </summary>
    Task<DanmakuItem> SendShortVideoDanmakuAsync(
        string videoId,
        string text,
        long offsetMs = 0,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 点赞或取消点赞弹幕.
    /// </summary>
    Task<PhoenixOperationResult> SetDanmakuLikeAsync(
        string commentId,
        string videoId,
        bool active = true,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 删除一条自己发送的弹幕.
    /// </summary>
    Task<PhoenixOperationResult> DeleteDanmakuAsync(
        string commentId,
        string videoId,
        CancellationToken cancellationToken = default
    );
}
