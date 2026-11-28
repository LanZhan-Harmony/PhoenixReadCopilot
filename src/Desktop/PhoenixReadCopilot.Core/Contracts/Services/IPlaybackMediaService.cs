using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 播放媒体源服务接口（统一管理短剧与短视频媒体地址解析、子目录隔离持久化缓存与失效刷新）.
/// </summary>
public interface IPlaybackMediaService
{
    /// <summary>
    /// 解析并获取短剧分集的播放媒体列表（按清晰度从高到低排序）.
    /// </summary>
    Task<IReadOnlyList<PlaybackMedia>> ResolveDramaMediaAsync(
        string dramaId,
        string videoId,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 解析并获取独立短视频或合集子视频的播放媒体列表（按清晰度从高到低排序）.
    /// </summary>
    Task<IReadOnlyList<PlaybackMedia>> ResolveShortVideoMediaAsync(
        string videoId,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 使指定短剧分集或整部短剧的本地媒体缓存失效.
    /// </summary>
    Task InvalidateDramaCacheAsync(string dramaId, string? videoId = null);

    /// <summary>
    /// 使指定短视频或合集子视频的本地媒体缓存失效.
    /// </summary>
    Task InvalidateShortVideoCacheAsync(string videoId);
}
