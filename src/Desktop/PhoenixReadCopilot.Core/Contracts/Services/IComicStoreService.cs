using PhoenixReadCopilot.Core.Models.Reading;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 漫画本地书签、精细阅读进度与单书设置存储服务契约.
/// </summary>
public interface IComicStoreService
{
    /// <summary>
    /// 书签集合变更时触发（携带漫画 ID）.
    /// </summary>
    event EventHandler<string>? BookmarksChanged;

    /// <summary>
    /// 获取指定漫画的书签列表（按创建时间倒序）.
    /// </summary>
    Task<IReadOnlyList<ComicBookmark>> GetBookmarksAsync(
        string comicId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 添加书签.
    /// </summary>
    Task AddBookmarkAsync(ComicBookmark bookmark, CancellationToken cancellationToken = default);

    /// <summary>
    /// 删除书签.
    /// </summary>
    Task RemoveBookmarkAsync(
        string comicId,
        string bookmarkId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取指定漫画的本地精细阅读进度.
    /// </summary>
    Task<ComicReadingProgress?> GetProgressAsync(
        string comicId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 保存指定漫画的本地精细阅读进度.
    /// </summary>
    Task SaveProgressAsync(
        ComicReadingProgress progress,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取指定漫画的独立覆盖设置（若无则返回 null）.
    /// </summary>
    Task<ComicReaderSettings?> GetBookSettingsAsync(
        string comicId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 保存指定漫画的独立覆盖设置.
    /// </summary>
    Task SaveBookSettingsAsync(
        string comicId,
        ComicReaderSettings settings,
        CancellationToken cancellationToken = default
    );
}
