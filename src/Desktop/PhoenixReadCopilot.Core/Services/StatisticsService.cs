using System.Globalization;
using Microsoft.Extensions.Logging;
using PhoenixReadCopilot.Core.Compatibility;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Statistics;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 本地用户行为统计与报告服务实现（Users/{userKey}/Statistics，按月分片 + 内存实时聚合 + 防抖原子落盘）.
/// </summary>
public sealed class StatisticsService : IStatisticsService, IDisposable
{
    private const string CategoryName = "Statistics";
    private const string MonthsFolderName = "months";
    private const string CatalogFileName = "catalog.json";
    private const string OverviewFileName = "overview.json";
    private const int MaxDailySearchKeywords = 200;
    private const double MaxSingleSegmentSeconds = 4 * 3600;

    private readonly IAuthenticationService _authService;
    private readonly IPathService _pathService;
    private readonly ILogger<StatisticsService> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly Debouncer _saveDebouncer;
    private readonly Lock _flusherGate = new();
    private readonly List<Func<Task>> _activeFlushers = [];

    private string? _loadedUserKey;
    private StatisticsCatalog? _catalog;
    private StatisticsOverview? _overview;
    private readonly Dictionary<string, MonthlyStatistics> _loadedMonths =
    [
        with(StringComparer.Ordinal),
    ];
    private readonly HashSet<string> _dirtyMonths = [with(StringComparer.Ordinal)];
    private bool _catalogDirty;
    private bool _overviewDirty;
    private bool _disposed;
    private int _authEpoch;

    /// <inheritdoc/>
    public event EventHandler? StatisticsChanged;

    public StatisticsService(
        IAuthenticationService authService,
        IPathService pathService,
        ILogger<StatisticsService> logger
    )
    {
        _authService = authService;
        _pathService = pathService;
        _logger = logger;
        _saveDebouncer = new Debouncer(TimeSpan.FromSeconds(5), ex =>
            _logger.ZLogError(ex, $"防抖保存统计数据失败")
        );

        _authService.StateChanged += OnAuthStateChanged;
    }

    /// <inheritdoc/>
    public IDisposable RegisterActiveSessionFlusher(Func<Task> flusher)
    {
        ArgumentNullException.ThrowIfNull(flusher);
        lock (_flusherGate)
        {
            _activeFlushers.Add(flusher);
        }

        return new FlusherRegistration(this, flusher);
    }

    /// <inheritdoc/>
    public async Task RecordAppLaunchAsync(CancellationToken cancellationToken = default)
    {
        DateTimeOffset nowLocal = DateTimeOffset.Now;
        DateOnly today = DateOnly.FromDateTime(nowLocal.DateTime);

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await EnsureUserContextLockedAsync(cancellationToken).ConfigureAwait(false);
            DailyStatistics daily = await GetOrCreateDailyLockedAsync(today, cancellationToken)
                .ConfigureAwait(false);
            daily.LaunchCount++;
            MarkMonthDirtyLocked(today);

            StatisticsOverview overview = await EnsureOverviewLoadedLockedAsync(cancellationToken)
                .ConfigureAwait(false);
            UpdateOverviewActivityLocked(overview, today, watchSecondsDelta: 0, postReadDelta: 0);
        }
        finally
        {
            _lock.Release();
        }

        ScheduleSaveAndNotify();
    }

    /// <inheritdoc/>
    public async Task UpsertMediaInfoAsync(
        StatisticsMediaInfo mediaInfo,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(mediaInfo);
        if (string.IsNullOrWhiteSpace(mediaInfo.MediaId))
        {
            return;
        }

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await EnsureUserContextLockedAsync(cancellationToken).ConfigureAwait(false);
            await UpsertMediaInfoLockedAsync(mediaInfo, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }

        ScheduleSave();
    }

    /// <inheritdoc/>
    public async Task RecordMediaPlayAsync(
        MediaType mediaType,
        string mediaId,
        string? videoId = null,
        bool isLocal = false,
        StatisticsMediaInfo? mediaInfo = null,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(mediaId))
        {
            return;
        }

        DateTimeOffset nowLocal = DateTimeOffset.Now;
        DateOnly today = DateOnly.FromDateTime(nowLocal.DateTime);
        string mediaKey = StatisticsMediaInfo.BuildKey(mediaType, mediaId);

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await EnsureUserContextLockedAsync(cancellationToken).ConfigureAwait(false);

            if (mediaInfo is not null)
            {
                await UpsertMediaInfoLockedAsync(mediaInfo, cancellationToken)
                    .ConfigureAwait(false);
            }

            DailyStatistics daily = await GetOrCreateDailyLockedAsync(today, cancellationToken)
                .ConfigureAwait(false);
            DailyMediaStats mediaStats = GetOrCreateDailyMedia(daily, mediaKey, mediaType, mediaId);
            mediaStats.PlayCount++;
            if (!string.IsNullOrWhiteSpace(videoId))
            {
                mediaStats.WatchedVideoIds.Add(videoId);
            }

            MarkMonthDirtyLocked(today);

            StatisticsOverview overview = await EnsureOverviewLoadedLockedAsync(cancellationToken)
                .ConfigureAwait(false);
            UpdateOverviewActivityLocked(overview, today, watchSecondsDelta: 0, postReadDelta: 0);
        }
        finally
        {
            _lock.Release();
        }

        ScheduleSaveAndNotify();
    }

    /// <inheritdoc/>
    public async Task RecordPlaybackSegmentAsync(
        PlaybackSegmentRecord segment,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(segment);
        if (string.IsNullOrWhiteSpace(segment.MediaId))
        {
            return;
        }

        DateTimeOffset startLocal = segment.StartTime.ToLocalTime();
        DateTimeOffset endLocal = segment.EndTime.ToLocalTime();
        double rawSeconds = (endLocal - startLocal).TotalSeconds;
        if (rawSeconds <= 0)
        {
            if (!segment.IsCompleted)
            {
                return;
            }
            rawSeconds = 0;
        }

        if (rawSeconds > MaxSingleSegmentSeconds)
        {
            rawSeconds = MaxSingleSegmentSeconds;
            startLocal = endLocal.AddSeconds(-rawSeconds);
        }

        long totalWholeSeconds = (long)Math.Round(rawSeconds);
        if (totalWholeSeconds == 0 && rawSeconds >= 0.4)
        {
            totalWholeSeconds = 1;
        }

        if (totalWholeSeconds <= 0 && !segment.IsCompleted)
        {
            return;
        }

        string mediaKey = StatisticsMediaInfo.BuildKey(segment.MediaType, segment.MediaId);
        double speed = segment.Speed > 0 ? segment.Speed : 1.0;
        string speedKey = speed.ToString("0.00", CultureInfo.InvariantCulture);
        string displayModeKey = segment.DisplayMode.ToString();

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await EnsureUserContextLockedAsync(cancellationToken).ConfigureAwait(false);

            if (segment.MediaInfo is not null)
            {
                await UpsertMediaInfoLockedAsync(segment.MediaInfo, cancellationToken)
                    .ConfigureAwait(false);
            }

            StatisticsOverview overview = await EnsureOverviewLoadedLockedAsync(cancellationToken)
                .ConfigureAwait(false);

            if (totalWholeSeconds <= 0)
            {
                DateOnly endDate = DateOnly.FromDateTime(endLocal.DateTime);
                DailyStatistics endDaily = await GetOrCreateDailyLockedAsync(
                        endDate,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                DailyMediaStats endMedia = GetOrCreateDailyMedia(
                    endDaily,
                    mediaKey,
                    segment.MediaType,
                    segment.MediaId
                );
                if (!string.IsNullOrWhiteSpace(segment.VideoId))
                {
                    endMedia.WatchedVideoIds.Add(segment.VideoId);
                }
                if (segment.IsCompleted)
                {
                    endMedia.CompletedCount++;
                }
                MarkMonthDirtyLocked(endDate);
                UpdateOverviewActivityLocked(
                    overview,
                    endDate,
                    watchSecondsDelta: 0,
                    postReadDelta: 0
                );
            }
            else
            {
                // 按小时与自然日边界拆分，确保跨零点/跨小时精确归档
                List<(DateTimeOffset SliceStart, DateTimeOffset SliceEnd)> slices = [];
                DateTimeOffset cursor = startLocal;
                while (cursor < endLocal)
                {
                    DateTimeOffset nextHour = new DateTimeOffset(
                        cursor.Year,
                        cursor.Month,
                        cursor.Day,
                        cursor.Hour,
                        0,
                        0,
                        cursor.Offset
                    ).AddHours(1);
                    DateTimeOffset sliceEnd = nextHour < endLocal ? nextHour : endLocal;
                    slices.Add((cursor, sliceEnd));
                    cursor = sliceEnd;
                }

                long remainingSeconds = totalWholeSeconds;
                for (int i = 0; i < slices.Count; i++)
                {
                    (DateTimeOffset sliceStart, DateTimeOffset sliceEnd) = slices[i];
                    long sliceSeconds;
                    if (i == slices.Count - 1)
                    {
                        sliceSeconds = remainingSeconds;
                    }
                    else
                    {
                        double ratio = (sliceEnd - sliceStart).TotalSeconds / rawSeconds;
                        sliceSeconds = Math.Clamp(
                            (long)Math.Round(totalWholeSeconds * ratio),
                            0,
                            remainingSeconds
                        );
                        remainingSeconds -= sliceSeconds;
                    }

                    bool isLastSlice = i == slices.Count - 1;
                    if (sliceSeconds <= 0 && !(isLastSlice && segment.IsCompleted))
                    {
                        continue;
                    }

                    DateOnly sliceDate = DateOnly.FromDateTime(sliceStart.DateTime);
                    DailyStatistics daily = await GetOrCreateDailyLockedAsync(
                            sliceDate,
                            cancellationToken
                        )
                        .ConfigureAwait(false);

                    int hour = Math.Clamp(sliceStart.Hour, 0, 23);
                    daily.HourlyWatchSeconds[hour] += sliceSeconds;

                    DailyMediaStats mediaStats = GetOrCreateDailyMedia(
                        daily,
                        mediaKey,
                        segment.MediaType,
                        segment.MediaId
                    );
                    mediaStats.WatchSeconds += sliceSeconds;
                    long equivalentSeconds = (long)Math.Round(sliceSeconds * speed);
                    mediaStats.ContentEquivalentSeconds += equivalentSeconds;
                    if (segment.IsLocal)
                    {
                        mediaStats.LocalWatchSeconds += sliceSeconds;
                    }
                    if (!string.IsNullOrWhiteSpace(segment.VideoId))
                    {
                        mediaStats.WatchedVideoIds.Add(segment.VideoId);
                    }
                    if (isLastSlice && segment.IsCompleted)
                    {
                        mediaStats.CompletedCount++;
                    }

                    if (sliceSeconds > 0)
                    {
                        AddCounter(daily.SpeedWatchSeconds, speedKey, sliceSeconds);
                        if (segment.Quality > 0)
                        {
                            AddCounter(daily.QualityWatchSeconds, segment.Quality, sliceSeconds);
                        }
                        AddCounter(daily.DisplayModeWatchSeconds, displayModeKey, sliceSeconds);
                        if (segment.IsDanmakuEnabled)
                        {
                            daily.DanmakuOnWatchSeconds += sliceSeconds;
                        }

                        // 记录凌晨 00:00~05:00 深夜观看极值
                        if (sliceStart.Hour < 5)
                        {
                            long sliceEndMs = sliceEnd.ToUnixTimeMilliseconds();
                            if (sliceEndMs > daily.LatestNightWatchUnixMs)
                            {
                                daily.LatestNightWatchUnixMs = sliceEndMs;
                                daily.LatestNightMediaKey = mediaKey;
                            }
                        }
                    }

                    MarkMonthDirtyLocked(sliceDate);
                    UpdateOverviewActivityLocked(
                        overview,
                        sliceDate,
                        sliceSeconds,
                        postReadDelta: 0
                    );
                }
            }
        }
        finally
        {
            _lock.Release();
        }

        ScheduleSaveAndNotify();
    }

    /// <inheritdoc/>
    public async Task RecordPostReadAsync(
        string postId,
        long readSeconds = 0,
        bool countAsRead = true,
        StatisticsMediaInfo? mediaInfo = null,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(postId))
        {
            return;
        }

        long safeSeconds = Math.Clamp(readSeconds, 0, 1800);
        if (!countAsRead && safeSeconds <= 0)
        {
            return;
        }

        DateTimeOffset nowLocal = DateTimeOffset.Now;
        DateOnly today = DateOnly.FromDateTime(nowLocal.DateTime);
        string mediaKey = StatisticsMediaInfo.BuildKey(MediaType.Post, postId);

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await EnsureUserContextLockedAsync(cancellationToken).ConfigureAwait(false);

            if (mediaInfo is not null)
            {
                await UpsertMediaInfoLockedAsync(mediaInfo, cancellationToken)
                    .ConfigureAwait(false);
            }

            DailyStatistics daily = await GetOrCreateDailyLockedAsync(today, cancellationToken)
                .ConfigureAwait(false);
            if (countAsRead)
            {
                daily.PostReadCount++;
            }
            if (safeSeconds > 0)
            {
                daily.PostReadSeconds += safeSeconds;
            }

            DailyMediaStats mediaStats = GetOrCreateDailyMedia(
                daily,
                mediaKey,
                MediaType.Post,
                postId
            );
            if (countAsRead)
            {
                mediaStats.PlayCount++;
            }
            mediaStats.WatchSeconds += safeSeconds;
            mediaStats.ContentEquivalentSeconds += safeSeconds;

            MarkMonthDirtyLocked(today);

            StatisticsOverview overview = await EnsureOverviewLoadedLockedAsync(cancellationToken)
                .ConfigureAwait(false);
            UpdateOverviewActivityLocked(
                overview,
                today,
                watchSecondsDelta: 0,
                postReadDelta: countAsRead ? 1 : 0
            );
        }
        finally
        {
            _lock.Release();
        }

        ScheduleSaveAndNotify();
    }

    /// <inheritdoc/>
    public async Task RecordSearchAsync(
        string keyword,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(keyword))
        {
            return;
        }

        string trimmed = keyword.Trim();
        DateOnly today = DateOnly.FromDateTime(DateTimeOffset.Now.DateTime);

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await EnsureUserContextLockedAsync(cancellationToken).ConfigureAwait(false);
            DailyStatistics daily = await GetOrCreateDailyLockedAsync(today, cancellationToken)
                .ConfigureAwait(false);

            if (
                daily.SearchKeywordCounts.TryGetValue(trimmed, out int current)
                || daily.SearchKeywordCounts.Count < MaxDailySearchKeywords
            )
            {
                daily.SearchKeywordCounts[trimmed] = current + 1;
            }

            MarkMonthDirtyLocked(today);
        }
        finally
        {
            _lock.Release();
        }

        ScheduleSaveAndNotify();
    }

    /// <inheritdoc/>
    public async Task RecordActionAsync(
        StatisticsActionType action,
        int count = 1,
        CancellationToken cancellationToken = default
    )
    {
        if (count <= 0)
        {
            return;
        }

        DateOnly today = DateOnly.FromDateTime(DateTimeOffset.Now.DateTime);

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await EnsureUserContextLockedAsync(cancellationToken).ConfigureAwait(false);
            DailyStatistics daily = await GetOrCreateDailyLockedAsync(today, cancellationToken)
                .ConfigureAwait(false);

            switch (action)
            {
                case StatisticsActionType.Like:
                    daily.LikeCount += count;
                    break;
                case StatisticsActionType.Favorite:
                    daily.FavoriteCount += count;
                    break;
                case StatisticsActionType.Follow:
                    daily.FollowCount += count;
                    break;
                case StatisticsActionType.Reservation:
                    daily.ReservationCount += count;
                    break;
                case StatisticsActionType.Share:
                    daily.ShareCount += count;
                    break;
                case StatisticsActionType.DanmakuSent:
                    daily.DanmakuSentCount += count;
                    break;
                case StatisticsActionType.CommentSent:
                    daily.CommentSentCount += count;
                    break;
                case StatisticsActionType.DramaReviewSent:
                    daily.DramaReviewSentCount += count;
                    break;
                case StatisticsActionType.DownloadCompleted:
                    daily.DownloadCompletedCount += count;
                    break;
                case StatisticsActionType.Screenshot:
                    daily.ScreenshotCount += count;
                    break;
            }

            MarkMonthDirtyLocked(today);
        }
        finally
        {
            _lock.Release();
        }

        ScheduleSaveAndNotify();
    }

    /// <inheritdoc/>
    public async Task<StatisticsReport> GetReportAsync(
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken cancellationToken = default
    )
    {
        if (endDate < startDate)
        {
            (startDate, endDate) = (endDate, startDate);
        }

        await InvokeActiveSessionFlushersAsync().ConfigureAwait(false);

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await EnsureUserContextLockedAsync(cancellationToken).ConfigureAwait(false);
            StatisticsCatalog catalog = await EnsureCatalogLoadedLockedAsync(cancellationToken)
                .ConfigureAwait(false);

            List<string> targetMonths = EnumerateYearMonths(startDate, endDate);
            List<DailyStatistics> matchingDays = [];

            foreach (string ym in targetMonths)
            {
                MonthlyStatistics? month = await TryGetMonthForQueryLockedAsync(
                        ym,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                if (month is null)
                {
                    continue;
                }

                foreach ((string dateKey, DailyStatistics day) in month.Days)
                {
                    if (
                        DateOnly.TryParseExact(
                            dateKey,
                            "yyyy-MM-dd",
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.None,
                            out DateOnly d
                        )
                        && d >= startDate
                        && d <= endDate
                    )
                    {
                        matchingDays.Add(day);
                    }
                }
            }

            return BuildReport(startDate, endDate, matchingDays, catalog);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc/>
    public Task<StatisticsReport> GetYearReportAsync(
        int year,
        CancellationToken cancellationToken = default
    ) => GetReportAsync(new DateOnly(year, 1, 1), new DateOnly(year, 12, 31), cancellationToken);

    /// <inheritdoc/>
    public async Task<StatisticsReport> GetAllTimeReportAsync(
        CancellationToken cancellationToken = default
    )
    {
        await InvokeActiveSessionFlushersAsync().ConfigureAwait(false);

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await EnsureUserContextLockedAsync(cancellationToken).ConfigureAwait(false);
            StatisticsCatalog catalog = await EnsureCatalogLoadedLockedAsync(cancellationToken)
                .ConfigureAwait(false);

            HashSet<string> allMonths = [with(StringComparer.Ordinal), .. _loadedMonths.Keys];
            string monthsDir = GetMonthsFolderPathLocked(_loadedUserKey!);
            if (Directory.Exists(monthsDir))
            {
                foreach (string file in Directory.GetFiles(monthsDir, "*.json"))
                {
                    string name = Path.GetFileNameWithoutExtension(file);
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        allMonths.Add(name);
                    }
                }
            }

            List<DailyStatistics> allDays = [];
            DateOnly minDate = DateOnly.MaxValue;
            DateOnly maxDate = DateOnly.MinValue;

            foreach (string ym in allMonths.OrderBy(x => x, StringComparer.Ordinal))
            {
                MonthlyStatistics? month = await TryGetMonthForQueryLockedAsync(
                        ym,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                if (month is null)
                {
                    continue;
                }

                foreach ((string dateKey, DailyStatistics day) in month.Days)
                {
                    if (
                        DateOnly.TryParseExact(
                            dateKey,
                            "yyyy-MM-dd",
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.None,
                            out DateOnly d
                        )
                    )
                    {
                        allDays.Add(day);
                        if (d < minDate)
                        {
                            minDate = d;
                        }
                        if (d > maxDate)
                        {
                            maxDate = d;
                        }
                    }
                }
            }

            DateOnly today = DateOnly.FromDateTime(DateTimeOffset.Now.DateTime);
            if (allDays.Count == 0)
            {
                return BuildReport(today, today, [], catalog);
            }

            return BuildReport(minDate, maxDate, allDays, catalog);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc/>
    public async Task<StatisticsOverview> GetOverviewAsync(
        CancellationToken cancellationToken = default
    )
    {
        await InvokeActiveSessionFlushersAsync().ConfigureAwait(false);

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await EnsureUserContextLockedAsync(cancellationToken).ConfigureAwait(false);
            StatisticsOverview overview = await EnsureOverviewLoadedLockedAsync(cancellationToken)
                .ConfigureAwait(false);
            return new StatisticsOverview
            {
                Version = overview.Version,
                FirstActiveDate = overview.FirstActiveDate,
                LastActiveDate = overview.LastActiveDate,
                TotalActiveDays = overview.TotalActiveDays,
                CurrentStreakDays = overview.CurrentStreakDays,
                LongestStreakDays = overview.LongestStreakDays,
                TotalWatchSeconds = overview.TotalWatchSeconds,
                TotalPostReads = overview.TotalPostReads,
                LastUpdatedAtUnixMs = overview.LastUpdatedAtUnixMs,
            };
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<int>> GetAvailableYearsAsync(
        CancellationToken cancellationToken = default
    )
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await EnsureUserContextLockedAsync(cancellationToken).ConfigureAwait(false);
            HashSet<int> years = [];

            foreach (string ym in _loadedMonths.Keys)
            {
                if (TryParseYearFromYearMonth(ym, out int year))
                {
                    years.Add(year);
                }
            }

            string monthsDir = GetMonthsFolderPathLocked(_loadedUserKey!);
            if (Directory.Exists(monthsDir))
            {
                foreach (string file in Directory.GetFiles(monthsDir, "*.json"))
                {
                    string name = Path.GetFileNameWithoutExtension(file);
                    if (TryParseYearFromYearMonth(name, out int year))
                    {
                        years.Add(year);
                    }
                }
            }

            return [.. years.OrderByDescending(y => y)];
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc/>
    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        _saveDebouncer.Cancel();

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await EnsureUserContextLockedAsync(cancellationToken).ConfigureAwait(false);
            string statsDir = GetStatisticsFolderPathLocked(_loadedUserKey!);
            if (Directory.Exists(statsDir))
            {
                Directory.Delete(statsDir, recursive: true);
            }

            _catalog = new StatisticsCatalog();
            _overview = new StatisticsOverview();
            _loadedMonths.Clear();
            _dirtyMonths.Clear();
            _catalogDirty = false;
            _overviewDirty = false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"清空统计数据失败.");
        }
        finally
        {
            _lock.Release();
        }

        StatisticsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc/>
    public async Task FlushAsync(CancellationToken cancellationToken = default)
    {
        await InvokeActiveSessionFlushersAsync().ConfigureAwait(false);

        if (!_disposed)
        {
            await _saveDebouncer.FlushAsync().ConfigureAwait(false);
        }

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await FlushLockedAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }
    }

    private void OnAuthStateChanged(object? sender, bool isAuthenticated)
    {
        int epoch = Interlocked.Increment(ref _authEpoch);
        _ = HandleAuthChangedAsync(epoch);
    }

    private async Task HandleAuthChangedAsync(int epoch)
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (epoch == Volatile.Read(ref _authEpoch))
            {
                await EnsureUserContextLockedAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"账号切换时同步统计上下文失败.");
        }
        finally
        {
            _lock.Release();
        }

        StatisticsChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task InvokeActiveSessionFlushersAsync()
    {
        Func<Task>[] snapshot;
        lock (_flusherGate)
        {
            if (_activeFlushers.Count == 0)
            {
                return;
            }
            snapshot = [.. _activeFlushers];
        }

        foreach (Func<Task> flusher in snapshot)
        {
            try
            {
                await flusher().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"结算活跃播放统计会话失败.");
            }
        }
    }

    private string ResolveCurrentUserKey() =>
        _authService.IsAuthenticated && !string.IsNullOrWhiteSpace(_authService.CurrentUser?.Id)
            ? _authService.CurrentUser.Id
            : "anonymous";

    private string GetStatisticsFolderPathLocked(string userKey) =>
        _pathService.GetUserFolderPath(userKey, CategoryName);

    private string GetMonthsFolderPathLocked(string userKey) =>
        Path.Combine(GetStatisticsFolderPathLocked(userKey), MonthsFolderName);

    private string GetMonthFilePathLocked(string userKey, string yearMonth) =>
        Path.Combine(GetMonthsFolderPathLocked(userKey), $"{yearMonth}.json");

    private string GetCatalogFilePathLocked(string userKey) =>
        Path.Combine(GetStatisticsFolderPathLocked(userKey), CatalogFileName);

    private string GetOverviewFilePathLocked(string userKey) =>
        Path.Combine(GetStatisticsFolderPathLocked(userKey), OverviewFileName);

    private async Task EnsureUserContextLockedAsync(CancellationToken cancellationToken)
    {
        string currentUserKey = ResolveCurrentUserKey();
        if (string.Equals(_loadedUserKey, currentUserKey, StringComparison.Ordinal))
        {
            return;
        }

        if (_loadedUserKey is not null)
        {
            // 切换账号前先落盘旧用户的全部脏数据，避免串号或丢数据
            await FlushLockedAsync(cancellationToken).ConfigureAwait(false);
        }

        _catalog = null;
        _overview = null;
        _loadedMonths.Clear();
        _dirtyMonths.Clear();
        _catalogDirty = false;
        _overviewDirty = false;
        _loadedUserKey = currentUserKey;
    }

    private async Task<StatisticsCatalog> EnsureCatalogLoadedLockedAsync(
        CancellationToken cancellationToken
    )
    {
        if (_catalog is not null)
        {
            return _catalog;
        }

        string path = GetCatalogFilePathLocked(_loadedUserKey!);
        _catalog = await ReadJsonAsync<StatisticsCatalog>(path, cancellationToken)
            .ConfigureAwait(false)
            ?? new StatisticsCatalog();
        _catalog.Items ??= [with(StringComparer.OrdinalIgnoreCase)];
        return _catalog;
    }

    private async Task<StatisticsOverview> EnsureOverviewLoadedLockedAsync(
        CancellationToken cancellationToken
    )
    {
        if (_overview is not null)
        {
            return _overview;
        }

        string path = GetOverviewFilePathLocked(_loadedUserKey!);
        _overview = await ReadJsonAsync<StatisticsOverview>(path, cancellationToken)
            .ConfigureAwait(false)
            ?? new StatisticsOverview();
        return _overview;
    }

    private async Task<MonthlyStatistics> EnsureMonthLoadedLockedAsync(
        string yearMonth,
        CancellationToken cancellationToken
    )
    {
        if (_loadedMonths.TryGetValue(yearMonth, out MonthlyStatistics? cached))
        {
            return cached;
        }

        string path = GetMonthFilePathLocked(_loadedUserKey!, yearMonth);
        MonthlyStatistics loaded = await ReadJsonAsync<MonthlyStatistics>(path, cancellationToken)
            .ConfigureAwait(false)
            ?? new MonthlyStatistics { YearMonth = yearMonth };
        loaded.YearMonth = string.IsNullOrWhiteSpace(loaded.YearMonth)
            ? yearMonth
            : loaded.YearMonth;
        loaded.Days ??= [with(StringComparer.Ordinal)];
        _loadedMonths[yearMonth] = loaded;
        return loaded;
    }

    private async Task<MonthlyStatistics?> TryGetMonthForQueryLockedAsync(
        string yearMonth,
        CancellationToken cancellationToken
    )
    {
        if (_loadedMonths.TryGetValue(yearMonth, out MonthlyStatistics? cached))
        {
            return cached;
        }

        string path = GetMonthFilePathLocked(_loadedUserKey!, yearMonth);
        if (!File.Exists(path))
        {
            return null;
        }

        MonthlyStatistics? loaded = await ReadJsonAsync<MonthlyStatistics>(path, cancellationToken)
            .ConfigureAwait(false);
        if (loaded is not null)
        {
            loaded.Days ??= [with(StringComparer.Ordinal)];
            _loadedMonths[yearMonth] = loaded;
        }
        return loaded;
    }

    private async Task<DailyStatistics> GetOrCreateDailyLockedAsync(
        DateOnly date,
        CancellationToken cancellationToken
    )
    {
        string ym = date.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        string dateKey = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        MonthlyStatistics month = await EnsureMonthLoadedLockedAsync(ym, cancellationToken)
            .ConfigureAwait(false);

        if (!month.Days.TryGetValue(dateKey, out DailyStatistics? daily))
        {
            daily = new DailyStatistics { Date = dateKey };
            month.Days[dateKey] = daily;
        }
        else if (daily.HourlyWatchSeconds.Length != 24)
        {
            long[] resized = new long[24];
            Array.Copy(
                daily.HourlyWatchSeconds,
                resized,
                Math.Min(24, daily.HourlyWatchSeconds.Length)
            );
            daily.HourlyWatchSeconds = resized;
        }

        return daily;
    }

    private void MarkMonthDirtyLocked(DateOnly date) =>
        _dirtyMonths.Add(date.ToString("yyyy-MM", CultureInfo.InvariantCulture));

    private async Task UpsertMediaInfoLockedAsync(
        StatisticsMediaInfo incoming,
        CancellationToken cancellationToken
    )
    {
        StatisticsCatalog catalog = await EnsureCatalogLoadedLockedAsync(cancellationToken)
            .ConfigureAwait(false);
        string key = string.IsNullOrWhiteSpace(incoming.Key)
            ? StatisticsMediaInfo.BuildKey(incoming.MediaType, incoming.MediaId)
            : incoming.Key;

        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (!catalog.Items.TryGetValue(key, out StatisticsMediaInfo? existing))
        {
            catalog.Items[key] = new StatisticsMediaInfo
            {
                Key = key,
                MediaType = incoming.MediaType,
                MediaId = incoming.MediaId,
                Title = incoming.Title,
                CoverUrl = incoming.CoverUrl,
                Category = incoming.Category,
                Tags = [.. incoming.Tags.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct()],
                AuthorId = incoming.AuthorId,
                AuthorName = incoming.AuthorName,
                Credits =
                [
                    .. incoming
                        .Credits.Where(c => !string.IsNullOrWhiteSpace(c))
                        .Distinct()
                        .Take(5),
                ],
                UpdatedAtUnixMs = nowMs,
            };
            _catalogDirty = true;
            return;
        }

        // 仅用非空字段做增量补充，防止列表简版模型覆盖详情标签/演职员
        bool changed = false;
        if (!string.IsNullOrWhiteSpace(incoming.Title) && existing.Title != incoming.Title)
        {
            existing.Title = incoming.Title;
            changed = true;
        }
        if (!string.IsNullOrWhiteSpace(incoming.CoverUrl) && existing.CoverUrl != incoming.CoverUrl)
        {
            existing.CoverUrl = incoming.CoverUrl;
            changed = true;
        }
        if (!string.IsNullOrWhiteSpace(incoming.Category) && existing.Category != incoming.Category)
        {
            existing.Category = incoming.Category;
            changed = true;
        }
        if (!string.IsNullOrWhiteSpace(incoming.AuthorId) && existing.AuthorId != incoming.AuthorId)
        {
            existing.AuthorId = incoming.AuthorId;
            changed = true;
        }
        if (
            !string.IsNullOrWhiteSpace(incoming.AuthorName)
            && existing.AuthorName != incoming.AuthorName
        )
        {
            existing.AuthorName = incoming.AuthorName;
            changed = true;
        }
        if (incoming.Tags.Count > 0)
        {
            List<string> mergedTags =
            [
                .. incoming.Tags.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(),
            ];
            if (mergedTags.Count > 0 && !existing.Tags.SequenceEqual(mergedTags))
            {
                existing.Tags = mergedTags;
                changed = true;
            }
        }
        if (incoming.Credits.Count > 0)
        {
            List<string> mergedCredits =
            [
                .. incoming.Credits.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().Take(5),
            ];
            if (mergedCredits.Count > 0 && !existing.Credits.SequenceEqual(mergedCredits))
            {
                existing.Credits = mergedCredits;
                changed = true;
            }
        }

        if (changed)
        {
            existing.UpdatedAtUnixMs = nowMs;
            _catalogDirty = true;
        }
    }

    private void UpdateOverviewActivityLocked(
        StatisticsOverview overview,
        DateOnly activityDate,
        long watchSecondsDelta,
        int postReadDelta
    )
    {
        string dateText = activityDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        if (
            string.IsNullOrWhiteSpace(overview.FirstActiveDate)
            || DateOnly.TryParseExact(
                overview.FirstActiveDate,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateOnly first
            )
                && activityDate < first
        )
        {
            overview.FirstActiveDate = dateText;
        }

        if (string.IsNullOrWhiteSpace(overview.LastActiveDate))
        {
            overview.LastActiveDate = dateText;
            overview.TotalActiveDays = 1;
            overview.CurrentStreakDays = 1;
            overview.LongestStreakDays = Math.Max(1, overview.LongestStreakDays);
        }
        else if (
            DateOnly.TryParseExact(
                overview.LastActiveDate,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateOnly lastDate
            )
        )
        {
            if (activityDate > lastDate)
            {
                overview.TotalActiveDays++;
                overview.CurrentStreakDays =
                    activityDate.DayNumber - lastDate.DayNumber == 1
                        ? overview.CurrentStreakDays + 1
                        : 1;
                overview.LongestStreakDays = Math.Max(
                    overview.LongestStreakDays,
                    overview.CurrentStreakDays
                );
                overview.LastActiveDate = dateText;
            }
        }

        overview.TotalWatchSeconds += watchSecondsDelta;
        overview.TotalPostReads += postReadDelta;
        overview.LastUpdatedAtUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        _overviewDirty = true;
    }

    private void ScheduleSave()
    {
        if (!_disposed)
        {
            _saveDebouncer.Debounce(PersistDirtyAsync);
        }
    }

    private void ScheduleSaveAndNotify()
    {
        ScheduleSave();
        StatisticsChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task PersistDirtyAsync()
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            await FlushLockedAsync(CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task FlushLockedAsync(CancellationToken cancellationToken)
    {
        if (_loadedUserKey is null)
        {
            return;
        }

        string userKey = _loadedUserKey;
        if (_catalogDirty && _catalog is not null)
        {
            string catalogPath = GetCatalogFilePathLocked(userKey);
            if (await WriteJsonAtomicAsync(catalogPath, _catalog, cancellationToken))
            {
                _catalogDirty = false;
            }
        }

        if (_overviewDirty && _overview is not null)
        {
            string overviewPath = GetOverviewFilePathLocked(userKey);
            if (await WriteJsonAtomicAsync(overviewPath, _overview, cancellationToken))
            {
                _overviewDirty = false;
            }
        }

        if (_dirtyMonths.Count > 0)
        {
            foreach (string ym in _dirtyMonths.ToList())
            {
                if (_loadedMonths.TryGetValue(ym, out MonthlyStatistics? month))
                {
                    string monthPath = GetMonthFilePathLocked(userKey, ym);
                    if (await WriteJsonAtomicAsync(monthPath, month, cancellationToken))
                    {
                        _dirtyMonths.Remove(ym);
                    }
                }
                else
                {
                    _dirtyMonths.Remove(ym);
                }
            }
        }
    }

    private async Task<T?> ReadJsonAsync<T>(string filePath, CancellationToken cancellationToken)
        where T : class
    {
        if (!File.Exists(filePath))
        {
            return null;
        }

        try
        {
            string json = await File.ReadAllTextAsync(filePath, cancellationToken)
                .ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            (string migratedJson, bool migrated) = LegacyJsonMigrator.MigrateStatisticsJson(json);
            if (migrated)
            {
                json = migratedJson;
                string tmpPath = filePath + ".tmp";
                await File.WriteAllTextAsync(tmpPath, migratedJson, cancellationToken)
                    .ConfigureAwait(false);
                File.Move(tmpPath, filePath, overwrite: true);
            }

            return JsonAotSerializer.Deserialize<T>(json);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"读取统计文件失败: {filePath}");
            return null;
        }
    }

    private async Task<bool> WriteJsonAtomicAsync<T>(
        string filePath,
        T data,
        CancellationToken cancellationToken
    )
    {
        try
        {
            string? dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonAotSerializer.Serialize(data);
            string tmpPath = filePath + ".tmp";
            await File.WriteAllTextAsync(tmpPath, json, cancellationToken).ConfigureAwait(false);
            File.Move(tmpPath, filePath, overwrite: true);
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"写入统计文件失败: {filePath}");
            return false;
        }
    }

    private static DailyMediaStats GetOrCreateDailyMedia(
        DailyStatistics daily,
        string mediaKey,
        MediaType mediaType,
        string mediaId
    )
    {
        if (!daily.MediaItems.TryGetValue(mediaKey, out DailyMediaStats? stats))
        {
            stats = new DailyMediaStats
            {
                MediaKey = mediaKey,
                MediaType = mediaType,
                MediaId = mediaId,
            };
            daily.MediaItems[mediaKey] = stats;
        }

        return stats;
    }

    private static void AddCounter<TKey>(Dictionary<TKey, long> dict, TKey key, long delta)
        where TKey : notnull
    {
        dict.TryGetValue(key, out long current);
        dict[key] = current + delta;
    }

    private static List<string> EnumerateYearMonths(DateOnly startDate, DateOnly endDate)
    {
        List<string> months = [];
        DateOnly cursor = new(startDate.Year, startDate.Month, 1);
        DateOnly endMonth = new(endDate.Year, endDate.Month, 1);
        while (cursor <= endMonth)
        {
            months.Add(cursor.ToString("yyyy-MM", CultureInfo.InvariantCulture));
            cursor = cursor.AddMonths(1);
        }
        return months;
    }

    private static bool TryParseYearFromYearMonth(string yearMonth, out int year)
    {
        year = 0;
        return yearMonth.Length >= 4
            && int.TryParse(
                yearMonth.AsSpan(0, 4),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out year
            );
    }

    private static StatisticsReport BuildReport(
        DateOnly startDate,
        DateOnly endDate,
        List<DailyStatistics> days,
        StatisticsCatalog catalog
    )
    {
        long[] hourly = new long[24];
        long[] weekday = new long[7];
        Dictionary<string, MediaAccumulator> mediaMap = [with(StringComparer.OrdinalIgnoreCase)];
        Dictionary<string, int> keywordMap = [with(StringComparer.OrdinalIgnoreCase)];
        Dictionary<string, long> speedMap = [with(StringComparer.Ordinal)];
        Dictionary<int, long> qualityMap = [];
        Dictionary<string, long> displayModeMap = [with(StringComparer.Ordinal)];
        List<DailyTrendPoint> trend = [];
        HashSet<DateOnly> activeDates = [];

        int launchCount = 0;
        long totalWatchSec = 0;
        long contentEqSec = 0;
        long localWatchSec = 0;
        int totalEpisodePlays = 0;
        int totalCompletedEpisodes = 0;
        int totalPostReads = 0;
        long totalPostReadSec = 0;
        int totalSearchCount = 0;
        int danmakuSent = 0;
        int commentSent = 0;
        int reviewSent = 0;
        int likeCount = 0;
        int favoriteCount = 0;
        int followCount = 0;
        int reservationCount = 0;
        int shareCount = 0;
        int downloadCount = 0;
        int screenshotCount = 0;
        long danmakuOnSec = 0;

        long bestNightTimeOfDaySec = -1;
        long bestNightUnixMs = 0;
        string bestNightMediaKey = string.Empty;

        foreach (DailyStatistics day in days.OrderBy(d => d.Date, StringComparer.Ordinal))
        {
            DateOnly.TryParseExact(
                day.Date,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateOnly date
            );

            launchCount += day.LaunchCount;
            totalPostReads += day.PostReadCount;
            totalPostReadSec += day.PostReadSeconds;
            danmakuSent += day.DanmakuSentCount;
            commentSent += day.CommentSentCount;
            reviewSent += day.DramaReviewSentCount;
            likeCount += day.LikeCount;
            favoriteCount += day.FavoriteCount;
            followCount += day.FollowCount;
            reservationCount += day.ReservationCount;
            shareCount += day.ShareCount;
            downloadCount += day.DownloadCompletedCount;
            screenshotCount += day.ScreenshotCount;
            danmakuOnSec += day.DanmakuOnWatchSeconds;

            for (int h = 0; h < Math.Min(24, day.HourlyWatchSeconds.Length); h++)
            {
                hourly[h] += day.HourlyWatchSeconds[h];
            }

            long dayWatchSec = 0;
            int dayEpPlays = 0;
            foreach (DailyMediaStats m in day.MediaItems.Values)
            {
                if (!mediaMap.TryGetValue(m.MediaKey, out MediaAccumulator? acc))
                {
                    acc = new MediaAccumulator(m.MediaKey, m.MediaType, m.MediaId);
                    mediaMap[m.MediaKey] = acc;
                }

                acc.WatchSeconds += m.WatchSeconds;
                acc.ContentEquivalentSeconds += m.ContentEquivalentSeconds;
                acc.PlayCount += m.PlayCount;
                acc.CompletedCount += m.CompletedCount;
                foreach (string videoId in m.WatchedVideoIds)
                {
                    acc.WatchedVideoIds.Add(videoId);
                }

                if (m.MediaType != MediaType.Post)
                {
                    dayWatchSec += m.WatchSeconds;
                    dayEpPlays += m.PlayCount;
                    totalWatchSec += m.WatchSeconds;
                    contentEqSec += m.ContentEquivalentSeconds;
                    localWatchSec += m.LocalWatchSeconds;
                    totalEpisodePlays += m.PlayCount;
                    totalCompletedEpisodes += m.CompletedCount;
                }
            }

            if (dayWatchSec > 0 || day.LaunchCount > 0 || day.PostReadCount > 0)
            {
                activeDates.Add(date);
            }

            weekday[(int)date.DayOfWeek] += dayWatchSec;
            trend.Add(new DailyTrendPoint(date, dayWatchSec, dayEpPlays, day.PostReadCount));

            foreach ((string kw, int cnt) in day.SearchKeywordCounts)
            {
                totalSearchCount += cnt;
                keywordMap.TryGetValue(kw, out int cur);
                keywordMap[kw] = cur + cnt;
            }

            foreach ((string speed, long sec) in day.SpeedWatchSeconds)
            {
                AddCounter(speedMap, speed, sec);
            }

            foreach ((int q, long sec) in day.QualityWatchSeconds)
            {
                AddCounter(qualityMap, q, sec);
            }

            foreach ((string mode, long sec) in day.DisplayModeWatchSeconds)
            {
                AddCounter(displayModeMap, mode, sec);
            }

            if (
                day.LatestNightWatchUnixMs > 0
                && !string.IsNullOrWhiteSpace(day.LatestNightMediaKey)
            )
            {
                DateTimeOffset localNight = DateTimeOffset
                    .FromUnixTimeMilliseconds(day.LatestNightWatchUnixMs)
                    .ToLocalTime();
                long secOfDay =
                    localNight.Hour * 3600L + localNight.Minute * 60L + localNight.Second;
                if (
                    secOfDay > bestNightTimeOfDaySec
                    || (
                        secOfDay == bestNightTimeOfDaySec
                        && day.LatestNightWatchUnixMs > bestNightUnixMs
                    )
                )
                {
                    bestNightTimeOfDaySec = secOfDay;
                    bestNightUnixMs = day.LatestNightWatchUnixMs;
                    bestNightMediaKey = day.LatestNightMediaKey;
                }
            }
        }

        // 计算区间内最长连续活跃天数与截至区间末尾的连续活跃天数
        (int currentStreak, int longestStreak) = ComputeStreaks(activeDates, endDate);

        // 聚合分类、标签、作者、演员偏好
        Dictionary<string, (long Seconds, HashSet<string> Media)> categoryAgg =
        [
            with(StringComparer.OrdinalIgnoreCase),
        ];
        Dictionary<string, (long Seconds, HashSet<string> Media)> tagAgg =
        [
            with(StringComparer.OrdinalIgnoreCase),
        ];
        Dictionary<string, (long Seconds, HashSet<string> Media)> authorAgg =
        [
            with(StringComparer.OrdinalIgnoreCase),
        ];
        Dictionary<string, (long Seconds, HashSet<string> Media)> creditAgg =
        [
            with(StringComparer.OrdinalIgnoreCase),
        ];

        List<MediaReportItem> mediaItems = [];
        foreach (MediaAccumulator acc in mediaMap.Values)
        {
            catalog.Items.TryGetValue(acc.MediaKey, out StatisticsMediaInfo? info);
            string title = info?.Title ?? string.Empty;
            string coverUrl = info?.CoverUrl ?? string.Empty;
            string category = info?.Category ?? string.Empty;
            string authorName = info?.AuthorName ?? string.Empty;

            if (acc.MediaType != MediaType.Post)
            {
                mediaItems.Add(
                    new MediaReportItem(
                        acc.MediaKey,
                        acc.MediaType,
                        acc.MediaId,
                        title,
                        coverUrl,
                        category,
                        authorName,
                        acc.WatchSeconds,
                        acc.ContentEquivalentSeconds,
                        acc.PlayCount,
                        acc.CompletedCount,
                        acc.WatchedVideoIds.Count
                    )
                );
            }

            long weightSeconds = acc.WatchSeconds > 0 ? acc.WatchSeconds : acc.PlayCount;
            if (!string.IsNullOrWhiteSpace(category))
            {
                AddMetric(categoryAgg, category, weightSeconds, acc.MediaKey);
            }
            if (!string.IsNullOrWhiteSpace(authorName))
            {
                AddMetric(authorAgg, authorName, weightSeconds, acc.MediaKey);
            }
            if (info is not null)
            {
                foreach (string tag in info.Tags)
                {
                    if (!string.IsNullOrWhiteSpace(tag))
                    {
                        AddMetric(tagAgg, tag, weightSeconds, acc.MediaKey);
                    }
                }
                foreach (string credit in info.Credits)
                {
                    if (!string.IsNullOrWhiteSpace(credit))
                    {
                        AddMetric(creditAgg, credit, weightSeconds, acc.MediaKey);
                    }
                }
            }
        }

        NightSessionHighlight? nightHighlight = null;
        if (bestNightUnixMs > 0 && !string.IsNullOrWhiteSpace(bestNightMediaKey))
        {
            catalog.Items.TryGetValue(bestNightMediaKey, out StatisticsMediaInfo? info);
            mediaMap.TryGetValue(bestNightMediaKey, out MediaAccumulator? acc);
            MediaType mType = info?.MediaType ?? acc?.MediaType ?? MediaType.Drama;
            string mId = info?.MediaId ?? acc?.MediaId ?? string.Empty;
            nightHighlight = new NightSessionHighlight(
                DateTimeOffset.FromUnixTimeMilliseconds(bestNightUnixMs).ToLocalTime(),
                bestNightMediaKey,
                mType,
                mId,
                info?.Title ?? string.Empty
            );
        }

        return new StatisticsReport
        {
            StartDate = startDate,
            EndDate = endDate,
            ActiveDays = activeDates.Count,
            CurrentStreakDays = currentStreak,
            LongestStreakDays = longestStreak,
            TotalLaunchCount = launchCount,
            TotalWatchSeconds = totalWatchSec,
            ContentEquivalentSeconds = contentEqSec,
            LocalWatchSeconds = localWatchSec,
            OnlineWatchSeconds = Math.Max(0, totalWatchSec - localWatchSec),
            DistinctMediaCount = mediaItems.Count,
            TotalEpisodePlays = totalEpisodePlays,
            TotalCompletedEpisodes = totalCompletedEpisodes,
            TotalPostReads = totalPostReads,
            TotalPostReadSeconds = totalPostReadSec,
            TotalSearchCount = totalSearchCount,
            DanmakuSentCount = danmakuSent,
            CommentSentCount = commentSent,
            DramaReviewSentCount = reviewSent,
            LikeCount = likeCount,
            FavoriteCount = favoriteCount,
            FollowCount = followCount,
            ReservationCount = reservationCount,
            ShareCount = shareCount,
            DownloadCompletedCount = downloadCount,
            ScreenshotCount = screenshotCount,
            DanmakuOnWatchSeconds = danmakuOnSec,
            HourlyWatchSeconds = hourly,
            WeekdayWatchSeconds = weekday,
            DailyTrend = trend,
            TopMedia =
            [
                .. mediaItems
                    .OrderByDescending(x => x.WatchSeconds)
                    .ThenByDescending(x => x.PlayCount)
                    .Take(50),
            ],
            TopCategories = ToRankedMetrics(categoryAgg, 20),
            TopTags = ToRankedMetrics(tagAgg, 30),
            TopAuthors = ToRankedMetrics(authorAgg, 20),
            TopCredits = ToRankedMetrics(creditAgg, 20),
            TopSearchKeywords =
            [
                .. keywordMap
                    .OrderByDescending(kv => kv.Value)
                    .Take(50)
                    .Select(kv => new RankedCountItem(kv.Key, kv.Value)),
            ],
            SpeedDistribution = speedMap,
            QualityDistribution = qualityMap,
            DisplayModeDistribution = displayModeMap,
            LatestNightSession = nightHighlight,
        };
    }

    private static (int CurrentStreak, int LongestStreak) ComputeStreaks(
        HashSet<DateOnly> activeDates,
        DateOnly endDate
    )
    {
        if (activeDates.Count == 0)
        {
            return (0, 0);
        }

        List<DateOnly> sorted = [.. activeDates.OrderBy(d => d)];
        int longest = 1;
        int run = 1;
        for (int i = 1; i < sorted.Count; i++)
        {
            if (sorted[i].DayNumber - sorted[i - 1].DayNumber == 1)
            {
                run++;
                if (run > longest)
                {
                    longest = run;
                }
            }
            else
            {
                run = 1;
            }
        }

        int current = 0;
        DateOnly cursor = activeDates.Contains(endDate)
            ? endDate
            : (activeDates.Contains(endDate.AddDays(-1)) ? endDate.AddDays(-1) : default);
        if (cursor != default)
        {
            while (activeDates.Contains(cursor))
            {
                current++;
                cursor = cursor.AddDays(-1);
            }
        }

        return (current, longest);
    }

    private static void AddMetric(
        Dictionary<string, (long Seconds, HashSet<string> Media)> map,
        string name,
        long seconds,
        string mediaKey
    )
    {
        if (!map.TryGetValue(name, out (long Seconds, HashSet<string> Media) entry))
        {
            entry = (0, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        }
        entry.Seconds += seconds;
        entry.Media.Add(mediaKey);
        map[name] = entry;
    }

    private static IReadOnlyList<RankedMetricItem> ToRankedMetrics(
        Dictionary<string, (long Seconds, HashSet<string> Media)> map,
        int limit
    ) =>
        [
            .. map.OrderByDescending(kv => kv.Value.Seconds)
                .ThenByDescending(kv => kv.Value.Media.Count)
                .Take(limit)
                .Select(kv => new RankedMetricItem(kv.Key, kv.Value.Seconds, kv.Value.Media.Count)),
        ];

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _authService.StateChanged -= OnAuthStateChanged;
        _saveDebouncer.Dispose();
        _lock.Dispose();
    }

    private sealed class MediaAccumulator(string mediaKey, MediaType mediaType, string mediaId)
    {
        public string MediaKey { get; } = mediaKey;
        public MediaType MediaType { get; } = mediaType;
        public string MediaId { get; } = mediaId;
        public long WatchSeconds { get; set; }
        public long ContentEquivalentSeconds { get; set; }
        public int PlayCount { get; set; }
        public int CompletedCount { get; set; }
        public HashSet<string> WatchedVideoIds { get; } = [with(StringComparer.OrdinalIgnoreCase)];
    }

    private sealed class FlusherRegistration(StatisticsService owner, Func<Task> flusher)
        : IDisposable
    {
        private bool _removed;

        public void Dispose()
        {
            if (_removed)
            {
                return;
            }
            _removed = true;
            lock (owner._flusherGate)
            {
                owner._activeFlushers.Remove(flusher);
            }
        }
    }
}
