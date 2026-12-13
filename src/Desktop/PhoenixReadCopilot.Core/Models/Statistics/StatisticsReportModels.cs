using PhoenixReadCopilot.Core.Enums;

namespace PhoenixReadCopilot.Core.Models.Statistics;

/// <summary>
/// 单次有效播放片段上报记录.
/// </summary>
public sealed record PlaybackSegmentRecord(
    DateTimeOffset StartTime,
    DateTimeOffset EndTime,
    MediaType MediaType,
    string MediaId,
    string EpisodeId,
    bool IsLocal,
    bool IsCompleted,
    double Speed,
    int Quality,
    PlayerDisplayMode DisplayMode,
    bool IsDanmakuEnabled,
    StatisticsMediaInfo? MediaInfo = null
);

/// <summary>
/// 统计区间汇总报告（支持日/周/月/年/全量任意区间查询）.
/// </summary>
public sealed class StatisticsReport
{
    public DateOnly StartDate { get; init; }
    public DateOnly EndDate { get; init; }
    public int ActiveDays { get; init; }
    public int CurrentStreakDays { get; init; }
    public int LongestStreakDays { get; init; }
    public int TotalLaunchCount { get; init; }
    public long TotalWatchSeconds { get; init; }
    public long ContentEquivalentSeconds { get; init; }
    public long LocalWatchSeconds { get; init; }
    public long OnlineWatchSeconds { get; init; }
    public int DistinctMediaCount { get; init; }
    public int TotalEpisodePlays { get; init; }
    public int TotalCompletedEpisodes { get; init; }
    public int TotalPostReads { get; init; }
    public long TotalPostReadSeconds { get; init; }
    public int TotalSearchCount { get; init; }
    public int DanmakuSentCount { get; init; }
    public int CommentSentCount { get; init; }
    public int DramaReviewSentCount { get; init; }
    public int LikeCount { get; init; }
    public int FavoriteCount { get; init; }
    public int FollowCount { get; init; }
    public int ReservationCount { get; init; }
    public int ShareCount { get; init; }
    public int DownloadCompletedCount { get; init; }
    public int ScreenshotCount { get; init; }
    public long DanmakuOnWatchSeconds { get; init; }
    public long[] HourlyWatchSeconds { get; init; } = new long[24];
    public long[] WeekdayWatchSeconds { get; init; } = new long[7];
    public IReadOnlyList<DailyTrendPoint> DailyTrend { get; init; } = [];
    public IReadOnlyList<MediaReportItem> TopMedia { get; init; } = [];
    public IReadOnlyList<RankedMetricItem> TopCategories { get; init; } = [];
    public IReadOnlyList<RankedMetricItem> TopTags { get; init; } = [];
    public IReadOnlyList<RankedMetricItem> TopAuthors { get; init; } = [];
    public IReadOnlyList<RankedMetricItem> TopCredits { get; init; } = [];
    public IReadOnlyList<RankedCountItem> TopSearchKeywords { get; init; } = [];
    public IReadOnlyDictionary<string, long> SpeedDistribution { get; init; } =
        new Dictionary<string, long>();
    public IReadOnlyDictionary<int, long> QualityDistribution { get; init; } =
        new Dictionary<int, long>();
    public IReadOnlyDictionary<string, long> DisplayModeDistribution { get; init; } =
        new Dictionary<string, long>();
    public NightSessionHighlight? LatestNightSession { get; init; }
}

/// <summary>
/// 单日趋势点.
/// </summary>
public sealed record DailyTrendPoint(
    DateOnly Date,
    long WatchSeconds,
    int EpisodePlays,
    int PostReads
);

/// <summary>
/// 作品消费排行榜条目.
/// </summary>
public sealed record MediaReportItem(
    string MediaKey,
    MediaType MediaType,
    string MediaId,
    string Title,
    string CoverUrl,
    string Category,
    string AuthorName,
    long WatchSeconds,
    long ContentEquivalentSeconds,
    int PlayCount,
    int CompletedCount,
    int WatchedEpisodeCount
);

/// <summary>
/// 分类/标签/作者时长排行条目.
/// </summary>
public sealed record RankedMetricItem(string Name, long WatchSeconds, int MediaCount);

/// <summary>
/// 频次排行条目（如搜索热词）.
/// </summary>
public sealed record RankedCountItem(string Name, int Count);

/// <summary>
/// 深夜追剧极值记录.
/// </summary>
public sealed record NightSessionHighlight(
    DateTimeOffset Timestamp,
    string MediaKey,
    MediaType MediaType,
    string MediaId,
    string Title
);
