using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 剧集预约服务接口（索引按用户隔离存储，剧集元数据共享缓存）.
/// </summary>
public interface IReservationService
{
    /// <summary>
    /// 预约状态变更事件.
    /// </summary>
    event EventHandler? ReservationChanged;

    /// <summary>
    /// 检查指定剧集是否已预约（内存即时查询）.
    /// </summary>
    bool IsReserved(string dramaId);

    /// <summary>
    /// 异步检查指定剧集是否已预约.
    /// </summary>
    Task<bool> IsReservedAsync(string dramaId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取当前用户或匿名的预约列表（支持未上线/已上线分栏与分页）.
    /// </summary>
    Task<IReadOnlyList<ReservationItem>> GetReservationsAsync(
        int count = 20,
        int offset = 0,
        bool isAvailable = false,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 设置剧集预约状态.
    /// </summary>
    Task<bool> SetReservationAsync(
        string dramaId,
        bool isReserved,
        string? title = null,
        Uri? coverUri = null,
        string? videoId = null,
        long releaseAtUnixSeconds = 0,
        IReadOnlyList<string>? trailerVideoIds = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 刷新预约列表（强制从服务器或本地同步）.
    /// </summary>
    Task RefreshAsync(CancellationToken cancellationToken = default);
}
