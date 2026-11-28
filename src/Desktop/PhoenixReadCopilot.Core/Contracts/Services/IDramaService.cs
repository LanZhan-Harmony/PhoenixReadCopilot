using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 短剧、视频合集与短视频业务服务接口.
/// </summary>
public interface IDramaService
{
    /// <summary>
    /// 获取单部短剧的完整详情及分集列表.
    /// </summary>
    Task<DramaDetails> GetDramaDetailsAsync(
        string dramaId,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 批量获取多部短剧的基础元数据信息.
    /// </summary>
    Task<IReadOnlyList<Drama>> GetBatchDramaDetailsAsync(
        IEnumerable<string> dramaIds,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 批量获取多部短剧的完整详情及分集列表.
    /// </summary>
    Task<IReadOnlyList<DramaDetails>> GetBatchDramaDetailsWithEpisodesAsync(
        IEnumerable<string> dramaIds,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取短剧的所有季数.
    /// </summary>
    Task<IReadOnlyList<DramaSeason>> GetDramaSeasonsAsync(
        string dramaId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 根据合集 ID 获取视频合集详情及收录的短视频列表.
    /// </summary>
    Task<VideoAlbumDetails> GetVideoAlbumDetailsAsync(
        string albumId,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取指定独立短视频或合集子视频的完整元数据、作者信息与统计信息.
    /// </summary>
    Task<ShortVideo> GetShortVideoDetailsAsync(
        string videoId,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取指定图文帖子的完整详情.
    /// </summary>
    Task<Post> GetPostDetailsAsync(
        string postId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取指定短剧的“相关作品”列表.
    /// </summary>
    Task<IReadOnlyList<RelatedWorkItem>> GetDramaRelatedWorksAsync(
        string dramaId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取指定短剧的“猜你喜欢”推荐信息流.
    /// </summary>
    Task<RecommendationFeedPage> GetDramaGuessYouLikeAsync(
        string dramaId,
        int offset = 0,
        string cellId = "",
        string sessionId = "",
        int limit = 10,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取单部短剧或视频合集播放完毕后的系列/相关推荐短剧.
    /// </summary>
    Task<Drama?> GetPlaybackEndRecommendationAsync(
        string id,
        bool isVideoAlbum = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 点赞或取消点赞指定短剧的分集.
    /// </summary>
    Task<PhoenixOperationResult> SetDramaEpisodeLikeAsync(
        string dramaId,
        string videoId,
        bool active = true,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 为短剧或指定分集创建分享短链.
    /// </summary>
    Task<ShareLink> CreateShareLinkAsync(
        string dramaId,
        string? videoId = null,
        CancellationToken cancellationToken = default
    );
}
