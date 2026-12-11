using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 收藏服务接口（Users/{userKey}/Favorite 存轻量 ID 索引，Cache/Metadata 存共享详情）.
/// </summary>
public interface IFavoriteService
{
    /// <summary>
    /// 收藏状态变更事件.
    /// </summary>
    event EventHandler? FavoriteChanged;

    /// <summary>
    /// 同步检查指定目标是否已收藏.
    /// </summary>
    bool IsFavorited(string id, PhoenixContentType type = PhoenixContentType.Drama);

    /// <summary>
    /// 异步检查指定目标是否已收藏.
    /// </summary>
    Task<bool> IsFavoritedAsync(
        string id,
        PhoenixContentType type = PhoenixContentType.Drama,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 同步服务端返回的收藏状态到本地内存索引.
    /// </summary>
    void SyncFavoritedState(
        string id,
        PhoenixContentType type,
        bool isFavorited,
        object? metadata = null
    );

    /// <summary>
    /// 获取收藏的短剧列表.
    /// </summary>
    Task<IReadOnlyList<Drama>> GetDramaFavoritesAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取收藏的视频合集列表.
    /// </summary>
    Task<IReadOnlyList<VideoAlbum>> GetVideoAlbumFavoritesAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取收藏的独立短视频列表.
    /// </summary>
    Task<IReadOnlyList<ShortVideo>> GetShortVideoFavoritesAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 分页获取收藏的图文帖子列表.
    /// </summary>
    Task<PostFavoritePage> GetPostFavoritesAsync(
        int offset = 0,
        int count = 20,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取收藏的小说列表.
    /// </summary>
    Task<IReadOnlyList<Novel>> GetNovelFavoritesAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取收藏的漫画列表.
    /// </summary>
    Task<IReadOnlyList<Comic>> GetComicFavoritesAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取收藏的有声听书列表.
    /// </summary>
    Task<IReadOnlyList<Audiobook>> GetAudiobookFavoritesAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 收藏或取消收藏指定目标.
    /// </summary>
    Task<bool> SetFavoriteAsync(
        FavoriteTarget target,
        bool isFavorite,
        object? metadata = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 刷新收藏缓存.
    /// </summary>
    Task RefreshAsync(CancellationToken cancellationToken = default);
}
