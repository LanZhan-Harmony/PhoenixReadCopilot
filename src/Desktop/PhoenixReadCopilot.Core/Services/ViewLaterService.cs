using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Storage;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 稍后再看服务实现（统一支持 7 种内容类型，按登录账号与未登录状态隔离分桶存储）.
/// </summary>
public sealed class ViewLaterService : IViewLaterService
{
    private readonly ILogger<ViewLaterService> _logger;
    private readonly IAuthenticationService _authService;
    private readonly IPathService _pathService;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private readonly Dictionary<ViewLaterType, object> _buckets = [];
    private string? _cachedUserKey;

    private sealed class ViewLaterBucket<T>(
        Func<T, string> idSelector,
        string fileName,
        Func<List<T>, string> serializer,
        Func<string, List<T>> deserializer
    )
        where T : notnull
    {
        public Func<T, string> IdSelector { get; } = idSelector;
        public string FileName { get; } = fileName;
        public Func<List<T>, string> Serializer { get; } = serializer;
        public Func<string, List<T>> Deserializer { get; } = deserializer;
        public List<T>? Items { get; set; }
        public HashSet<string> Ids { get; } = [with(StringComparer.OrdinalIgnoreCase)];
    }

    /// <inheritdoc/>
    public event EventHandler? ViewLaterChanged;

    public ViewLaterService(
        ILogger<ViewLaterService> logger,
        IPathService pathService,
        IAuthenticationService authService
    )
    {
        _logger = logger;
        _authService = authService;
        _pathService = pathService;

        _buckets[ViewLaterType.Drama] = new ViewLaterBucket<Drama>(
            d => d.Id,
            "drama.json",
            items => StorageModelMapper.SerializeList(items, x => x.ToStored()),
            json => StorageModelMapper.DeserializeList<StoredDrama, Drama>(json, x => x.ToApi())
        );
        _buckets[ViewLaterType.VideoAlbum] = new ViewLaterBucket<VideoAlbum>(
            a => a.Id,
            "video_album.json",
            items => StorageModelMapper.SerializeList(items, x => x.ToStored()),
            json =>
                StorageModelMapper.DeserializeList<StoredVideoAlbum, VideoAlbum>(json, x =>
                    x.ToApi()
                )
        );
        _buckets[ViewLaterType.ShortVideo] = new ViewLaterBucket<ShortVideo>(
            s => !string.IsNullOrWhiteSpace(s.VideoId) ? s.VideoId : s.Id,
            "short_video.json",
            items => StorageModelMapper.SerializeList(items, x => x.ToStored()),
            json =>
                StorageModelMapper.DeserializeList<StoredShortVideo, ShortVideo>(json, x =>
                    x.ToApi()
                )
        );
        _buckets[ViewLaterType.Post] = new ViewLaterBucket<Post>(
            p => p.Id,
            "post.json",
            items => StorageModelMapper.SerializeList(items, x => x.ToStored()),
            json => StorageModelMapper.DeserializeList<StoredPost, Post>(json, x => x.ToApi())
        );
        _buckets[ViewLaterType.Book] = new ViewLaterBucket<BookHistoryItem>(
            b =>
                b.Value switch
                {
                    Novel n => n.Id,
                    Comic c => c.Id,
                    _ => string.Empty,
                },
            "book.json",
            items => StorageModelMapper.SerializeList(items, x => x.ToStored()),
            json =>
                StorageModelMapper.DeserializeList<StoredBook, BookHistoryItem>(json, x =>
                    x.ToBookHistoryItem()
                )
        );
        _buckets[ViewLaterType.Audiobook] = new ViewLaterBucket<Audiobook>(
            a => a.Id,
            "audiobook.json",
            items => StorageModelMapper.SerializeList(items, x => x.ToStored()),
            json =>
                StorageModelMapper.DeserializeList<StoredAudiobook, Audiobook>(json, x => x.ToApi())
        );

        _authService.StateChanged += OnAuthStateChanged;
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

        ViewLaterChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ResetCachesLocked()
    {
        foreach (object bucketObj in _buckets.Values)
        {
            switch (bucketObj)
            {
                case ViewLaterBucket<Drama> b:
                    b.Items = null;
                    b.Ids.Clear();
                    break;
                case ViewLaterBucket<VideoAlbum> b:
                    b.Items = null;
                    b.Ids.Clear();
                    break;
                case ViewLaterBucket<ShortVideo> b:
                    b.Items = null;
                    b.Ids.Clear();
                    break;
                case ViewLaterBucket<Post> b:
                    b.Items = null;
                    b.Ids.Clear();
                    break;
                case ViewLaterBucket<BookHistoryItem> b:
                    b.Items = null;
                    b.Ids.Clear();
                    break;
                case ViewLaterBucket<Audiobook> b:
                    b.Items = null;
                    b.Ids.Clear();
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
        string targetDir = _pathService.GetUserFolderPath(GetCurrentUserKey(), "ViewLater");
        return Path.Combine(targetDir, fileName);
    }

    private ViewLaterBucket<T> GetBucket<T>(ViewLaterType type)
        where T : notnull => (ViewLaterBucket<T>)_buckets[type];

    private async Task<ViewLaterBucket<T>> EnsureLoadedLockedAsync<T>(
        ViewLaterType type,
        CancellationToken cancellationToken
    )
        where T : notnull
    {
        string userKey = GetCurrentUserKey();
        if (_cachedUserKey != userKey)
        {
            ResetCachesLocked();
            _cachedUserKey = userKey;
        }

        ViewLaterBucket<T> bucket = GetBucket<T>(type);
        if (bucket.Items is not null)
        {
            return bucket;
        }

        bucket.Ids.Clear();
        string filePath = GetStorageFilePath(bucket.FileName);
        if (File.Exists(filePath))
        {
            try
            {
                string json = await File.ReadAllTextAsync(filePath, cancellationToken);
                bucket.Items = bucket.Deserializer(json);
                foreach (T item in bucket.Items)
                {
                    string id = bucket.IdSelector(item);
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        bucket.Ids.Add(id);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"加载本地稍后再看文件失败: {filePath}");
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
        ViewLaterBucket<T> bucket,
        CancellationToken cancellationToken
    )
        where T : notnull
    {
        try
        {
            string filePath = GetStorageFilePath(bucket.FileName);
            string json = bucket.Serializer(bucket.Items ?? []);
            await File.WriteAllTextAsync(filePath, json, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"保存本地稍后再看失败: {bucket.FileName}");
        }
    }

    /// <inheritdoc/>
    public bool IsInViewLater(string id, ViewLaterType type = ViewLaterType.Drama)
    {
        if (string.IsNullOrEmpty(id))
        {
            return false;
        }

        HashSet<string>? ids = TryGetLoadedIdsByType(type);
        if (ids is null)
        {
            _ = IsInViewLaterAsync(id, type);
            return false;
        }

        return ids.Contains(id);
    }

    private HashSet<string>? TryGetLoadedIdsByType(ViewLaterType type) =>
        type switch
        {
            ViewLaterType.Drama
                when _buckets.TryGetValue(type, out object? obj)
                    && obj is ViewLaterBucket<Drama> { Items: not null } b => b.Ids,
            ViewLaterType.VideoAlbum
                when _buckets.TryGetValue(type, out object? obj)
                    && obj is ViewLaterBucket<VideoAlbum> { Items: not null } b => b.Ids,
            ViewLaterType.ShortVideo
                when _buckets.TryGetValue(type, out object? obj)
                    && obj is ViewLaterBucket<ShortVideo> { Items: not null } b => b.Ids,
            ViewLaterType.Post
                when _buckets.TryGetValue(type, out object? obj)
                    && obj is ViewLaterBucket<Post> { Items: not null } b => b.Ids,
            ViewLaterType.Book
                when _buckets.TryGetValue(type, out object? obj)
                    && obj is ViewLaterBucket<Novel> { Items: not null } b => b.Ids,
            ViewLaterType.Audiobook
                when _buckets.TryGetValue(type, out object? obj)
                    && obj is ViewLaterBucket<Audiobook> { Items: not null } b => b.Ids,
            _ => null,
        };

    /// <inheritdoc/>
    public async Task<bool> IsInViewLaterAsync(
        string id,
        ViewLaterType type = ViewLaterType.Drama,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrEmpty(id))
        {
            return false;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            return (await EnsureLoadedByTypeLockedAsync(type, cancellationToken)).Contains(id);
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<HashSet<string>> EnsureLoadedByTypeLockedAsync(
        ViewLaterType type,
        CancellationToken cancellationToken
    ) =>
        type switch
        {
            ViewLaterType.Drama => (
                await EnsureLoadedLockedAsync<Drama>(type, cancellationToken)
            ).Ids,
            ViewLaterType.VideoAlbum => (
                await EnsureLoadedLockedAsync<VideoAlbum>(type, cancellationToken)
            ).Ids,
            ViewLaterType.ShortVideo => (
                await EnsureLoadedLockedAsync<ShortVideo>(type, cancellationToken)
            ).Ids,
            ViewLaterType.Post => (
                await EnsureLoadedLockedAsync<Post>(type, cancellationToken)
            ).Ids,
            ViewLaterType.Book => (
                await EnsureLoadedLockedAsync<BookHistoryItem>(type, cancellationToken)
            ).Ids,
            ViewLaterType.Audiobook => (
                await EnsureLoadedLockedAsync<Audiobook>(type, cancellationToken)
            ).Ids,
            _ => [],
        };

    /// <inheritdoc/>
    public Task AddAsync(
        Drama drama,
        ViewLaterType type = ViewLaterType.Drama,
        CancellationToken cancellationToken = default
    ) => AddItemAsync(drama, type, cancellationToken);

    /// <inheritdoc/>
    public async Task AddItemAsync<T>(
        T item,
        ViewLaterType type,
        CancellationToken cancellationToken = default
    )
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(item);

        await _lock.WaitAsync(cancellationToken);
        try
        {
            ViewLaterBucket<T> bucket = await EnsureLoadedLockedAsync<T>(type, cancellationToken);
            string id = bucket.IdSelector(item);
            if (string.IsNullOrWhiteSpace(id))
            {
                return;
            }

            bucket.Items!.RemoveAll(x =>
                string.Equals(bucket.IdSelector(x), id, StringComparison.OrdinalIgnoreCase)
            );
            bucket.Items.Insert(0, item);
            bucket.Ids.Add(id);
            await SaveBucketLockedAsync(bucket, cancellationToken);
        }
        finally
        {
            _lock.Release();
        }

        ViewLaterChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc/>
    public async Task RemoveAsync(
        string id,
        ViewLaterType type = ViewLaterType.Drama,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrEmpty(id))
        {
            return;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            switch (type)
            {
                case ViewLaterType.Drama:
                    await RemoveCoreLockedAsync<Drama>(type, id, cancellationToken);
                    break;
                case ViewLaterType.VideoAlbum:
                    await RemoveCoreLockedAsync<VideoAlbum>(type, id, cancellationToken);
                    break;
                case ViewLaterType.ShortVideo:
                    await RemoveCoreLockedAsync<ShortVideo>(type, id, cancellationToken);
                    break;
                case ViewLaterType.Post:
                    await RemoveCoreLockedAsync<Post>(type, id, cancellationToken);
                    break;
                case ViewLaterType.Book:
                    await RemoveCoreLockedAsync<BookHistoryItem>(type, id, cancellationToken);
                    break;
                case ViewLaterType.Audiobook:
                    await RemoveCoreLockedAsync<Audiobook>(type, id, cancellationToken);
                    break;
            }
        }
        finally
        {
            _lock.Release();
        }

        ViewLaterChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task RemoveCoreLockedAsync<T>(
        ViewLaterType type,
        string id,
        CancellationToken cancellationToken
    )
        where T : notnull
    {
        ViewLaterBucket<T> bucket = await EnsureLoadedLockedAsync<T>(type, cancellationToken);
        bucket.Ids.Remove(id);
        int removed = bucket.Items!.RemoveAll(x =>
            string.Equals(bucket.IdSelector(x), id, StringComparison.OrdinalIgnoreCase)
        );
        if (removed > 0)
        {
            await SaveBucketLockedAsync(bucket, cancellationToken);
        }
    }

    /// <inheritdoc/>
    public async Task ClearAsync(
        ViewLaterType type = ViewLaterType.Drama,
        CancellationToken cancellationToken = default
    )
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            switch (type)
            {
                case ViewLaterType.Drama:
                    await ClearCoreLockedAsync<Drama>(type, cancellationToken);
                    break;
                case ViewLaterType.VideoAlbum:
                    await ClearCoreLockedAsync<VideoAlbum>(type, cancellationToken);
                    break;
                case ViewLaterType.ShortVideo:
                    await ClearCoreLockedAsync<ShortVideo>(type, cancellationToken);
                    break;
                case ViewLaterType.Post:
                    await ClearCoreLockedAsync<Post>(type, cancellationToken);
                    break;
                case ViewLaterType.Book:
                    await ClearCoreLockedAsync<BookHistoryItem>(type, cancellationToken);
                    break;
                case ViewLaterType.Audiobook:
                    await ClearCoreLockedAsync<Audiobook>(type, cancellationToken);
                    break;
            }
        }
        finally
        {
            _lock.Release();
        }

        ViewLaterChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task ClearCoreLockedAsync<T>(
        ViewLaterType type,
        CancellationToken cancellationToken
    )
        where T : notnull
    {
        ViewLaterBucket<T> bucket = await EnsureLoadedLockedAsync<T>(type, cancellationToken);
        bucket.Items = [];
        bucket.Ids.Clear();
        string filePath = GetStorageFilePath(bucket.FileName);
        if (File.Exists(filePath))
        {
            File.Delete(filePath);
        }
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<Drama>> GetAllAsync(
        ViewLaterType type = ViewLaterType.Drama,
        CancellationToken cancellationToken = default
    ) => GetItemsAsync<Drama>(ViewLaterType.Drama, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<T>> GetItemsAsync<T>(
        ViewLaterType type,
        CancellationToken cancellationToken = default
    )
        where T : notnull
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            ViewLaterBucket<T> bucket = await EnsureLoadedLockedAsync<T>(type, cancellationToken);
            return [.. (bucket.Items ?? [])];
        }
        finally
        {
            _lock.Release();
        }
    }
}
