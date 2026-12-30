using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Reading;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 小说服务实现（内存 LRU + 磁盘缓存 + 批量预加载节流）.
/// </summary>
public sealed class NovelService : INovelService
{
    private const int MaxMemoryChapters = 64;
    private const int MaxPrefetchBatchSize = 10;
    private static readonly TimeSpan MinBatchInterval = TimeSpan.FromMilliseconds(1200);
    private static readonly TimeSpan DiskCacheTtl = TimeSpan.FromDays(14);

    private readonly PhoenixReadApiClient _apiClient;
    private readonly IMediaMetadataCacheService _metadataCache;
    private readonly string _cacheRootPath;
    private readonly ILogger<NovelService> _logger;

    private readonly ConcurrentDictionary<string, NovelDetails> _detailsCache = new(
        StringComparer.Ordinal
    );
    private readonly ConcurrentDictionary<string, NovelPage> _sameAuthorCache = new(
        StringComparer.Ordinal
    );
    private readonly ConcurrentDictionary<string, NovelPage> _sameCopyrightOwnerCache = new(
        StringComparer.Ordinal
    );
    private readonly ConcurrentDictionary<string, IReadOnlyList<Novel>> _relatedCache = new(
        StringComparer.Ordinal
    );
    private readonly ConcurrentDictionary<
        string,
        IReadOnlyList<NovelAdaptationItem>
    > _adaptationCache = new(StringComparer.Ordinal);

    private readonly object _lruLock = new();
    private readonly Dictionary<
        string,
        LinkedListNode<(string Key, NovelChapterContent Value)>
    > _lruMap = [with(StringComparer.Ordinal)];
    private readonly LinkedList<(string Key, NovelChapterContent Value)> _lruList = [];

    private readonly SemaphoreSlim _batchGate = new(1, 1);
    private long _lastBatchTicks;

    public NovelService(
        PhoenixReadApiClient apiClient,
        IPathService pathService,
        IMediaMetadataCacheService metadataCache,
        ILogger<NovelService> logger
    )
    {
        _apiClient = apiClient;
        _metadataCache = metadataCache;
        _cacheRootPath = Path.Combine(pathService.CacheFolderPath, "Novel");
        _logger = logger;
        Directory.CreateDirectory(_cacheRootPath);
    }

    /// <inheritdoc/>
    public async Task<NovelDetails> GetNovelDetailsAsync(
        string novelId,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(novelId);
        string key = novelId.Trim();

        if (!forceRefresh && _detailsCache.TryGetValue(key, out NovelDetails? cached))
        {
            return cached;
        }

        NovelDetails details = await _apiClient.GetNovelDetailsAsync(key, cancellationToken);
        _detailsCache[key] = details;
        if (!string.IsNullOrWhiteSpace(details.Novel.Id))
        {
            _ = _metadataCache.UpsertNovelsAsync([details.Novel], CancellationToken.None);
        }

        return details;
    }

    /// <inheritdoc/>
    public async Task<NovelPage> GetSameAuthorNovelsAsync(
        string novelId,
        int offset = 0,
        int count = 31,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(novelId);
        string id = novelId.Trim();
        int safeOffset = Math.Max(0, offset);
        int safeCount = Math.Clamp(count, 1, 50);
        string key = $"{id}:{safeOffset}:{safeCount}";

        if (_sameAuthorCache.TryGetValue(key, out NovelPage? cached))
        {
            return cached;
        }

        NovelPage page = await _apiClient.GetNovelSameAuthorNovelsAsync(
            id,
            safeOffset,
            safeCount,
            cancellationToken
        );
        _sameAuthorCache[key] = page;
        return page;
    }

    /// <inheritdoc/>
    public async Task<NovelPage> GetSameCopyrightOwnerNovelsAsync(
        string novelId,
        int offset = 0,
        int count = 31,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(novelId);
        string id = novelId.Trim();
        int safeOffset = Math.Max(0, offset);
        int safeCount = Math.Clamp(count, 1, 50);
        string key = $"{id}:{safeOffset}:{safeCount}";

        if (_sameCopyrightOwnerCache.TryGetValue(key, out NovelPage? cached))
        {
            return cached;
        }

        NovelPage page = await _apiClient.GetNovelSameCopyrightOwnerNovelsAsync(
            id,
            safeOffset,
            safeCount,
            cancellationToken
        );
        _sameCopyrightOwnerCache[key] = page;
        return page;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Novel>> GetRelatedNovelsAsync(
        string novelId,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(novelId);
        string key = novelId.Trim();

        if (_relatedCache.TryGetValue(key, out IReadOnlyList<Novel>? cached))
        {
            return cached;
        }

        IReadOnlyList<Novel> items = await _apiClient.GetNovelRelatedNovelsAsync(
            key,
            cancellationToken
        );
        _relatedCache[key] = items;
        return items;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<NovelAdaptationItem>> GetAdaptationsAsync(
        string novelId,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(novelId);
        string key = novelId.Trim();

        if (_adaptationCache.TryGetValue(key, out IReadOnlyList<NovelAdaptationItem>? cached))
        {
            return cached;
        }

        IReadOnlyList<NovelAdaptationItem> items = await _apiClient.GetNovelAdaptationsAsync(
            key,
            cancellationToken
        );
        _adaptationCache[key] = items;
        return items;
    }

    /// <inheritdoc/>
    public NovelChapterContent? TryGetCachedChapterContent(string novelId, string chapterId)
    {
        if (string.IsNullOrWhiteSpace(novelId) || string.IsNullOrWhiteSpace(chapterId))
        {
            return null;
        }

        string cacheKey = BuildChapterCacheKey(novelId.Trim(), chapterId.Trim());
        lock (_lruLock)
        {
            if (
                _lruMap.TryGetValue(
                    cacheKey,
                    out LinkedListNode<(string, NovelChapterContent)>? node
                )
            )
            {
                _lruList.Remove(node);
                _lruList.AddFirst(node);
                return node.Value.Item2;
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public async Task<NovelChapterContent> GetChapterContentAsync(
        string novelId,
        string chapterId,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(novelId);
        ArgumentException.ThrowIfNullOrWhiteSpace(chapterId);

        string nid = novelId.Trim();
        string cid = chapterId.Trim();

        NovelChapterContent? mem = TryGetCachedChapterContent(nid, cid);
        if (mem is not null)
        {
            return mem;
        }

        NovelChapterContent? disk = await TryReadDiskCacheAsync(nid, cid, cancellationToken);
        if (disk is not null)
        {
            PutMemoryCache(nid, cid, disk);
            return disk;
        }

        NovelChapterContent fetched = await _apiClient.GetNovelChapterContentAsync(
            nid,
            cid,
            cancellationToken
        );
        PutMemoryCache(nid, cid, fetched);
        _ = WriteDiskCacheAsync(nid, cid, fetched);
        return fetched;
    }

    /// <inheritdoc/>
    public async Task PrefetchChaptersAsync(
        string novelId,
        IEnumerable<string> chapterIds,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(novelId);
        ArgumentNullException.ThrowIfNull(chapterIds);

        string nid = novelId.Trim();
        List<string> missing = [];
        HashSet<string> seen = [with(StringComparer.Ordinal)];
        foreach (string rawId in chapterIds)
        {
            if (string.IsNullOrWhiteSpace(rawId))
            {
                continue;
            }

            string cid = rawId.Trim();
            if (!seen.Add(cid) || TryGetCachedChapterContent(nid, cid) is not null)
            {
                continue;
            }

            if (File.Exists(GetDiskCachePath(nid, cid)))
            {
                NovelChapterContent? disk = await TryReadDiskCacheAsync(
                    nid,
                    cid,
                    cancellationToken
                );
                if (disk is not null)
                {
                    PutMemoryCache(nid, cid, disk);
                    continue;
                }
            }

            missing.Add(cid);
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

            IReadOnlyList<NovelChapterContent> contents =
                await _apiClient.GetBatchNovelChapterContentsAsync(nid, missing, cancellationToken);
            Interlocked.Exchange(ref _lastBatchTicks, Environment.TickCount64);

            foreach (NovelChapterContent content in contents)
            {
                if (string.IsNullOrWhiteSpace(content.Id))
                {
                    continue;
                }

                PutMemoryCache(nid, content.Id, content);
                _ = WriteDiskCacheAsync(nid, content.Id, content);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"预加载小说章节失败: novelId={nid}, count={missing.Count}");
        }
        finally
        {
            _batchGate.Release();
        }
    }

    private void PutMemoryCache(string novelId, string chapterId, NovelChapterContent content)
    {
        string cacheKey = BuildChapterCacheKey(novelId, chapterId);
        lock (_lruLock)
        {
            if (
                _lruMap.TryGetValue(
                    cacheKey,
                    out LinkedListNode<(string, NovelChapterContent)>? existing
                )
            )
            {
                existing.Value = (cacheKey, content);
                _lruList.Remove(existing);
                _lruList.AddFirst(existing);
                return;
            }

            LinkedListNode<(string, NovelChapterContent)> node = _lruList.AddFirst(
                (cacheKey, content)
            );
            _lruMap[cacheKey] = node;

            while (_lruList.Count > MaxMemoryChapters && _lruList.Last is { } oldest)
            {
                _lruList.RemoveLast();
                _lruMap.Remove(oldest.Value.Key);
            }
        }
    }

    private async Task<NovelChapterContent?> TryReadDiskCacheAsync(
        string novelId,
        string chapterId,
        CancellationToken cancellationToken
    )
    {
        string path = GetDiskCachePath(novelId, chapterId);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            string json = await File.ReadAllTextAsync(path, cancellationToken);
            NovelCachedChapter? cached = JsonAotSerializer.Deserialize<NovelCachedChapter>(json);
            if (cached is null || string.IsNullOrWhiteSpace(cached.Content.Id))
            {
                return null;
            }

            long ageMs =
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - cached.CachedAtUnixMilliseconds;
            if (ageMs > DiskCacheTtl.TotalMilliseconds)
            {
                return null;
            }

            return cached.Content;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"读取小说章节磁盘缓存失败: {path}");
            return null;
        }
    }

    private async Task WriteDiskCacheAsync(
        string novelId,
        string chapterId,
        NovelChapterContent content
    )
    {
        string path = GetDiskCachePath(novelId, chapterId);
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            NovelCachedChapter payload = new()
            {
                Content = content,
                CachedAtUnixMilliseconds = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            };
            string json = JsonAotSerializer.Serialize(payload);
            string tmpPath = path + ".tmp";
            await File.WriteAllTextAsync(tmpPath, json).ConfigureAwait(false);
            File.Move(tmpPath, path, true);
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"写入小说章节磁盘缓存失败: {path}");
        }
    }

    private string GetDiskCachePath(string novelId, string chapterId) =>
        Path.Combine(
            _cacheRootPath,
            SanitizeSegment(novelId),
            $"{SanitizeSegment(chapterId)}.json"
        );

    private static string BuildChapterCacheKey(string novelId, string chapterId) =>
        $"{novelId}:{chapterId}";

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
