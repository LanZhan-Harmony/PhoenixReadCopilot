using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Statistics;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 本地用户行为统计与报告服务契约（按用户隔离、按月分片、支持任意时间范围实时查询）.
/// </summary>
public interface IStatisticsService
{
    /// <summary>
    /// 当统计数据发生变更时触发.
    /// </summary>
    event EventHandler? StatisticsChanged;

    /// <summary>
    /// 注册当前活跃播放会话的即时结算回调（用于随时查询时实时汇总未落盘秒数）.
    /// </summary>
    IDisposable RegisterActiveSessionFlusher(Func<Task> flusher);

    /// <summary>
    /// 记录一次应用启动与当日活跃.
    /// </summary>
    Task RecordAppLaunchAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 更新或补充作品轻量元数据快照.
    /// </summary>
    Task UpsertMediaInfoAsync(
        StatisticsMediaInfo mediaInfo,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 记录一段有效观看时长与播放上下文（自动处理跨天与跨小时切片）.
    /// </summary>
    Task RecordPlaybackSegmentAsync(
        PlaybackSegmentRecord segment,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 记录一次作品起播或切集.
    /// </summary>
    Task RecordMediaPlayAsync(
        MediaType mediaType,
        string mediaId,
        string? episodeId = null,
        bool isLocal = false,
        StatisticsMediaInfo? mediaInfo = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 记录一次图文帖子阅读及停留时长.
    /// </summary>
    Task RecordPostReadAsync(
        string postId,
        long readSeconds = 0,
        bool countAsRead = true,
        StatisticsMediaInfo? mediaInfo = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 记录一次搜索关键词.
    /// </summary>
    Task RecordSearchAsync(string keyword, CancellationToken cancellationToken = default);

    /// <summary>
    /// 记录一次交互或功能操作计数.
    /// </summary>
    Task RecordActionAsync(
        StatisticsActionType action,
        int count = 1,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 查询指定日期闭区间 [startDate, endDate] 的聚合统计报告.
    /// </summary>
    Task<StatisticsReport> GetReportAsync(
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 查询指定年份的年度统计报告.
    /// </summary>
    Task<StatisticsReport> GetYearReportAsync(
        int year,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 查询全部历史统计报告.
    /// </summary>
    Task<StatisticsReport> GetAllTimeReportAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取当前用户的生涯概览快照.
    /// </summary>
    Task<StatisticsOverview> GetOverviewAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 列举当前用户已有统计数据的年份列表（降序）.
    /// </summary>
    Task<IReadOnlyList<int>> GetAvailableYearsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 清空当前用户的本地统计数据.
    /// </summary>
    Task ClearAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 立即将内存中未落盘的统计数据持久化到磁盘.
    /// </summary>
    Task FlushAsync(CancellationToken cancellationToken = default);
}
