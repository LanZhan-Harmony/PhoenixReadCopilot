using PhoenixReadCopilot.Core.Enums;

namespace PhoenixReadCopilot.Core.Models.Statistics;

/// <summary>
/// 统计专用作品轻量元数据字典（独立于 Cache/Metadata，防止清缓存或下架丢失）.
/// </summary>
public sealed class StatisticsCatalog
{
    /// <summary>
    /// 数据格式版本号.
    /// </summary>
    public int Version { get; set; } = 1;

    /// <summary>
    /// 作品映射表（Key 格式为 "{MediaType}:{MediaId}"）.
    /// </summary>
    public Dictionary<string, StatisticsMediaInfo> Items { get; set; } =
    [with(StringComparer.OrdinalIgnoreCase)];
}

/// <summary>
/// 统计作品快照信息.
/// </summary>
public sealed class StatisticsMediaInfo
{
    /// <summary>
    /// 唯一键（"{MediaType}:{MediaId}"）.
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// 媒体类型.
    /// </summary>
    public MediaType MediaType { get; set; } = MediaType.Drama;

    /// <summary>
    /// 作品 ID.
    /// </summary>
    public string MediaId { get; set; } = string.Empty;

    /// <summary>
    /// 作品标题.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// 封面地址或本地路径.
    /// </summary>
    public string CoverUrl { get; set; } = string.Empty;

    /// <summary>
    /// 作品主分类.
    /// </summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>
    /// 作品标签列表.
    /// </summary>
    public List<string> Tags { get; set; } = [];

    /// <summary>
    /// 作者 ID.
    /// </summary>
    public string AuthorId { get; set; } = string.Empty;

    /// <summary>
    /// 作者名称.
    /// </summary>
    public string AuthorName { get; set; } = string.Empty;

    /// <summary>
    /// 演职员/主创姓名列表（最多保留前 5 位）.
    /// </summary>
    public List<string> Credits { get; set; } = [];

    /// <summary>
    /// 最近更新时间戳（毫秒）.
    /// </summary>
    public long UpdatedAtUnixMs { get; set; }

    /// <summary>
    /// 构造标准作品键.
    /// </summary>
    public static string BuildKey(MediaType mediaType, string mediaId) => $"{mediaType}:{mediaId}";
}

/// <summary>
/// 按月分片的统计文件模型（months/{yyyy-MM}.json）.
/// </summary>
public sealed class MonthlyStatistics
{
    /// <summary>
    /// 数据格式版本号.
    /// </summary>
    public int Version { get; set; } = 1;

    /// <summary>
    /// 月份标识（"yyyy-MM"）.
    /// </summary>
    public string YearMonth { get; set; } = string.Empty;

    /// <summary>
    /// 按日聚合字典（Key 为本地日期 "yyyy-MM-dd"）.
    /// </summary>
    public Dictionary<string, DailyStatistics> Days { get; set; } = [with(StringComparer.Ordinal)];
}

/// <summary>
/// 单日统计数据桶.
/// </summary>
public sealed class DailyStatistics
{
    /// <summary>
    /// 本地日期（"yyyy-MM-dd"）.
    /// </summary>
    public string Date { get; set; } = string.Empty;

    /// <summary>
    /// 应用启动次数.
    /// </summary>
    public int LaunchCount { get; set; }

    /// <summary>
    /// 24 小时观看秒数分布（索引 0..23 对应本地小时）.
    /// </summary>
    public long[] HourlyWatchSeconds { get; set; } = new long[24];

    /// <summary>
    /// 当日按作品聚合的播放数据（Key 为 "{MediaType}:{MediaId}"）.
    /// </summary>
    public Dictionary<string, DailyMediaStats> MediaItems { get; set; } =
    [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// 当日图文阅读篇数.
    /// </summary>
    public int PostReadCount { get; set; }

    /// <summary>
    /// 当日图文阅读停留秒数.
    /// </summary>
    public long PostReadSeconds { get; set; }

    /// <summary>
    /// 当日搜索关键词频次.
    /// </summary>
    public Dictionary<string, int> SearchKeywordCounts { get; set; } =
    [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// 当日发送弹幕数.
    /// </summary>
    public int DanmakuSentCount { get; set; }

    /// <summary>
    /// 当日发表评论与回复数.
    /// </summary>
    public int CommentSentCount { get; set; }

    /// <summary>
    /// 当日发表剧评数.
    /// </summary>
    public int DramaReviewSentCount { get; set; }

    /// <summary>
    /// 当日新增点赞数.
    /// </summary>
    public int LikeCount { get; set; }

    /// <summary>
    /// 当日新增收藏数.
    /// </summary>
    public int FavoriteCount { get; set; }

    /// <summary>
    /// 当日新增关注数.
    /// </summary>
    public int FollowCount { get; set; }

    /// <summary>
    /// 当日新增预约数.
    /// </summary>
    public int ReservationCount { get; set; }

    /// <summary>
    /// 当日分享次数.
    /// </summary>
    public int ShareCount { get; set; }

    /// <summary>
    /// 当日下载完成次数.
    /// </summary>
    public int DownloadCompletedCount { get; set; }

    /// <summary>
    /// 当日截图次数.
    /// </summary>
    public int ScreenshotCount { get; set; }

    /// <summary>
    /// 按播放倍速统计的观看秒数（Key 如 "1.00"、"1.25"）.
    /// </summary>
    public Dictionary<string, long> SpeedWatchSeconds { get; set; } =
    [with(StringComparer.Ordinal)];

    /// <summary>
    /// 按清晰度分辨率统计的观看秒数（如 1080、720）.
    /// </summary>
    public Dictionary<int, long> QualityWatchSeconds { get; set; } = [];

    /// <summary>
    /// 按窗口显示模式统计的观看秒数.
    /// </summary>
    public Dictionary<string, long> DisplayModeWatchSeconds { get; set; } =
    [with(StringComparer.Ordinal)];

    /// <summary>
    /// 开启弹幕时的累计观看秒数.
    /// </summary>
    public long DanmakuOnWatchSeconds { get; set; }

    /// <summary>
    /// 当日凌晨深夜时段（00:00~05:00）最晚观看时间戳（毫秒）.
    /// </summary>
    public long LatestNightWatchUnixMs { get; set; }

    /// <summary>
    /// 当日凌晨深夜时段最晚观看的作品键.
    /// </summary>
    public string LatestNightMediaKey { get; set; } = string.Empty;
}

/// <summary>
/// 单日单个作品统计.
/// </summary>
public sealed class DailyMediaStats
{
    /// <summary>
    /// 作品键（"{MediaType}:{MediaId}"）.
    /// </summary>
    public string MediaKey { get; set; } = string.Empty;

    /// <summary>
    /// 媒体类型.
    /// </summary>
    public MediaType MediaType { get; set; } = MediaType.Drama;

    /// <summary>
    /// 作品 ID.
    /// </summary>
    public string MediaId { get; set; } = string.Empty;

    /// <summary>
    /// 实际播放耗时（秒）.
    /// </summary>
    public long WatchSeconds { get; set; }

    /// <summary>
    /// 计入倍速后的内容等效秒数.
    /// </summary>
    public long ContentEquivalentSeconds { get; set; }

    /// <summary>
    /// 其中离线本地播放秒数.
    /// </summary>
    public long LocalWatchSeconds { get; set; }

    /// <summary>
    /// 当日打开/起播次数.
    /// </summary>
    public int PlayCount { get; set; }

    /// <summary>
    /// 当日完整播完的分集/视频次数.
    /// </summary>
    public int CompletedCount { get; set; }

    /// <summary>
    /// 当日观看过的分集/视频 ID 集合.
    /// </summary>
    public HashSet<string> WatchedEpisodeIds { get; set; } =
    [with(StringComparer.OrdinalIgnoreCase)];
}

/// <summary>
/// 生涯总览快照（overview.json）.
/// </summary>
public sealed class StatisticsOverview
{
    /// <summary>
    /// 数据格式版本号.
    /// </summary>
    public int Version { get; set; } = 1;

    /// <summary>
    /// 首次记录日期（"yyyy-MM-dd"）.
    /// </summary>
    public string FirstActiveDate { get; set; } = string.Empty;

    /// <summary>
    /// 最近活跃日期（"yyyy-MM-dd"）.
    /// </summary>
    public string LastActiveDate { get; set; } = string.Empty;

    /// <summary>
    /// 累计活跃天数.
    /// </summary>
    public int TotalActiveDays { get; set; }

    /// <summary>
    /// 当前连续活跃天数.
    /// </summary>
    public int CurrentStreakDays { get; set; }

    /// <summary>
    /// 历史最长连续活跃天数.
    /// </summary>
    public int LongestStreakDays { get; set; }

    /// <summary>
    /// 累计观看总秒数.
    /// </summary>
    public long TotalWatchSeconds { get; set; }

    /// <summary>
    /// 累计阅读图文总篇数.
    /// </summary>
    public int TotalPostReads { get; set; }

    /// <summary>
    /// 最近更新时间戳（毫秒）.
    /// </summary>
    public long LastUpdatedAtUnixMs { get; set; }
}
