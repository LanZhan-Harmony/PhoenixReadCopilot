using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 稍后再看服务契约（支持短剧、视频合集、独立短视频、图文帖子、小说、漫画、有声听书，按账号隔离本地持久化）.
/// </summary>
public interface IViewLaterService
{
    /// <summary>
    /// 稍后再看列表变更事件.
    /// </summary>
    event EventHandler? ViewLaterChanged;

    /// <summary>
    /// 检查指定内容是否已加入稍后再看.
    /// </summary>
    bool IsInViewLater(string id, ViewLaterType type = ViewLaterType.Drama);

    /// <summary>
    /// 异步检查指定内容是否已加入稍后再看.
    /// </summary>
    Task<bool> IsInViewLaterAsync(
        string id,
        ViewLaterType type = ViewLaterType.Drama,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 添加短剧到稍后再看.
    /// </summary>
    Task<bool> AddAsync(
        Drama drama,
        ViewLaterType type = ViewLaterType.Drama,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 添加指定类型实体到稍后再看.
    /// </summary>
    Task<bool> AddItemAsync<T>(
        T item,
        ViewLaterType type,
        CancellationToken cancellationToken = default
    )
        where T : notnull;

    /// <summary>
    /// 从稍后再看中移除指定内容.
    /// </summary>
    Task RemoveAsync(
        string id,
        ViewLaterType type = ViewLaterType.Drama,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 清空指定类型的稍后再看列表.
    /// </summary>
    Task ClearAsync(
        ViewLaterType type = ViewLaterType.Drama,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取全部稍后再看短剧.
    /// </summary>
    Task<IReadOnlyList<Drama>> GetAllAsync(
        ViewLaterType type = ViewLaterType.Drama,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取指定类型的全部稍后再看内容.
    /// </summary>
    Task<IReadOnlyList<T>> GetItemsAsync<T>(
        ViewLaterType type,
        CancellationToken cancellationToken = default
    )
        where T : notnull;
}
