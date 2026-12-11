using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.Storage;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 播放/阅读历史记录服务实现（统一支持 6 种内容类型，登录与未登录隔离分文件缓存）.
/// </summary>
public sealed class HistoryService : IHistoryService
{
    private readonly PhoenixReadApiClient _apiClient;
    private readonly IAuthenticationService _authService;
    private readonly IPathService _pathService;
    private readonly ILogger<HistoryService> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private readonly Dictionary<PhoenixContentType, object> _buckets = [];
    private readonly Dictionary<PhoenixContentType, object> _localBuckets = [];
    private string? _cachedUserKey;

    private sealed class HistoryBucket<T>(
        Func<T, string> idSelector,
        string fileName,
        Func<List<HistoryItem<T>>, string> serializer,
        Func<string, List<HistoryItem<T>>> deserializer,
        bool persistToDisk = true
    )
    {
        public Func<T, string> IdSelector { get; } = idSelector;
        public string FileName { get; } = fileName;
        public Func<List<HistoryItem<T>>, string> Serializer { get; } = serializer;
        public Func<string, List<HistoryItem<T>>> Deserializer { get; } = deserializer;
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
        _pathService = pathService;
        _logger = logger;

        RegisterBucketPair<Drama, StoredDrama>(
            PhoenixContentType.Drama,
            d => d.Id,
            "drama.json",
            "local_drama.json",
            d => d.ToStored(),
            s => s.ToApi(),
            s => s.Id
        );
        RegisterBucketPair<VideoAlbum, StoredVideoAlbum>(
            PhoenixContentType.VideoAlbum,
            a => a.Id,
            "video_album.json",
            "local_video_album.json",
            a => a.ToStored(),
            s => s.ToApi(),
            s => s.Id
        );
        RegisterBucketPair<ShortVideo, StoredShortVideo>(
            PhoenixContentType.ShortVideo,
            s => !string.IsNullOrWhiteSpace(s.VideoId) ? s.VideoId : s.Id,
            "short_video.json",
            "local_short_video.json",
            s => s.ToStored(),
            s => s.ToApi(),
            s => !string.IsNullOrWhiteSpace(s.VideoId) ? s.VideoId : s.Id
        );
        RegisterBucketPair<Post, StoredPost>(
            PhoenixContentType.Post,
            p => p.Id,
            "post.json",
            "local_post.json",
            p => p.ToStored(),
            s => s.ToApi(),
            s => s.Id
        );
        RegisterBucketPair<BookHistoryItem, StoredBook>(
            PhoenixContentType.Book,
            b =>
                b.Value switch
                {
                    Novel n => n.Id,
                    Comic c => c.Id,
                    _ => string.Empty,
                },
            "book.json",
            "local_book.json",
            b => b.ToStored(),
            s => s.ToBookHistoryItem(),
            s => s.Id
        );
        RegisterBucketPair<Audiobook, StoredAudiobook>(
            PhoenixContentType.Audiobook,
            a => a.Id,
            "audiobook.json",
            "local_audiobook.json",
            a => a.ToStored(),
            s => s.ToApi(),
            s => s.Id
        );

        _authService.StateChanged += OnAuthStateChanged;
    }

    private void RegisterBucketPair<TApi, TStored>(
        PhoenixContentType type,
        Func<TApi, string> idSelector,
        string onlineFileName,
        string localFileName,
        Func<TApi, TStored> toStored,
        Func<TStored, TApi> toApi,
        Func<TStored, string> storedIdSelector
    )
    {
        string Serialize(List<HistoryItem<TApi>> items) =>
            StorageModelMapper.SerializeList(items, item => item.ToStored(toStored));

        List<HistoryItem<TApi>> Deserialize(string json) =>
            StorageModelMapper.DeserializeList<StoredHistoryItem<TStored>, HistoryItem<TApi>>(
                json,
                item => item.ToApi(toApi, storedIdSelector(item.Target))
            );

        _buckets[type] = new HistoryBucket<TApi>(
            idSelector,
            onlineFileName,
            Serialize,
            Deserialize
        );
        _localBuckets[type] = new HistoryBucket<TApi>(
            idSelector,
            localFileName,
            Serialize,
            Deserialize
        );
    }

    private int _authEpoch;

    private void OnAuthStateChanged(object? sender, bool isAuthenticated)
    {
        int epoch = Interlocked.Increment(ref _authEpoch);
        _ = ResetCachesOnAuthChangedAsync(epoch);
    }

    private async Task ResetCachesOnAuthChangedAsync(int epoch)
    {
        await _lock.WaitAsync();
        try
        {
            if (epoch == Volatile.Read(ref _authEpoch))
            {
                ResetCachesLocked();
            }
        }
        finally
        {
            _lock.Release();
        }

        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ResetCachesLocked()
    {
        foreach (object bucketObj in _buckets.Values.Concat(_localBuckets.Values))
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
        string targetDir = _pathService.GetUserFolderPath(GetCurrentUserKey(), "History");
        return Path.Combine(targetDir, fileName);
    }

    private HistoryBucket<T> GetBucket<T>(PhoenixContentType type, bool isLocal = false) =>
        isLocal && _localBuckets.TryGetValue(type, out object? localBucket)
            ? (HistoryBucket<T>)localBucket
            : (HistoryBucket<T>)_buckets[type];

    private async Task<HistoryBucket<T>> EnsureLoadedLockedAsync<T>(
        PhoenixContentType type,
        CancellationToken cancellationToken,
        bool isLocal = false
    )
    {
        string userKey = GetCurrentUserKey();
        if (_cachedUserKey != userKey)
        {
            ResetCachesLocked();
            _cachedUserKey = userKey;
        }

        HistoryBucket<T> bucket = GetBucket<T>(type, isLocal);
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
                bucket.Items = bucket.Deserializer(json);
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
            string json = bucket.Serializer(bucket.Items ?? []);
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
        PhoenixContentType type,
        string targetId,
        HistoryItem<T> item,
        CancellationToken cancellationToken,
        bool isLocal = false
    )
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            HistoryBucket<T> bucket = await EnsureLoadedLockedAsync<T>(
                type,
                cancellationToken,
                isLocal
            );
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

        await UpsertLocalHistoryAsync(
            PhoenixContentType.Drama,
            dramaId,
            item,
            cancellationToken,
            isLocal: !reportOnline
        );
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
            PhoenixContentType.VideoAlbum,
            albumId,
            item,
            cancellationToken,
            isLocal: !reportOnline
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
            PhoenixContentType.ShortVideo,
            videoId,
            item,
            cancellationToken,
            isLocal: !reportOnline
        );
    }

    /// <inheritdoc/>
    public async Task ReportPostHistoryAsync(
        string postId,
        Post? post = null,
        bool reportOnline = true,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(postId);
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        if (reportOnline)
        {
            await ReportOnlineAsync(
                HistoryUpdate.FromPost(postId, nowMs),
                progressUpdate: null,
                cancellationToken
            );
        }

        HistoryItem<Post> item = new()
        {
            Id = postId,
            Target = post ?? new Post { Id = postId },
            UpdatedAtUnixMilliseconds = nowMs,
        };

        await UpsertLocalHistoryAsync(
            PhoenixContentType.Post,
            postId,
            item,
            cancellationToken,
            isLocal: !reportOnline
        );
    }

    private async Task<HistoryPage<T>> GetHistoryCoreAsync<T>(
        PhoenixContentType type,
        Func<int, int, CancellationToken, Task<HistoryPage<T>>> remoteFetcher,
        int count,
        int offset,
        CancellationToken cancellationToken,
        Func<List<HistoryItem<T>>, CancellationToken, Task<List<HistoryItem<T>>>>? hydrator = null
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

                List<HistoryItem<T>> finalItems = [.. (remotePage.Items ?? [])];
                if (hydrator is not null && finalItems.Count > 0)
                {
                    try
                    {
                        finalItems = await hydrator(finalItems, cancellationToken);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.ZLogWarning(ex, $"历史记录详情补全失败 (Type={type})");
                    }
                }

                if (normalizedOffset == 0)
                {
                    await _lock.WaitAsync(cancellationToken);
                    try
                    {
                        HistoryBucket<T> bucket = await EnsureLoadedLockedAsync<T>(
                            type,
                            cancellationToken
                        );
                        bucket.Items = [.. finalItems];
                        await SaveBucketLockedAsync(bucket, cancellationToken);
                    }
                    finally
                    {
                        _lock.Release();
                    }
                }

                return new HistoryPage<T>
                {
                    Items = finalItems,
                    Total = remotePage.Total,
                    NextOffset = remotePage.NextOffset,
                    HasMore = remotePage.HasMore,
                };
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
            PhoenixContentType.Drama,
            (off, cnt, ct) => _apiClient.GetDramaHistoryAsync(off, cnt, cancellationToken: ct),
            count,
            offset,
            cancellationToken,
            HydrateDramaHistoryAsync
        );

    /// <inheritdoc/>
    public Task<HistoryPage<VideoAlbum>> GetVideoAlbumHistoryAsync(
        int count = 20,
        int offset = 0,
        CancellationToken cancellationToken = default
    ) =>
        GetHistoryCoreAsync(
            PhoenixContentType.VideoAlbum,
            (off, cnt, ct) => _apiClient.GetVideoAlbumHistoryAsync(off, cnt, cancellationToken: ct),
            count,
            offset,
            cancellationToken,
            HydrateVideoAlbumHistoryAsync
        );

    /// <inheritdoc/>
    public Task<HistoryPage<ShortVideo>> GetShortVideoHistoryAsync(
        int count = 20,
        int offset = 0,
        CancellationToken cancellationToken = default
    ) =>
        GetHistoryCoreAsync(
            PhoenixContentType.ShortVideo,
            (off, cnt, ct) => _apiClient.GetShortVideoHistoryAsync(off, cnt, cancellationToken: ct),
            count,
            offset,
            cancellationToken,
            HydrateShortVideoHistoryAsync
        );

    /// <inheritdoc/>
    public Task<HistoryPage<Post>> GetPostHistoryAsync(
        int count = 20,
        int offset = 0,
        CancellationToken cancellationToken = default
    ) =>
        GetHistoryCoreAsync(
            PhoenixContentType.Post,
            (off, cnt, ct) => _apiClient.GetPostHistoryAsync(off, cnt, cancellationToken: ct),
            count,
            offset,
            cancellationToken,
            HydratePostHistoryAsync
        );

    /// <inheritdoc/>
    public Task<HistoryPage<BookHistoryItem>> GetBookHistoryAsync(
        int count = 20,
        int offset = 0,
        CancellationToken cancellationToken = default
    ) =>
        GetHistoryCoreAsync(
            PhoenixContentType.Book,
            (off, cnt, ct) => _apiClient.GetBookHistoryAsync(off, cnt, cancellationToken: ct),
            count,
            offset,
            cancellationToken,
            HydrateBookHistoryAsync
        );

    /// <inheritdoc/>
    public Task<HistoryPage<Audiobook>> GetAudiobookHistoryAsync(
        int count = 20,
        int offset = 0,
        CancellationToken cancellationToken = default
    ) =>
        GetHistoryCoreAsync(
            PhoenixContentType.Audiobook,
            (off, cnt, ct) => _apiClient.GetAudiobookHistoryAsync(off, cnt, cancellationToken: ct),
            count,
            offset,
            cancellationToken,
            HydrateAudiobookHistoryAsync
        );

    private async Task<List<HistoryItem<Drama>>> HydrateDramaHistoryAsync(
        List<HistoryItem<Drama>> items,
        CancellationToken ct
    )
    {
        List<string> ids =
        [
            .. items
                .Select(static i => i.Target.Id)
                .Where(static id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.Ordinal),
        ];
        if (ids.Count == 0)
        {
            return items;
        }

        Dictionary<string, Drama> detailMap = [with(StringComparer.Ordinal)];
        foreach (string[] chunk in ids.Chunk(50))
        {
            IReadOnlyList<Drama> details = await _apiClient.GetBatchDramaDetailsAsync(chunk, ct);
            foreach (Drama d in details)
            {
                if (!string.IsNullOrWhiteSpace(d.Id))
                {
                    detailMap[d.Id] = d;
                }
            }
        }

        for (int i = 0; i < items.Count; i++)
        {
            HistoryItem<Drama> item = items[i];
            if (!detailMap.TryGetValue(item.Target.Id, out Drama? full))
            {
                continue;
            }

            Drama orig = item.Target;
            items[i] = CloneHistoryItem(
                item,
                new Drama
                {
                    Id = orig.Id,
                    Title = !string.IsNullOrWhiteSpace(full.Title) ? full.Title : orig.Title,
                    Description = !string.IsNullOrWhiteSpace(full.Description)
                        ? full.Description
                        : orig.Description,
                    CoverUrl = !string.IsNullOrWhiteSpace(full.CoverUrl)
                        ? full.CoverUrl
                        : orig.CoverUrl,
                    Credits = full.Credits.Count > 0 ? full.Credits : orig.Credits,
                    Category = !string.IsNullOrWhiteSpace(full.Category)
                        ? full.Category
                        : orig.Category,
                    Tags = full.Tags.Count > 0 ? full.Tags : orig.Tags,
                    Remark = !string.IsNullOrWhiteSpace(full.Remark) ? full.Remark : orig.Remark,
                    Status = full.Status != ReleaseStatus.Unknown ? full.Status : orig.Status,
                    EpisodeCount = full.EpisodeCount > 0 ? full.EpisodeCount : orig.EpisodeCount,
                    OnlineDate = !string.IsNullOrWhiteSpace(full.OnlineDate)
                        ? full.OnlineDate
                        : orig.OnlineDate,
                    CreatedAtUnixSeconds =
                        full.CreatedAtUnixSeconds > 0
                            ? full.CreatedAtUnixSeconds
                            : orig.CreatedAtUnixSeconds,
                    Score = 0,
                    Heat = full.Heat > 0 ? full.Heat : orig.Heat,
                    PlayCount = full.PlayCount > 0 ? full.PlayCount : orig.PlayCount,
                    LikeCount = full.LikeCount > 0 ? full.LikeCount : orig.LikeCount,
                    FavoriteCount =
                        full.FavoriteCount > 0 ? full.FavoriteCount : orig.FavoriteCount,
                    IsAiGenerated = full.IsAiGenerated || orig.IsAiGenerated,
                    TrailerVideoIds =
                        full.TrailerVideoIds.Count > 0
                            ? full.TrailerVideoIds
                            : orig.TrailerVideoIds,
                }
            );
        }

        return items;
    }

    private async Task<List<HistoryItem<VideoAlbum>>> HydrateVideoAlbumHistoryAsync(
        List<HistoryItem<VideoAlbum>> items,
        CancellationToken ct
    )
    {
        using SemaphoreSlim gate = new(5, 5);
        await Task.WhenAll(
            items.Select(async item =>
            {
                string id = item.Target.Id;
                if (string.IsNullOrWhiteSpace(id))
                {
                    return;
                }

                await gate.WaitAsync(ct);
                try
                {
                    VideoAlbumDetails details = await _apiClient.GetVideoAlbumDetailsAsync(id, ct);
                    VideoAlbum full = details.Album;
                    VideoAlbum orig = item.Target;
                    VideoAlbum merged = new()
                    {
                        Id = orig.Id,
                        Title = !string.IsNullOrWhiteSpace(full.Title) ? full.Title : orig.Title,
                        Description = !string.IsNullOrWhiteSpace(full.Description)
                            ? full.Description
                            : orig.Description,
                        CoverUrl = !string.IsNullOrWhiteSpace(full.CoverUrl)
                            ? full.CoverUrl
                            : orig.CoverUrl,
                        Author = !string.IsNullOrWhiteSpace(full.Author.Name)
                            ? full.Author
                            : orig.Author,
                        Remark = !string.IsNullOrWhiteSpace(full.Remark)
                            ? full.Remark
                            : orig.Remark,
                        Status = full.Status != ReleaseStatus.Unknown ? full.Status : orig.Status,
                        VideoCount = full.VideoCount > 0 ? full.VideoCount : orig.VideoCount,
                        CreatedAtUnixSeconds =
                            full.CreatedAtUnixSeconds > 0
                                ? full.CreatedAtUnixSeconds
                                : orig.CreatedAtUnixSeconds,
                        Heat = full.Heat > 0 ? full.Heat : orig.Heat,
                        PlayCount = full.PlayCount > 0 ? full.PlayCount : orig.PlayCount,
                        LikeCount = full.LikeCount > 0 ? full.LikeCount : orig.LikeCount,
                        FavoriteCount =
                            full.FavoriteCount > 0 ? full.FavoriteCount : orig.FavoriteCount,
                        IsAiGenerated = full.IsAiGenerated || orig.IsAiGenerated,
                    };
                    int idx = items.IndexOf(item);
                    if (idx >= 0)
                    {
                        items[idx] = CloneHistoryItem(item, merged);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.ZLogWarning(ex, $"补全合集历史详情失败: AlbumId={id}");
                }
                finally
                {
                    gate.Release();
                }
            })
        );

        return items;
    }

    private async Task<List<HistoryItem<ShortVideo>>> HydrateShortVideoHistoryAsync(
        List<HistoryItem<ShortVideo>> items,
        CancellationToken ct
    )
    {
        using SemaphoreSlim gate = new(5, 5);
        await Task.WhenAll(
            items.Select(async item =>
            {
                ShortVideo orig = item.Target;
                string vid = !string.IsNullOrWhiteSpace(orig.VideoId) ? orig.VideoId : orig.Id;
                if (
                    string.IsNullOrWhiteSpace(vid)
                    || (
                        orig.Duration > TimeSpan.Zero
                        && !string.IsNullOrWhiteSpace(orig.Author.Name)
                    )
                )
                {
                    return;
                }

                await gate.WaitAsync(ct);
                try
                {
                    ShortVideo full = await _apiClient.GetShortVideoDetailsAsync(vid, ct);
                    ShortVideo merged = new()
                    {
                        Id = !string.IsNullOrWhiteSpace(orig.Id) ? orig.Id : full.Id,
                        VideoId = !string.IsNullOrWhiteSpace(orig.VideoId)
                            ? orig.VideoId
                            : full.VideoId,
                        Title = !string.IsNullOrWhiteSpace(full.Title) ? full.Title : orig.Title,
                        Description = !string.IsNullOrWhiteSpace(full.Description)
                            ? full.Description
                            : orig.Description,
                        CoverUrl = !string.IsNullOrWhiteSpace(full.CoverUrl)
                            ? full.CoverUrl
                            : orig.CoverUrl,
                        Duration = full.Duration > TimeSpan.Zero ? full.Duration : orig.Duration,
                        Author = !string.IsNullOrWhiteSpace(full.Author.Name)
                            ? full.Author
                            : orig.Author,
                        CreatedAtUnixSeconds =
                            full.CreatedAtUnixSeconds > 0
                                ? full.CreatedAtUnixSeconds
                                : orig.CreatedAtUnixSeconds,
                        PlayCount = full.PlayCount > 0 ? full.PlayCount : orig.PlayCount,
                        LikeCount = full.LikeCount > 0 ? full.LikeCount : orig.LikeCount,
                        FavoriteCount =
                            full.FavoriteCount > 0 ? full.FavoriteCount : orig.FavoriteCount,
                        CommentCount =
                            full.CommentCount > 0 ? full.CommentCount : orig.CommentCount,
                        IsAiGenerated = full.IsAiGenerated || orig.IsAiGenerated,
                    };
                    int idx = items.IndexOf(item);
                    if (idx >= 0)
                    {
                        items[idx] = CloneHistoryItem(item, merged);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.ZLogWarning(ex, $"补全短视频历史详情失败: VideoId={vid}");
                }
                finally
                {
                    gate.Release();
                }
            })
        );

        return items;
    }

    private async Task<List<HistoryItem<Post>>> HydratePostHistoryAsync(
        List<HistoryItem<Post>> items,
        CancellationToken ct
    )
    {
        using SemaphoreSlim gate = new(5, 5);
        await Task.WhenAll(
            items.Select(async item =>
            {
                Post orig = item.Target;
                if (
                    string.IsNullOrWhiteSpace(orig.Id)
                    || (orig.LikeCount > 0 && !string.IsNullOrWhiteSpace(orig.Author.Name))
                )
                {
                    return;
                }

                await gate.WaitAsync(ct);
                try
                {
                    Post full = await _apiClient.GetPostDetailsAsync(orig.Id, ct);
                    if (!string.IsNullOrWhiteSpace(full.Id))
                    {
                        int idx = items.IndexOf(item);
                        if (idx >= 0)
                        {
                            items[idx] = CloneHistoryItem(item, full);
                        }
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.ZLogWarning(ex, $"补全图文历史详情失败: PostId={orig.Id}");
                }
                finally
                {
                    gate.Release();
                }
            })
        );

        return items;
    }

    private async Task<List<HistoryItem<BookHistoryItem>>> HydrateBookHistoryAsync(
        List<HistoryItem<BookHistoryItem>> items,
        CancellationToken ct
    )
    {
        List<string> novelIds =
        [
            .. items
                .Select(static i => i.Target.Value is Novel n ? n.Id : string.Empty)
                .Where(static id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.Ordinal),
        ];
        List<string> comicIds =
        [
            .. items
                .Select(static i => i.Target.Value is Comic c ? c.Id : string.Empty)
                .Where(static id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.Ordinal),
        ];

        Dictionary<string, Novel> novelMap = [with(StringComparer.Ordinal)];
        foreach (string[] chunk in novelIds.Chunk(50))
        {
            IReadOnlyList<Novel> details = await _apiClient.GetBatchNovelDetailsAsync(chunk, ct);
            foreach (Novel n in details)
            {
                if (!string.IsNullOrWhiteSpace(n.Id))
                {
                    novelMap[n.Id] = n;
                }
            }
        }

        Dictionary<string, Comic> comicMap = [with(StringComparer.Ordinal)];
        foreach (string[] chunk in comicIds.Chunk(50))
        {
            IReadOnlyList<Comic> details = await _apiClient.GetBatchComicDetailsAsync(chunk, ct);
            foreach (Comic c in details)
            {
                if (!string.IsNullOrWhiteSpace(c.Id))
                {
                    comicMap[c.Id] = c;
                }
            }
        }

        for (int i = 0; i < items.Count; i++)
        {
            HistoryItem<BookHistoryItem> item = items[i];
            if (item.Target.Value is Novel n && novelMap.TryGetValue(n.Id, out Novel? fullNovel))
            {
                items[i] = CloneHistoryItem(
                    item,
                    new BookHistoryItem(
                        new Novel
                        {
                            Id = fullNovel.Id,
                            Title = !string.IsNullOrWhiteSpace(fullNovel.Title)
                                ? fullNovel.Title
                                : n.Title,
                            ShortTitle = fullNovel.ShortTitle,
                            Description = fullNovel.Description,
                            CoverUrl = !string.IsNullOrWhiteSpace(fullNovel.CoverUrl)
                                ? fullNovel.CoverUrl
                                : n.CoverUrl,
                            Author = fullNovel.Author,
                            Tags = fullNovel.Tags,
                            Status = fullNovel.Status,
                            StatusText = fullNovel.StatusText,
                            SerialCount = fullNovel.SerialCount,
                            Score = 0,
                        }
                    )
                );
            }
            else if (
                item.Target.Value is Comic c
                && comicMap.TryGetValue(c.Id, out Comic? fullComic)
            )
            {
                items[i] = CloneHistoryItem(
                    item,
                    new BookHistoryItem(
                        new Comic
                        {
                            Id = fullComic.Id,
                            Title = !string.IsNullOrWhiteSpace(fullComic.Title)
                                ? fullComic.Title
                                : c.Title,
                            ShortTitle = fullComic.ShortTitle,
                            Description = fullComic.Description,
                            CoverUrl = !string.IsNullOrWhiteSpace(fullComic.CoverUrl)
                                ? fullComic.CoverUrl
                                : c.CoverUrl,
                            Author = fullComic.Author,
                            Tags = fullComic.Tags,
                            Status = fullComic.Status,
                            StatusText = fullComic.StatusText,
                            SerialCount = fullComic.SerialCount,
                            Score = 0,
                        }
                    )
                );
            }
        }

        return items;
    }

    private async Task<List<HistoryItem<Audiobook>>> HydrateAudiobookHistoryAsync(
        List<HistoryItem<Audiobook>> items,
        CancellationToken ct
    )
    {
        List<string> ids =
        [
            .. items
                .Select(static i => i.Target.Id)
                .Where(static id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.Ordinal),
        ];
        if (ids.Count == 0)
        {
            return items;
        }

        Dictionary<string, Audiobook> detailMap = [with(StringComparer.Ordinal)];
        foreach (string[] chunk in ids.Chunk(50))
        {
            IReadOnlyList<Audiobook> details = await _apiClient.GetBatchAudiobookDetailsAsync(
                chunk,
                ct
            );
            foreach (Audiobook a in details)
            {
                if (!string.IsNullOrWhiteSpace(a.Id))
                {
                    detailMap[a.Id] = a;
                }
            }
        }

        for (int i = 0; i < items.Count; i++)
        {
            HistoryItem<Audiobook> item = items[i];
            if (!detailMap.TryGetValue(item.Target.Id, out Audiobook? full))
            {
                continue;
            }

            Audiobook orig = item.Target;
            items[i] = CloneHistoryItem(
                item,
                new Audiobook
                {
                    Id = orig.Id,
                    Title = !string.IsNullOrWhiteSpace(full.Title) ? full.Title : orig.Title,
                    Description = !string.IsNullOrWhiteSpace(full.Description)
                        ? full.Description
                        : orig.Description,
                    CoverUrl = !string.IsNullOrWhiteSpace(full.CoverUrl)
                        ? full.CoverUrl
                        : orig.CoverUrl,
                    Author = full.Author,
                    Category = full.Category,
                    Tags = full.Tags,
                    Status = full.Status,
                    StatusText = full.StatusText,
                    SerialCount = full.SerialCount,
                    Score = 0,
                }
            );
        }

        return items;
    }

    private static HistoryItem<T> CloneHistoryItem<T>(HistoryItem<T> source, T target) =>
        new()
        {
            Target = target,
            VideoId = source.VideoId,
            EpisodeNumber = source.EpisodeNumber,
            CurrentPositionMs = source.CurrentPositionMs,
            DurationMs = source.DurationMs,
            UpdatedAtUnixMilliseconds = source.UpdatedAtUnixMilliseconds,
        };

    /// <inheritdoc/>
    public Task<IReadOnlyList<HistoryItem<Drama>>> GetLocalDramaHistoryAsync(
        CancellationToken cancellationToken = default
    ) => GetLocalPlaybackHistoryCoreAsync<Drama>(PhoenixContentType.Drama, cancellationToken);

    /// <inheritdoc/>
    public Task<IReadOnlyList<HistoryItem<VideoAlbum>>> GetLocalVideoAlbumHistoryAsync(
        CancellationToken cancellationToken = default
    ) =>
        GetLocalPlaybackHistoryCoreAsync<VideoAlbum>(
            PhoenixContentType.VideoAlbum,
            cancellationToken
        );

    /// <inheritdoc/>
    public Task<IReadOnlyList<HistoryItem<ShortVideo>>> GetLocalShortVideoHistoryAsync(
        CancellationToken cancellationToken = default
    ) =>
        GetLocalPlaybackHistoryCoreAsync<ShortVideo>(
            PhoenixContentType.ShortVideo,
            cancellationToken
        );

    private async Task<IReadOnlyList<HistoryItem<T>>> GetLocalPlaybackHistoryCoreAsync<T>(
        PhoenixContentType type,
        CancellationToken cancellationToken
    )
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            HistoryBucket<T> bucket = await EnsureLoadedLockedAsync<T>(
                type,
                cancellationToken,
                isLocal: true
            );
            return [.. (bucket.Items ?? [])];
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<HistoryItem<Post>>> GetLocalPostHistoryAsync(
        CancellationToken cancellationToken = default
    ) => GetLocalPlaybackHistoryCoreAsync<Post>(PhoenixContentType.Post, cancellationToken);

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
            bool isLocal = !deleteOnline;
            switch (entry.ContentType)
            {
                case PhoenixContentType.Drama:
                    await RemoveLocalEntryLockedAsync<Drama>(
                        entry.ContentType,
                        entry.TargetId,
                        cancellationToken,
                        isLocal
                    );
                    break;
                case PhoenixContentType.VideoAlbum:
                    await RemoveLocalEntryLockedAsync<VideoAlbum>(
                        entry.ContentType,
                        entry.TargetId,
                        cancellationToken,
                        isLocal
                    );
                    break;
                case PhoenixContentType.ShortVideo:
                    await RemoveLocalEntryLockedAsync<ShortVideo>(
                        entry.ContentType,
                        !string.IsNullOrWhiteSpace(entry.VideoId) ? entry.VideoId : entry.TargetId,
                        cancellationToken,
                        isLocal
                    );
                    break;
                case PhoenixContentType.Post:
                    await RemoveLocalEntryLockedAsync<Post>(
                        entry.ContentType,
                        entry.TargetId,
                        cancellationToken,
                        isLocal
                    );
                    break;
                case PhoenixContentType.Book:
                    await RemoveLocalEntryLockedAsync<BookHistoryItem>(
                        entry.ContentType,
                        entry.TargetId,
                        cancellationToken
                    );
                    break;
                case PhoenixContentType.Audiobook:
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
        PhoenixContentType type,
        string targetId,
        CancellationToken cancellationToken,
        bool isLocal = false
    )
    {
        HistoryBucket<T> bucket = await EnsureLoadedLockedAsync<T>(
            type,
            cancellationToken,
            isLocal
        );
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
        PhoenixContentType contentType = PhoenixContentType.Drama,
        CancellationToken cancellationToken = default
    )
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            List<HistoryDeleteEntry> remoteEntries = [];
            switch (contentType)
            {
                case PhoenixContentType.Drama:
                    remoteEntries = await ClearBucketLockedAsync<Drama>(
                        contentType,
                        cancellationToken
                    );
                    await ClearBucketLockedAsync<Drama>(
                        contentType,
                        cancellationToken,
                        isLocal: true
                    );
                    break;
                case PhoenixContentType.VideoAlbum:
                    remoteEntries = await ClearBucketLockedAsync<VideoAlbum>(
                        contentType,
                        cancellationToken
                    );
                    await ClearBucketLockedAsync<VideoAlbum>(
                        contentType,
                        cancellationToken,
                        isLocal: true
                    );
                    break;
                case PhoenixContentType.ShortVideo:
                    remoteEntries = await ClearBucketLockedAsync<ShortVideo>(
                        contentType,
                        cancellationToken
                    );
                    await ClearBucketLockedAsync<ShortVideo>(
                        contentType,
                        cancellationToken,
                        isLocal: true
                    );
                    break;
                case PhoenixContentType.Post:
                    remoteEntries = await ClearBucketLockedAsync<Post>(
                        contentType,
                        cancellationToken
                    );
                    await ClearBucketLockedAsync<Post>(
                        contentType,
                        cancellationToken,
                        isLocal: true
                    );
                    break;
                case PhoenixContentType.Book:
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
                case PhoenixContentType.Audiobook:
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
        PhoenixContentType type,
        CancellationToken cancellationToken,
        bool isLocal = false
    )
    {
        HistoryBucket<T> bucket = await EnsureLoadedLockedAsync<T>(
            type,
            cancellationToken,
            isLocal
        );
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
