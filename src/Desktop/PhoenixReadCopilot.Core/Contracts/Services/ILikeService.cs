using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 点赞服务契约，支持短剧分集、独立短视频/合集子视频及图文帖子的在线与本地同步点赞.
/// </summary>
public interface ILikeService
{
    /// <summary>
    /// 点赞状态发生变更事件.
    /// </summary>
    event EventHandler? LikeChanged;

    /// <summary>
    /// 同步检查指定短剧的特定单集是否已点赞.
    /// </summary>
    bool IsLiked(string dramaId, string videoId);

    /// <summary>
    /// 同步检查指定内容是否已点赞（短视频或图文帖子）.
    /// </summary>
    bool IsLiked(string id, LikeType type);

    /// <summary>
    /// 异步检查指定短剧的特定单集是否已点赞.
    /// </summary>
    Task<bool> IsLikedAsync(
        string dramaId,
        string videoId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 异步检查指定内容是否已点赞.
    /// </summary>
    Task<bool> IsLikedAsync(
        string id,
        LikeType type,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取指定短剧中所有已点赞的分集视频 ID 集合.
    /// </summary>
    IReadOnlySet<string> GetLikedVideoIds(string dramaId);

    /// <summary>
    /// 点赞或取消点赞短剧中的指定单集.
    /// </summary>
    Task<PhoenixOperationResult> SetDramaEpisodeLikeAsync(
        string dramaId,
        string videoId,
        bool active = true,
        Drama? drama = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 设置指定内容类型的点赞状态（支持短视频与图文帖子）.
    /// </summary>
    Task<PhoenixOperationResult> SetLikeAsync(
        string id,
        bool active,
        LikeType type,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 同步服务端返回的已点赞状态到本地内存缓存（如详情接口返回的 IsLiked）.
    /// </summary>
    void SyncLikedState(string id, LikeType type, bool isLiked);

    /// <summary>
    /// 获取当前用户已点赞的短剧列表（支持分页）.
    /// </summary>
    Task<DramaPage> GetLikesAsync(
        int count = 20,
        int offset = 0,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 刷新点赞缓存.
    /// </summary>
    Task RefreshAsync(CancellationToken cancellationToken = default);
}
