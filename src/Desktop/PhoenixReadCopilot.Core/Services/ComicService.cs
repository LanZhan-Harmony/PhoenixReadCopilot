using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 漫画服务实现（详情/缩略图/话次元数据内存缓存 + 解密图片字节 LRU/磁盘缓存 + 并发去重与批量节流）.
/// </summary>
public sealed class ComicService : IComicService
{
    private const int MaxMemoryChapters = 64;
    private const long MaxMemoryImageBytes = 96L * 1024L * 1024L;
    private const int MaxPrefetchBatchSize = 10;
    private const int MaxConcurrentImageDownloads = 4;
    private static readonly TimeSpan MinBatchInterval = TimeSpan.FromMilliseconds(1200);
    private static readonly TimeSpan DiskCacheTtl = TimeSpan.FromDays(14);

    private readonly PhoenixReadApiClient _apiClient;
    private readonly IMediaMetadataCacheService _metadataCache;
    private readonly string _cacheRootPath;
    private readonly ILogger<ComicService> _logger;

    private readonly ConcurrentDictionary<string, ComicDetails> _detailsCache = new(
        StringComparer.Ordinal
    );
    private readonly ConcurrentDictionary<string, string> _thumbnailCache = new(
        StringComparer.Ordinal
    );
    private readonly ConcurrentDictionary<string, Task<byte[]>> _inFlightImages = new(
        StringComparer.Ordinal
    );

    private readonly object _chapterLruLock = new();
    private readonly Dictionary<
        string,
        LinkedListNode<(string Key, ComicChapterContent Value)>
    > _chapterLruMap = [with(StringComparer.Ordinal)];
    private readonly LinkedList<(string Key, ComicChapterContent Value)> _chapterLruList = [];

    private readonly object _imageLruLock = new();
    private readonly Dictionary<string, LinkedListNode<(string Key, byte[] Bytes)>> _imageLruMap =
    [
        with(StringComparer.Ordinal),
    ];
    private readonly LinkedList<(string Key, byte[] Bytes)> _imageLruList = [];
    private long _currentImageMemoryBytes;

    private readonly SemaphoreSlim _batchGate = new(1, 1);
    private readonly SemaphoreSlim _imageDownloadGate = new(
        MaxConcurrentImageDownloads,
        MaxConcurrentImageDownloads
    );
    private long _lastBatchTicks;

    public ComicService(
        PhoenixReadApiClient apiClient,
        IPathService pathService,
        IMediaMetadataCacheService metadataCache,
        ILogger<ComicService> logger
    )
    {
        _apiClient = apiClient;
        _metadataCache = metadataCache;
        _cacheRootPath = Path.Combine(pathService.CacheFolderPath, "Comic");
        _logger = logger;
        Directory.CreateDirectory(_cacheRootPath);
    }

    /// <inheritdoc/>
    public async Task<ComicDetails> GetComicDetailsAsync(
        string comicId,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(comicId);
        string key = comicId.Trim();

        if (!forceRefresh && _detailsCache.TryGetValue(key, out ComicDetails? cached))
        {
            return cached;
        }

        ComicDetails details = await _apiClient.GetComicDetailsAsync(key, cancellationToken);
        _detailsCache[key] = details;
        if (!string.IsNullOrWhiteSpace(details.Comic.Id))
        {
            _ = _metadataCache.UpsertComicsAsync([details.Comic], CancellationToken.None);
        }

        return details;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, string>> GetChapterThumbnailsAsync(
        IReadOnlyList<ComicChapter> chapters,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(chapters);
        if (chapters.Count == 0)
        {
            return new Dictionary<string, string>();
        }

        Dictionary<string, string> result = [with(StringComparer.Ordinal)];
        List<ComicChapter> missing = [];
        foreach (ComicChapter chapter in chapters)
        {
            if (string.IsNullOrWhiteSpace(chapter.Id))
            {
                continue;
            }

            if (_thumbnailCache.TryGetValue(chapter.Id, out string? url))
            {
                result[chapter.Id] = url;
            }
            else
            {
                missing.Add(chapter);
            }
        }

        if (missing.Count > 0)
        {
            try
            {
                IReadOnlyDictionary<string, string> fetched =
                    await _apiClient.GetComicChapterThumbnailsAsync(missing, cancellationToken);
                foreach (KeyValuePair<string, string> pair in fetched)
                {
                    if (
                        !string.IsNullOrWhiteSpace(pair.Key)
                        && !string.IsNullOrWhiteSpace(pair.Value)
                    )
                    {
                        _thumbnailCache[pair.Key] = pair.Value;
                        result[pair.Key] = pair.Value;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"获取漫画话次缩略图失败: count={missing.Count}");
            }
        }

        return result;
    }

    /// <inheritdoc/>
    public ComicChapterContent? TryGetCachedChapterContent(string comicId, string chapterId)
    {
        if (string.IsNullOrWhiteSpace(comicId) || string.IsNullOrWhiteSpace(chapterId))
        {
            return null;
        }

        string cacheKey = BuildChapterCacheKey(comicId.Trim(), chapterId.Trim());
        lock (_chapterLruLock)
        {
            if (
                _chapterLruMap.TryGetValue(
                    cacheKey,
                    out LinkedListNode<(string, ComicChapterContent)>? node
                )
            )
            {
                _chapterLruList.Remove(node);
                _chapterLruList.AddFirst(node);
                return node.Value.Item2;
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public async Task<ComicChapterContent> GetChapterContentAsync(
        string comicId,
        string chapterId,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(comicId);
        ArgumentException.ThrowIfNullOrWhiteSpace(chapterId);

        string cid = comicId.Trim();
        string chId = chapterId.Trim();

        ComicChapterContent? mem = TryGetCachedChapterContent(cid, chId);
        if (mem is not null)
        {
            return mem;
        }

        ComicChapterContent fetched = await _apiClient.GetComicChapterContentAsync(
            cid,
            chId,
            cancellationToken
        );
        PutChapterCache(cid, chId, fetched);
        return fetched;
    }

    /// <inheritdoc/>
    public async Task PrefetchChaptersAsync(
        string comicId,
        IEnumerable<string> chapterIds,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(comicId);
        ArgumentNullException.ThrowIfNull(chapterIds);

        string cid = comicId.Trim();
        List<string> missing = [];
        HashSet<string> seen = [with(StringComparer.Ordinal)];
        foreach (string rawId in chapterIds)
        {
            if (string.IsNullOrWhiteSpace(rawId))
            {
                continue;
            }

            string chId = rawId.Trim();
            if (!seen.Add(chId) || TryGetCachedChapterContent(cid, chId) is not null)
            {
                continue;
            }

            missing.Add(chId);
            if (missing.Count >= MaxPrefetchBatchSize)
            {
                break;
            }
        }

        if (missing.Count == 0)
        {
            return;
        }

        await _batchGate.WaitAsync(cancellationToken);
        try
        {
            long elapsedTicks = Environment.TickCount64 - Interlocked.Read(ref _lastBatchTicks);
            if (elapsedTicks >= 0 && elapsedTicks < (long)MinBatchInterval.TotalMilliseconds)
            {
                int waitMs = (int)MinBatchInterval.TotalMilliseconds - (int)elapsedTicks;
                await Task.Delay(waitMs, cancellationToken);
            }

            IReadOnlyList<ComicChapterContent> contents =
                await _apiClient.GetBatchComicChapterContentsAsync(cid, missing, cancellationToken);
            Interlocked.Exchange(ref _lastBatchTicks, Environment.TickCount64);

            foreach (ComicChapterContent content in contents)
            {
                if (!string.IsNullOrWhiteSpace(content.Id))
                {
                    PutChapterCache(cid, content.Id, content);
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"预加载漫画话次失败: comicId={cid}, count={missing.Count}");
        }
        finally
        {
            _batchGate.Release();
        }
    }

    /// <inheritdoc/>
    public async Task<byte[]> GetImageBytesAsync(
        ComicChapterContent chapter,
        ComicImage image,
        bool isThumbnail = false,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(chapter);
        ArgumentNullException.ThrowIfNull(image);

        string key = BuildImageKey(chapter.ComicId, chapter.Id, image, isThumbnail);

        byte[]? mem = TryGetMemoryImage(key);
        if (mem is not null)
        {
            return mem;
        }

        string diskPath = GetImageDiskCachePath(chapter.ComicId, key);
        byte[]? disk = await TryReadDiskImageAsync(diskPath, cancellationToken);
        if (disk is not null)
        {
            PutMemoryImage(key, disk);
            return disk;
        }

        Task<byte[]> downloadTask = _inFlightImages.GetOrAdd(key, _ =>
            FetchAndCacheImageAsync(key, diskPath, chapter, image)
        );
        try
        {
            return await downloadTask.WaitAsync(cancellationToken);
        }
        finally
        {
            if (downloadTask.IsCompleted)
            {
                _inFlightImages.TryRemove(key, out _);
            }
        }
    }

    private async Task<byte[]> FetchAndCacheImageAsync(
        string key,
        string diskPath,
        ComicChapterContent chapter,
        ComicImage image
    )
    {
        await _imageDownloadGate.WaitAsync().ConfigureAwait(false);
        try
        {
            byte[] bytes = await _apiClient
                .DownloadComicImageAsync(chapter, image, CancellationToken.None)
                .ConfigureAwait(false);
            PutMemoryImage(key, bytes);
            _ = WriteDiskImageAsync(diskPath, bytes);
            return bytes;
        }
        finally
        {
            _imageDownloadGate.Release();
            _inFlightImages.TryRemove(key, out _);
        }
    }

    private void PutChapterCache(string comicId, string chapterId, ComicChapterContent content)
    {
        string cacheKey = BuildChapterCacheKey(comicId, chapterId);
        lock (_chapterLruLock)
        {
            if (
                _chapterLruMap.TryGetValue(
                    cacheKey,
                    out LinkedListNode<(string, ComicChapterContent)>? existing
                )
            )
            {
                existing.Value = (cacheKey, content);
                _chapterLruList.Remove(existing);
                _chapterLruList.AddFirst(existing);
                return;
            }

            LinkedListNode<(string, ComicChapterContent)> node = _chapterLruList.AddFirst(
                (cacheKey, content)
            );
            _chapterLruMap[cacheKey] = node;

            while (_chapterLruList.Count > MaxMemoryChapters && _chapterLruList.Last is { } oldest)
            {
                _chapterLruList.RemoveLast();
                _chapterLruMap.Remove(oldest.Value.Key);
            }
        }
    }

    private byte[]? TryGetMemoryImage(string key)
    {
        lock (_imageLruLock)
        {
            if (_imageLruMap.TryGetValue(key, out LinkedListNode<(string, byte[])>? node))
            {
                _imageLruList.Remove(node);
                _imageLruList.AddFirst(node);
                return node.Value.Item2;
            }
        }

        return null;
    }

    private void PutMemoryImage(string key, byte[] bytes)
    {
        if (bytes.Length == 0 || bytes.LongLength > MaxMemoryImageBytes / 2)
        {
            return;
        }

        lock (_imageLruLock)
        {
            if (
                _imageLruMap.TryGetValue(
                    key,
                    out LinkedListNode<(string Key, byte[] Bytes)>? existing
                )
            )
            {
                _currentImageMemoryBytes -= existing.Value.Bytes.LongLength;
                existing.Value = (key, bytes);
                _currentImageMemoryBytes += bytes.LongLength;
                _imageLruList.Remove(existing);
                _imageLruList.AddFirst(existing);
            }
            else
            {
                LinkedListNode<(string Key, byte[] Bytes)> node = _imageLruList.AddFirst(
                    (key, bytes)
                );
                _imageLruMap[key] = node;
                _currentImageMemoryBytes += bytes.LongLength;
            }

            while (
                _currentImageMemoryBytes > MaxMemoryImageBytes && _imageLruList.Last is { } oldest
            )
            {
                _currentImageMemoryBytes -= oldest.Value.Bytes.LongLength;
                _imageLruList.RemoveLast();
                _imageLruMap.Remove(oldest.Value.Key);
            }
        }
    }

    private async Task<byte[]?> TryReadDiskImageAsync(
        string diskPath,
        CancellationToken cancellationToken
    )
    {
        if (!File.Exists(diskPath))
        {
            return null;
        }

        try
        {
            FileInfo info = new(diskPath);
            if (info.Length == 0 || DateTime.UtcNow - info.LastWriteTimeUtc > DiskCacheTtl)
            {
                return null;
            }

            return await File.ReadAllBytesAsync(diskPath, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"读取漫画图片磁盘缓存失败: {diskPath}");
            return null;
        }
    }

    private async Task WriteDiskImageAsync(string diskPath, byte[] bytes)
    {
        try
        {
            string? dir = Path.GetDirectoryName(diskPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string tmpPath = $"{diskPath}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllBytesAsync(tmpPath, bytes).ConfigureAwait(false);
            File.Move(tmpPath, diskPath, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"写入漫画图片磁盘缓存失败: {diskPath}");
        }
    }

    private string GetImageDiskCachePath(string comicId, string key) =>
        Path.Combine(
            _cacheRootPath,
            SanitizeSegment(comicId),
            "img",
            $"{SanitizeSegment(key)}.img"
        );

    private static string BuildChapterCacheKey(string comicId, string chapterId) =>
        $"{comicId}:{chapterId}";

    private static string BuildImageKey(
        string comicId,
        string chapterId,
        ComicImage image,
        bool isThumbnail
    )
    {
        string tier = isThumbnail ? "t" : "f";
        string token = !string.IsNullOrWhiteSpace(image.Md5)
            ? image.Md5.Trim()
            : Convert.ToHexStringLower(
                SHA256.HashData(Encoding.UTF8.GetBytes($"{comicId}|{chapterId}|{image.Url}"))
            )[..24];
        return $"{SanitizeSegment(chapterId)}_{tier}_{SanitizeSegment(token)}";
    }

    private static string SanitizeSegment(string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        char[] chars = value.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (chars[i] is '/' or '\\' || Array.IndexOf(invalid, chars[i]) >= 0)
            {
                chars[i] = '_';
            }
        }

        return new string(chars);
    }
}
