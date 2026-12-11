using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 点赞服务契约（Users/{userKey}/Like 存轻量索引，Cache/Metadata 存共享详情）.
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
    /// 同步检查指定内容是否已点赞.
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
    /// 设置指定内容类型的点赞状态（短视频与图文走在线接口；其余类型暂存本地）.
    /// </summary>
    Task<PhoenixOperationResult> SetLikeAsync(
        string id,
        bool active,
        LikeType type,
        object? metadata = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 同步服务端返回的已点赞状态到本地索引.
    /// </summary>
    void SyncLikedState(string id, LikeType type, bool isLiked, object? metadata = null);

    /// <summary>
    /// 获取当前用户点赞记录列表（包含短剧按集、视频合集按集、独立短视频与图文帖子）.
    /// </summary>
    Task<LikePage> GetLikesAsync(
        int count = 20,
        int offset = 0,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取指定类型的已点赞列表.
    /// </summary>
    Task<IReadOnlyList<T>> GetLikedItemsAsync<T>(
        LikeType type,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    )
        where T : class;

    /// <summary>
    /// 刷新点赞缓存.
    /// </summary>
    Task RefreshAsync(CancellationToken cancellationToken = default);
}
