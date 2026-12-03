using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 播放/阅读历史记录服务实现（统一支持 6 种内容类型，登录与未登录隔离分文件缓存）.
/// </summary>
public sealed class HistoryService : IHistoryService
{
    private readonly PhoenixReadApiClient _apiClient;
    private readonly IAuthenticationService _authService;
    private readonly ILogger<HistoryService> _logger;
    private readonly string _folderPath;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private readonly Dictionary<HistoryContentType, object> _buckets = [];
    private string? _cachedUserKey;

    private sealed class HistoryBucket<T>(
        Func<T, string> idSelector,
        string fileName,
        bool persistToDisk = true
    )
    {
        public Func<T, string> IdSelector { get; } = idSelector;
        public string FileName { get; } = fileName;
        public bool PersistToDisk { get; } = persistToDisk;
        public List<HistoryItem<T>>? Items { get; set; }
    }

    /// <inheritdoc/>
    public event EventHandler? HistoryChanged;

    public HistoryService(
        PhoenixReadApiClient apiClient,
        IAuthenticationService authService,
        IPathService pathService,
        ILogger<HistoryService> logger
    )
    {
        _apiClient = apiClient;
        _authService = authService;
        _logger = logger;
        _folderPath = pathService.HistoryFolderPath;

        _buckets[HistoryContentType.Drama] = new HistoryBucket<Drama>(d => d.Id, "drama.json");
        _buckets[HistoryContentType.VideoAlbum] = new HistoryBucket<VideoAlbum>(
            a => a.Id,
            "video_album.json"
        );
        _buckets[HistoryContentType.ShortVideo] = new HistoryBucket<ShortVideo>(
            s => !string.IsNullOrWhiteSpace(s.VideoId) ? s.VideoId : s.Id,
            "short_video.json"
        );
        _buckets[HistoryContentType.Post] = new HistoryBucket<Post>(p => p.Id, "post.json");
        _buckets[HistoryContentType.Novel] = new HistoryBucket<BookHistoryItem>(
            b =>
                b.Value switch
                {
                    Novel n => n.Id,
                    Comic c => c.Id,
                    _ => string.Empty,
                },
            "book.json",
            persistToDisk: false
        );
        _buckets[HistoryContentType.Audiobook] = new HistoryBucket<Audiobook>(
            a => a.Id,
            "audiobook.json"
        );

        EnsureDirectory();
        _authService.StateChanged += OnAuthStateChanged;
    }

    private void EnsureDirectory()
    {
        try
        {
            Directory.CreateDirectory(_folderPath);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"创建历史记录数据目录失败: {_folderPath}");
        }
    }

    private void OnAuthStateChanged(object? sender, bool isAuthenticated)
    {
        _lock.Wait();
        try
        {
            ResetCachesLocked();
        }
        finally
        {
            _lock.Release();
        }

        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ResetCachesLocked()
    {
        foreach (object bucketObj in _buckets.Values)
        {
            switch (bucketObj)
            {
                case HistoryBucket<Drama> b:
                    b.Items = null;
                    break;
                case HistoryBucket<VideoAlbum> b:
                    b.Items = null;
                    break;
                case HistoryBucket<ShortVideo> b:
                    b.Items = null;
                    break;
                case HistoryBucket<Post> b:
                    b.Items = null;
                    break;
                case HistoryBucket<BookHistoryItem> b:
                    b.Items = null;
                    break;
                case HistoryBucket<Audiobook> b:
                    b.Items = null;
                    break;
            }
        }

        _cachedUserKey = null;
    }

    private string GetCurrentUserKey() =>
        _authService.IsAuthenticated && !string.IsNullOrWhiteSpace(_authService.CurrentUser?.Id)
            ? _authService.CurrentUser.Id
            : "anonymous";

    private string GetStorageFilePath(string fileName)
    {
        string targetDir = Path.Combine(_folderPath, GetCurrentUserKey());
        Directory.CreateDirectory(targetDir);

        return Path.Combine(targetDir, fileName);
    }

    private HistoryBucket<T> GetBucket<T>(HistoryContentType type) =>
        (HistoryBucket<T>)_buckets[type];

    private async Task<HistoryBucket<T>> EnsureLoadedLockedAsync<T>(
        HistoryContentType type,
        CancellationToken cancellationToken
    )
    {
        string userKey = GetCurrentUserKey();
        if (_cachedUserKey != userKey)
        {
            ResetCachesLocked();
            _cachedUserKey = userKey;
        }

        HistoryBucket<T> bucket = GetBucket<T>(type);
        if (bucket.Items is not null)
        {
            return bucket;
        }

        if (!bucket.PersistToDisk)
        {
            bucket.Items = [];
            return bucket;
        }

        string filePath = GetStorageFilePath(bucket.FileName);
        if (File.Exists(filePath))
        {
            try
            {
                string json = await File.ReadAllTextAsync(filePath, cancellationToken);
                List<HistoryItem<T>>? items = JsonAotSerializer.Deserialize<List<HistoryItem<T>>>(
                    json
                );
                bucket.Items = items ?? [];
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"加载本地历史记录文件失败: {filePath}");
                bucket.Items = [];
            }
        }
        else
        {
            bucket.Items = [];
        }

        return bucket;
    }

    private async Task SaveBucketLockedAsync<T>(
        HistoryBucket<T> bucket,
        CancellationToken cancellationToken
    )
    {
        if (!bucket.PersistToDisk)
        {
            return;
        }

        try
        {
            string filePath = GetStorageFilePath(bucket.FileName);
            string json = JsonAotSerializer.Serialize(bucket.Items ?? []);
            await File.WriteAllTextAsync(filePath, json, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"保存本地历史记录失败: {bucket.FileName}");
        }
    }

    private async Task ReportOnlineAsync(
        HistoryUpdate historyUpdate,
        ProgressUpdate? progressUpdate,
        CancellationToken cancellationToken
    )
    {
        if (!_authService.IsAuthenticated)
        {
            return;
        }

        try
        {
            await _apiClient.ReportHistoryAsync(historyUpdate, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(
                ex,
                $"上报历史记录失败: Type={historyUpdate.ContentType}, TargetId={historyUpdate.TargetId}"
            );
        }

        if (progressUpdate is not null)
        {
            try
            {
                await _apiClient.ReportProgressAsync(progressUpdate, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(
                    ex,
                    $"上报精细播放进度失败: Type={progressUpdate.ContentType}, TargetId={progressUpdate.TargetId}"
                );
            }
        }
    }

    private async Task UpsertLocalHistoryAsync<T>(
        HistoryContentType type,
        string targetId,
        HistoryItem<T> item,
        CancellationToken cancellationToken
    )
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            HistoryBucket<T> bucket = await EnsureLoadedLockedAsync<T>(type, cancellationToken);
            bucket.Items!.RemoveAll(x =>
                string.Equals(
                    bucket.IdSelector(x.Target),
                    targetId,
                    StringComparison.OrdinalIgnoreCase
                )
            );
            bucket.Items.Insert(0, item);
            await SaveBucketLockedAsync(bucket, cancellationToken);
        }
        finally
        {
            _lock.Release();
        }

        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc/>
    public async Task ReportDramaHistoryAsync(
        string dramaId,
        string videoId,
        int episodeNumber,
        long currentPositionMs,
        long durationMs,
        Drama? drama = null,
        bool reportOnline = true,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dramaId);
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        long posMs = Math.Max(0, currentPositionMs);
        int epNum = episodeNumber > 0 ? episodeNumber : 1;

        if (reportOnline)
        {
            await ReportOnlineAsync(
                HistoryUpdate.FromDrama(dramaId, videoId, epNum, posMs, posMs, nowMs),
                ProgressUpdate.FromDrama(
                    dramaId,
                    videoId,
                    posMs,
                    Math.Max(0, durationMs),
                    epNum - 1,
                    nowMs
                ),
                cancellationToken
            );
        }

        HistoryItem<Drama> item = new()
        {
            Id = dramaId,
            Target = drama ?? new Drama { Id = dramaId },
            VideoId = videoId,
            EpisodeNumber = epNum,
            CurrentPositionMs = posMs,
            AccumulatedPlayTimeMs = posMs,
            DurationMs = Math.Max(0, durationMs),
            UpdatedAtUnixMilliseconds = nowMs,
        };

        await UpsertLocalHistoryAsync(HistoryContentType.Drama, dramaId, item, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task ReportVideoAlbumHistoryAsync(
        string albumId,
        string videoId,
        int videoIndex,
        long currentPositionMs,
        long durationMs,
        VideoAlbum? album = null,
        bool reportOnline = true,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(albumId);
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        long posMs = Math.Max(0, currentPositionMs);
        int epNum = videoIndex > 0 ? videoIndex : 1;

        if (reportOnline)
        {
            await ReportOnlineAsync(
                HistoryUpdate.FromVideoAlbum(albumId, videoId, epNum, posMs, posMs, nowMs),
                ProgressUpdate.FromVideoAlbum(
                    albumId,
                    videoId,
                    posMs,
                    Math.Max(0, durationMs),
                    epNum - 1,
                    nowMs
                ),
                cancellationToken
            );
        }

        HistoryItem<VideoAlbum> item = new()
        {
            Id = albumId,
            Target = album ?? new VideoAlbum { Id = albumId },
            VideoId = videoId,
            EpisodeNumber = epNum,
            CurrentPositionMs = posMs,
            AccumulatedPlayTimeMs = posMs,
            DurationMs = Math.Max(0, durationMs),
            UpdatedAtUnixMilliseconds = nowMs,
        };

        await UpsertLocalHistoryAsync(
            HistoryContentType.VideoAlbum,
            albumId,
            item,
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public async Task ReportShortVideoHistoryAsync(
        string videoId,
        long currentPositionMs,
        long durationMs,
        ShortVideo? video = null,
        bool reportOnline = true,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(videoId);
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        long posMs = Math.Max(0, currentPositionMs);

        if (reportOnline)
        {
            await ReportOnlineAsync(
                HistoryUpdate.FromShortVideo(videoId, posMs, posMs, nowMs),
                ProgressUpdate.FromShortVideo(videoId, posMs, Math.Max(0, durationMs), 0, nowMs),
                cancellationToken
            );
        }

        HistoryItem<ShortVideo> item = new()
        {
            Id = videoId,
            Target = video ?? new ShortVideo { Id = videoId, VideoId = videoId },
            VideoId = videoId,
            EpisodeNumber = 1,
            CurrentPositionMs = posMs,
            AccumulatedPlayTimeMs = posMs,
            DurationMs = Math.Max(0, durationMs),
            UpdatedAtUnixMilliseconds = nowMs,
        };

        await UpsertLocalHistoryAsync(
            HistoryContentType.ShortVideo,
            videoId,
            item,
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public async Task ReportPostHistoryAsync(
        string postId,
        Post? post = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(postId);
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        await ReportOnlineAsync(
            HistoryUpdate.FromPost(postId, nowMs),
            progressUpdate: null,
            cancellationToken
        );

        HistoryItem<Post> item = new()
        {
            Id = postId,
            Target = post ?? new Post { Id = postId },
            UpdatedAtUnixMilliseconds = nowMs,
        };

        await UpsertLocalHistoryAsync(HistoryContentType.Post, postId, item, cancellationToken);
    }

    private async Task<HistoryPage<T>> GetHistoryCoreAsync<T>(
        HistoryContentType type,
        Func<int, int, CancellationToken, Task<HistoryPage<T>>> remoteFetcher,
        int count,
        int offset,
        CancellationToken cancellationToken
    )
    {
        int clampedCount = Math.Clamp(count, 1, 50);
        int normalizedOffset = Math.Max(0, offset);

        if (_authService.IsAuthenticated)
        {
            try
            {
                HistoryPage<T> remotePage = await remoteFetcher(
                    normalizedOffset,
                    clampedCount,
                    cancellationToken
                );

                if (normalizedOffset == 0)
                {
                    await _lock.WaitAsync(cancellationToken);
                    try
                    {
                        HistoryBucket<T> bucket = await EnsureLoadedLockedAsync<T>(
                            type,
                            cancellationToken
                        );
                        bucket.Items = [.. remotePage.Items];
                        await SaveBucketLockedAsync(bucket, cancellationToken);
                    }
                    finally
                    {
                        _lock.Release();
                    }
                }

                return remotePage;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"获取在线历史失败 (Type={type})，回退到本地缓存");
            }
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            HistoryBucket<T> bucket = await EnsureLoadedLockedAsync<T>(type, cancellationToken);
            List<HistoryItem<T>> all = bucket.Items ?? [];
            List<HistoryItem<T>> sliced = [.. all.Skip(normalizedOffset).Take(clampedCount)];
            int nextOffset = normalizedOffset + sliced.Count;

            return new HistoryPage<T>
            {
                Items = sliced,
                Total = all.Count,
                NextOffset = nextOffset,
                HasMore = nextOffset < all.Count,
            };
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc/>
    public Task<HistoryPage<Drama>> GetDramaHistoryAsync(
        int count = 20,
        int offset = 0,
        CancellationToken cancellationToken = default
    ) =>
        GetHistoryCoreAsync(
            HistoryContentType.Drama,
            (off, cnt, ct) => _apiClient.GetDramaHistoryAsync(off, cnt, cancellationToken: ct),
            count,
            offset,
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<HistoryPage<VideoAlbum>> GetVideoAlbumHistoryAsync(
        int count = 20,
        int offset = 0,
        CancellationToken cancellationToken = default
    ) =>
        GetHistoryCoreAsync(
            HistoryContentType.VideoAlbum,
            (off, cnt, ct) => _apiClient.GetVideoAlbumHistoryAsync(off, cnt, cancellationToken: ct),
            count,
            offset,
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<HistoryPage<ShortVideo>> GetShortVideoHistoryAsync(
        int count = 20,
        int offset = 0,
        CancellationToken cancellationToken = default
    ) =>
        GetHistoryCoreAsync(
            HistoryContentType.ShortVideo,
            (off, cnt, ct) => _apiClient.GetShortVideoHistoryAsync(off, cnt, cancellationToken: ct),
            count,
            offset,
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<HistoryPage<Post>> GetPostHistoryAsync(
        int count = 20,
        int offset = 0,
        CancellationToken cancellationToken = default
    ) =>
        GetHistoryCoreAsync(
            HistoryContentType.Post,
            (off, cnt, ct) => _apiClient.GetPostHistoryAsync(off, cnt, cancellationToken: ct),
            count,
            offset,
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<HistoryPage<BookHistoryItem>> GetBookHistoryAsync(
        int count = 20,
        int offset = 0,
        CancellationToken cancellationToken = default
    ) =>
        GetHistoryCoreAsync(
            HistoryContentType.Novel,
            (off, cnt, ct) => _apiClient.GetBookHistoryAsync(off, cnt, cancellationToken: ct),
            count,
            offset,
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<HistoryPage<Audiobook>> GetAudiobookHistoryAsync(
        int count = 20,
        int offset = 0,
        CancellationToken cancellationToken = default
    ) =>
        GetHistoryCoreAsync(
            HistoryContentType.Audiobook,
            (off, cnt, ct) => _apiClient.GetAudiobookHistoryAsync(off, cnt, cancellationToken: ct),
            count,
            offset,
            cancellationToken
        );

    /// <inheritdoc/>
    public async Task DeleteHistoryAsync(
        HistoryDeleteEntry entry,
        bool deleteOnline = true,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (deleteOnline)
        {
            try
            {
                await _apiClient.DeleteHistoryAsync([entry], cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"删除在线历史记录失败: TargetId={entry.TargetId}");
            }
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            switch (entry.ContentType)
            {
                case HistoryContentType.Drama:
                    await RemoveLocalEntryLockedAsync<Drama>(
                        entry.ContentType,
                        entry.TargetId,
                        cancellationToken
                    );
                    break;
                case HistoryContentType.VideoAlbum:
                    await RemoveLocalEntryLockedAsync<VideoAlbum>(
                        entry.ContentType,
                        entry.TargetId,
                        cancellationToken
                    );
                    break;
                case HistoryContentType.ShortVideo:
                    await RemoveLocalEntryLockedAsync<ShortVideo>(
                        entry.ContentType,
                        !string.IsNullOrWhiteSpace(entry.VideoId) ? entry.VideoId : entry.TargetId,
                        cancellationToken
                    );
                    break;
                case HistoryContentType.Post:
                    await RemoveLocalEntryLockedAsync<Post>(
                        entry.ContentType,
                        entry.TargetId,
                        cancellationToken
                    );
                    break;
                case HistoryContentType.Novel:
                    await RemoveLocalEntryLockedAsync<BookHistoryItem>(
                        entry.ContentType,
                        entry.TargetId,
                        cancellationToken
                    );
                    break;
                case HistoryContentType.Audiobook:
                    await RemoveLocalEntryLockedAsync<Audiobook>(
                        entry.ContentType,
                        entry.TargetId,
                        cancellationToken
                    );
                    break;
            }
        }
        finally
        {
            _lock.Release();
        }

        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task RemoveLocalEntryLockedAsync<T>(
        HistoryContentType type,
        string targetId,
        CancellationToken cancellationToken
    )
    {
        HistoryBucket<T> bucket = await EnsureLoadedLockedAsync<T>(type, cancellationToken);
        int removed = bucket.Items!.RemoveAll(x =>
            string.Equals(bucket.IdSelector(x.Target), targetId, StringComparison.OrdinalIgnoreCase)
        );
        if (removed > 0)
        {
            await SaveBucketLockedAsync(bucket, cancellationToken);
        }
    }

    /// <inheritdoc/>
    public async Task ClearHistoryAsync(
        HistoryContentType contentType = HistoryContentType.Drama,
        CancellationToken cancellationToken = default
    )
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            List<HistoryDeleteEntry> remoteEntries = [];
            switch (contentType)
            {
                case HistoryContentType.Drama:
                    remoteEntries = await ClearBucketLockedAsync<Drama>(
                        contentType,
                        cancellationToken
                    );
                    break;
                case HistoryContentType.VideoAlbum:
                    remoteEntries = await ClearBucketLockedAsync<VideoAlbum>(
                        contentType,
                        cancellationToken
                    );
                    break;
                case HistoryContentType.ShortVideo:
                    remoteEntries = await ClearBucketLockedAsync<ShortVideo>(
                        contentType,
                        cancellationToken
                    );
                    break;
                case HistoryContentType.Post:
                    remoteEntries = await ClearBucketLockedAsync<Post>(
                        contentType,
                        cancellationToken
                    );
                    break;
                case HistoryContentType.Novel:
                {
                    HistoryBucket<BookHistoryItem> bucket =
                        await EnsureLoadedLockedAsync<BookHistoryItem>(
                            contentType,
                            cancellationToken
                        );
                    remoteEntries =
                    [
                        .. (bucket.Items ?? [])
                            .Select(x =>
                                x.Target.Value switch
                                {
                                    Novel n => HistoryDeleteEntry.FromNovel(n.Id),
                                    Comic c => HistoryDeleteEntry.FromNovel(c.Id),
                                    _ => null,
                                }
                            )
                            .OfType<HistoryDeleteEntry>(),
                    ];
                    bucket.Items = [];
                    string filePath = GetStorageFilePath(bucket.FileName);
                    if (File.Exists(filePath))
                    {
                        File.Delete(filePath);
                    }
                    break;
                }
                case HistoryContentType.Audiobook:
                    remoteEntries = await ClearBucketLockedAsync<Audiobook>(
                        contentType,
                        cancellationToken
                    );
                    break;
            }

            if (_authService.IsAuthenticated && remoteEntries.Count > 0)
            {
                try
                {
                    await _apiClient.DeleteHistoryAsync(remoteEntries, cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.ZLogWarning(ex, $"清空在线历史失败: Type={contentType}");
                }
            }
        }
        finally
        {
            _lock.Release();
        }

        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task<List<HistoryDeleteEntry>> ClearBucketLockedAsync<T>(
        HistoryContentType type,
        CancellationToken cancellationToken
    )
    {
        HistoryBucket<T> bucket = await EnsureLoadedLockedAsync<T>(type, cancellationToken);
        List<HistoryDeleteEntry> entries =
        [
            .. (bucket.Items ?? []).Select(HistoryDeleteEntry.FromItem),
        ];
        bucket.Items = [];

        string filePath = GetStorageFilePath(bucket.FileName);
        if (File.Exists(filePath))
        {
            File.Delete(filePath);
        }

        return entries;
    }
}
