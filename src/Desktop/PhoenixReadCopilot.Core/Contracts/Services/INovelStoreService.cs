using PhoenixReadCopilot.Core.Models.Reading;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 小说本地书签、精细阅读进度与单书设置存储服务契约.
/// </summary>
public interface INovelStoreService
{
    /// <summary>
    /// 书签集合变更时触发（携带小说 ID）.
    /// </summary>
    event EventHandler<string>? BookmarksChanged;

    /// <summary>
    /// 获取指定小说的书签列表（按创建时间倒序）.
    /// </summary>
    Task<IReadOnlyList<NovelBookmark>> GetBookmarksAsync(
        string novelId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 添加书签.
    /// </summary>
    Task AddBookmarkAsync(NovelBookmark bookmark, CancellationToken cancellationToken = default);

    /// <summary>
    /// 删除书签.
    /// </summary>
    Task RemoveBookmarkAsync(
        string novelId,
        string bookmarkId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取指定小说的本地精细阅读进度.
    /// </summary>
    Task<NovelReadingProgress?> GetProgressAsync(
        string novelId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 保存指定小说的本地精细阅读进度.
    /// </summary>
    Task SaveProgressAsync(
        NovelReadingProgress progress,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取指定小说的独立覆盖设置（若无则返回 null）.
    /// </summary>
    Task<NovelReaderSettings?> GetBookSettingsAsync(
        string novelId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 保存指定小说的独立覆盖设置.
    /// </summary>
    Task SaveBookSettingsAsync(
        string novelId,
        NovelReaderSettings settings,
        CancellationToken cancellationToken = default
    );
}
