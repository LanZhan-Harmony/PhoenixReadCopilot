using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 稍后再看服务实现（统一支持 7 种内容类型，按登录账号与未登录状态隔离分桶存储）.
/// </summary>
public sealed class ViewLaterService : IViewLaterService
{
    private readonly ILogger<ViewLaterService> _logger;
    private readonly IAuthenticationService _authService;
    private readonly string _folderPath;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private readonly Dictionary<ViewLaterType, object> _buckets = [];
    private string? _cachedUserKey;

    private sealed class ViewLaterBucket<T>(Func<T, string> idSelector, string fileName)
        where T : class
    {
        public Func<T, string> IdSelector { get; } = idSelector;
        public string FileName { get; } = fileName;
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
        _folderPath = pathService.ViewLaterFolderPath;

        _buckets[ViewLaterType.Drama] = new ViewLaterBucket<Drama>(d => d.Id, "drama.json");
        _buckets[ViewLaterType.VideoAlbum] = new ViewLaterBucket<VideoAlbum>(
            a => a.Id,
            "video_album.json"
        );
        _buckets[ViewLaterType.ShortVideo] = new ViewLaterBucket<ShortVideo>(
            s => !string.IsNullOrWhiteSpace(s.VideoId) ? s.VideoId : s.Id,
            "short_video.json"
        );
        _buckets[ViewLaterType.Post] = new ViewLaterBucket<Post>(p => p.Id, "post.json");
        _buckets[ViewLaterType.Novel] = new ViewLaterBucket<Novel>(n => n.Id, "novel.json");
        _buckets[ViewLaterType.Comic] = new ViewLaterBucket<Comic>(c => c.Id, "comic.json");
        _buckets[ViewLaterType.Audiobook] = new ViewLaterBucket<Audiobook>(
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
            if (!Directory.Exists(_folderPath))
            {
                Directory.CreateDirectory(_folderPath);
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"创建稍后再看数据目录失败: {_folderPath}");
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
                case ViewLaterBucket<Novel> b:
                    b.Items = null;
                    b.Ids.Clear();
                    break;
                case ViewLaterBucket<Comic> b:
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
        string targetDir = Path.Combine(_folderPath, GetCurrentUserKey());
        if (!Directory.Exists(targetDir))
        {
            Directory.CreateDirectory(targetDir);
        }

        return Path.Combine(targetDir, fileName);
    }

    private ViewLaterBucket<T> GetBucket<T>(ViewLaterType type)
        where T : class => (ViewLaterBucket<T>)_buckets[type];

    private async Task<ViewLaterBucket<T>> EnsureLoadedLockedAsync<T>(
        ViewLaterType type,
        CancellationToken cancellationToken
    )
        where T : class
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
                List<T>? items = JsonAotSerializer.Deserialize<List<T>>(json);
                bucket.Items = items ?? [];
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
        where T : class
    {
        try
        {
            string filePath = GetStorageFilePath(bucket.FileName);
            string json = JsonAotSerializer.Serialize(bucket.Items ?? []);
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

        _lock.Wait();
        try
        {
            return EnsureLoadedByTypeLocked(type, CancellationToken.None).Contains(id);
        }
        finally
        {
            _lock.Release();
        }
    }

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

    private HashSet<string> EnsureLoadedByTypeLocked(
        ViewLaterType type,
        CancellationToken cancellationToken
    ) => EnsureLoadedByTypeLockedAsync(type, cancellationToken).GetAwaiter().GetResult();

    private async Task<HashSet<string>> EnsureLoadedByTypeLockedAsync(
        ViewLaterType type,
        CancellationToken cancellationToken
    ) =>
        type switch
        {
            ViewLaterType.Drama => (await EnsureLoadedLockedAsync<Drama>(type, cancellationToken)).Ids,
            ViewLaterType.VideoAlbum => (
                await EnsureLoadedLockedAsync<VideoAlbum>(type, cancellationToken)
            ).Ids,
            ViewLaterType.ShortVideo => (
                await EnsureLoadedLockedAsync<ShortVideo>(type, cancellationToken)
            ).Ids,
            ViewLaterType.Post => (await EnsureLoadedLockedAsync<Post>(type, cancellationToken)).Ids,
            ViewLaterType.Novel => (await EnsureLoadedLockedAsync<Novel>(type, cancellationToken)).Ids,
            ViewLaterType.Comic => (await EnsureLoadedLockedAsync<Comic>(type, cancellationToken)).Ids,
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
        where T : class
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
                case ViewLaterType.Novel:
                    await RemoveCoreLockedAsync<Novel>(type, id, cancellationToken);
                    break;
                case ViewLaterType.Comic:
                    await RemoveCoreLockedAsync<Comic>(type, id, cancellationToken);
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
        where T : class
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
                case ViewLaterType.Novel:
                    await ClearCoreLockedAsync<Novel>(type, cancellationToken);
                    break;
                case ViewLaterType.Comic:
                    await ClearCoreLockedAsync<Comic>(type, cancellationToken);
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
        where T : class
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
        where T : class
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
