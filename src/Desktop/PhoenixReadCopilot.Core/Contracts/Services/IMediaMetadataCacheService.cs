using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 全局共享媒体元数据缓存服务（按类型存储在 CacheFolderPath 子文件夹中，匿名与登录态共用）.
/// </summary>
public interface IMediaMetadataCacheService
{
    Task<IReadOnlyDictionary<string, Drama>> ResolveDramasAsync(
        IEnumerable<string> ids,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyDictionary<string, VideoAlbum>> ResolveVideoAlbumsAsync(
        IEnumerable<string> ids,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyDictionary<string, ShortVideo>> ResolveShortVideosAsync(
        IEnumerable<string> ids,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyDictionary<string, Novel>> ResolveNovelsAsync(
        IEnumerable<string> ids,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyDictionary<string, Comic>> ResolveComicsAsync(
        IEnumerable<string> ids,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyDictionary<string, Audiobook>> ResolveAudiobooksAsync(
        IEnumerable<string> ids,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlyDictionary<string, Post>> ResolvePostsAsync(
        IEnumerable<string> ids,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    Task UpsertDramasAsync(IEnumerable<Drama> items, CancellationToken cancellationToken = default);

    Task UpsertVideoAlbumsAsync(
        IEnumerable<VideoAlbum> items,
        CancellationToken cancellationToken = default
    );

    Task UpsertShortVideosAsync(
        IEnumerable<ShortVideo> items,
        CancellationToken cancellationToken = default
    );

    Task UpsertPostsAsync(IEnumerable<Post> items, CancellationToken cancellationToken = default);

    Task UpsertNovelsAsync(IEnumerable<Novel> items, CancellationToken cancellationToken = default);

    Task UpsertComicsAsync(IEnumerable<Comic> items, CancellationToken cancellationToken = default);

    Task UpsertAudiobooksAsync(
        IEnumerable<Audiobook> items,
        CancellationToken cancellationToken = default
    );
}
