using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 收藏服务接口（支持短剧、视频合集、独立短视频、图文帖子、小说、听书 6 种类型，支持登录与未登录隔离存储）.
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
    bool IsFavorited(string id, HistoryContentType type = HistoryContentType.Drama);

    /// <summary>
    /// 异步检查指定目标是否已收藏.
    /// </summary>
    Task<bool> IsFavoritedAsync(
        string id,
        HistoryContentType type = HistoryContentType.Drama,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 同步服务端返回的收藏状态到本地内存缓存.
    /// </summary>
    void SyncFavoritedState(
        string id,
        HistoryContentType type,
        bool isFavorited,
        object? metadata = null
    );

    /// <summary>
    /// 获取收藏的短剧列表.
    /// </summary>
    Task<IReadOnlyList<Drama>> GetDramaFavoritesAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取收藏的视频合集列表.
    /// </summary>
    Task<IReadOnlyList<VideoAlbum>> GetVideoAlbumFavoritesAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取收藏的独立短视频列表.
    /// </summary>
    Task<IReadOnlyList<ShortVideo>> GetShortVideoFavoritesAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 分页获取收藏的图文帖子列表.
    /// </summary>
    Task<PostFavoritePage> GetPostFavoritesAsync(
        int offset = 0,
        int count = 20,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取收藏的小说列表.
    /// </summary>
    Task<IReadOnlyList<Novel>> GetNovelFavoritesAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取收藏的漫画列表.
    /// </summary>
    Task<IReadOnlyList<Comic>> GetComicFavoritesAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取收藏的有声听书列表.
    /// </summary>
    Task<IReadOnlyList<Audiobook>> GetAudiobookFavoritesAsync(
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
