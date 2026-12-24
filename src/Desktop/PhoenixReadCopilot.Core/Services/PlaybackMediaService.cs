using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Playback;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 播放媒体源服务实现（提供 Drama / ShortVideo 子目录隔离缓存、画质过滤与 3 天过期文件自动清理）.
/// </summary>
public sealed class PlaybackMediaService : IPlaybackMediaService
{
    private static readonly TimeSpan FileRetentionPeriod = TimeSpan.FromDays(3);

    private readonly PhoenixReadApiClient _apiClient;
    private readonly ILogger<PlaybackMediaService> _logger;
    private readonly string _dramaFolderPath;
    private readonly string _shortVideoFolderPath;

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();
    private readonly ConcurrentDictionary<string, DramaPlaybackMediaCache> _dramaMemoryCache =
        new();
    private readonly ConcurrentDictionary<string, List<PlaybackMedia>> _shortVideoMemoryCache =
        new();

    public PlaybackMediaService(
        PhoenixReadApiClient apiClient,
        IPathService pathService,
        ILogger<PlaybackMediaService> logger
    )
    {
        _apiClient = apiClient;
        _logger = logger;
        _dramaFolderPath = Path.Combine(pathService.MediaFolderPath, "Drama");
        _shortVideoFolderPath = Path.Combine(pathService.MediaFolderPath, "ShortVideo");

        EnsureDirectories();
        _ = Task.Run(CleanupExpiredCacheFiles);
    }

    private void EnsureDirectories()
    {
        EnsureDirectory(_dramaFolderPath);
        EnsureDirectory(_shortVideoFolderPath);
    }

    private void EnsureDirectory(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"创建播放媒体缓存目录失败: {path}");
        }
    }

    private void CleanupExpiredCacheFiles()
    {
        DateTime thresholdUtc = DateTime.UtcNow - FileRetentionPeriod;
        CleanupDirectory(_dramaFolderPath, thresholdUtc);
        CleanupDirectory(_shortVideoFolderPath, thresholdUtc);
    }

    private void CleanupDirectory(string folderPath, DateTime thresholdUtc)
    {
        try
        {
            if (!Directory.Exists(folderPath))
            {
                return;
            }

            foreach (string file in Directory.EnumerateFiles(folderPath, "*.json"))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(file) < thresholdUtc)
                    {
                        File.Delete(file);
                    }
                }
                catch (Exception ex)
                {
                    _logger.ZLogWarning(ex, $"删除过期媒体缓存文件失败: {file}");
                }
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"清理过期媒体缓存目录失败: {folderPath}");
        }
    }

    private SemaphoreSlim GetLock(string key) => _locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));

    private string GetDramaFilePath(string dramaId) =>
        Path.Combine(_dramaFolderPath, $"{dramaId}.json");

    private string GetShortVideoFilePath(string videoId) =>
        Path.Combine(_shortVideoFolderPath, $"{videoId}.json");

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PlaybackMedia>> ResolveDramaMediaAsync(
        string dramaId,
        string videoId,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(dramaId) || string.IsNullOrWhiteSpace(videoId))
        {
            return [];
        }

        SemaphoreSlim gate = GetLock($"drama:{dramaId}");
        await gate.WaitAsync(cancellationToken);
        try
        {
            DramaPlaybackMediaCache dramaCache = await LoadDramaCacheAsync(dramaId);

            if (
                !forceRefresh
                && dramaCache.Episodes.TryGetValue(videoId, out List<PlaybackMedia>? cachedList)
                && IsMediaListValidAndNotExpired(cachedList)
            )
            {
                return cachedList;
            }

            IReadOnlyList<PlaybackMedia> freshMedias = await _apiClient.ResolveDramaMediaAsync(
                dramaId,
                videoId,
                cancellationToken
            );

            if (freshMedias is null || freshMedias.Count == 0)
            {
                _logger.ZLogWarning(
                    $"短剧媒体源 API 返回空列表 (dramaId={dramaId}, videoId={videoId}, forceRefresh={forceRefresh})."
                );
                return [];
            }

            dramaCache.Episodes[videoId] = [.. freshMedias];
            dramaCache.LastUpdatedAtUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            if (ShouldCacheDramaMedias(freshMedias))
            {
                await SaveJsonToFileAsync(GetDramaFilePath(dramaId), dramaCache);
            }

            return freshMedias;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PlaybackMedia>> ResolveShortVideoMediaAsync(
        string videoId,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(videoId))
        {
            return [];
        }

        SemaphoreSlim gate = GetLock($"sv:{videoId}");
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (!forceRefresh)
            {
                List<PlaybackMedia>? cached = await LoadShortVideoCacheAsync(videoId);
                if (IsMediaListValidAndNotExpired(cached))
                {
                    return cached!;
                }
            }

            IReadOnlyList<PlaybackMedia> freshMedias = await _apiClient.ResolveShortVideoMediaAsync(
                videoId,
                cancellationToken
            );

            if (freshMedias is null || freshMedias.Count == 0)
            {
                _logger.ZLogWarning(
                    $"短视频媒体源 API 返回空列表 (videoId={videoId}, forceRefresh={forceRefresh})."
                );
                return [];
            }

            List<PlaybackMedia> list = [.. freshMedias];
            _shortVideoMemoryCache[videoId] = list;
            if (IsMediaListValidAndNotExpired(list))
            {
                await SaveJsonToFileAsync(GetShortVideoFilePath(videoId), list);
            }

            return freshMedias;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc/>
    public async Task InvalidateDramaCacheAsync(string dramaId, string? videoId = null)
    {
        if (string.IsNullOrWhiteSpace(dramaId))
        {
            return;
        }

        SemaphoreSlim gate = GetLock($"drama:{dramaId}");
        await gate.WaitAsync();
        try
        {
            if (string.IsNullOrWhiteSpace(videoId))
            {
                _dramaMemoryCache.TryRemove(dramaId, out _);
                DeleteFileSafe(GetDramaFilePath(dramaId));
            }
            else
            {
                DramaPlaybackMediaCache dramaCache = await LoadDramaCacheAsync(dramaId);
                if (dramaCache.Episodes.Remove(videoId))
                {
                    await SaveJsonToFileAsync(GetDramaFilePath(dramaId), dramaCache);
                }
            }
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc/>
    public async Task InvalidateShortVideoCacheAsync(string videoId)
    {
        if (string.IsNullOrWhiteSpace(videoId))
        {
            return;
        }

        SemaphoreSlim gate = GetLock($"sv:{videoId}");
        await gate.WaitAsync();
        try
        {
            _shortVideoMemoryCache.TryRemove(videoId, out _);
            DeleteFileSafe(GetShortVideoFilePath(videoId));
        }
        finally
        {
            gate.Release();
        }
    }

    private void DeleteFileSafe(string filePath)
    {
        if (!File.Exists(filePath))
        {
            return;
        }

        try
        {
            File.Delete(filePath);
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"删除媒体缓存文件失败: {filePath}");
        }
    }

    private static bool ShouldCacheDramaMedias(IReadOnlyList<PlaybackMedia>? list)
    {
        if (list is null || list.Count <= 1)
        {
            return false;
        }

        HashSet<MediaDefinition> definitions = [.. list.Select(m => m.Definition)];
        bool hasBaseline4 =
            definitions.Contains(MediaDefinition.P360)
            && definitions.Contains(MediaDefinition.P480)
            && definitions.Contains(MediaDefinition.P540)
            && definitions.Contains(MediaDefinition.P720);

        return hasBaseline4 || definitions.Count >= 4;
    }

    private static bool IsMediaListValidAndNotExpired(IReadOnlyList<PlaybackMedia>? list)
    {
        if (list is null || list.Count == 0)
        {
            return false;
        }

        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        foreach (PlaybackMedia m in list)
        {
            if (string.IsNullOrWhiteSpace(m.Url))
            {
                return false;
            }

            // 具有过期时间戳（Unix 秒）时，留 60 秒安全裕量提前刷新
            if (m.ExpiresAtUnixSeconds > 0 && now >= (m.ExpiresAtUnixSeconds - 60))
            {
                return false;
            }
        }

        return true;
    }

    private async Task<DramaPlaybackMediaCache> LoadDramaCacheAsync(string dramaId)
    {
        if (_dramaMemoryCache.TryGetValue(dramaId, out DramaPlaybackMediaCache? cached))
        {
            return cached;
        }

        string filePath = GetDramaFilePath(dramaId);
        if (File.Exists(filePath))
        {
            try
            {
                string json = await File.ReadAllTextAsync(filePath);
                DramaPlaybackMediaCache? deserialized =
                    JsonAotSerializer.Deserialize<DramaPlaybackMediaCache>(json);
                if (deserialized is not null)
                {
                    _dramaMemoryCache[dramaId] = deserialized;
                    return deserialized;
                }
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"读取短剧媒体缓存文件失败，将重新建立: {filePath}");
            }
        }

        DramaPlaybackMediaCache newCache = new()
        {
            DramaId = dramaId,
            LastUpdatedAtUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        };
        _dramaMemoryCache[dramaId] = newCache;
        return newCache;
    }

    private async Task<List<PlaybackMedia>?> LoadShortVideoCacheAsync(string videoId)
    {
        if (_shortVideoMemoryCache.TryGetValue(videoId, out List<PlaybackMedia>? cached))
        {
            return cached;
        }

        string filePath = GetShortVideoFilePath(videoId);
        if (File.Exists(filePath))
        {
            try
            {
                string json = await File.ReadAllTextAsync(filePath);
                List<PlaybackMedia>? deserialized = JsonAotSerializer.Deserialize<
                    List<PlaybackMedia>
                >(json);
                if (deserialized is not null)
                {
                    _shortVideoMemoryCache[videoId] = deserialized;
                    return deserialized;
                }
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"读取短视频媒体缓存文件失败: {filePath}");
            }
        }

        return null;
    }

    private async Task SaveJsonToFileAsync<T>(string filePath, T payload)
    {
        try
        {
            string? dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonAotSerializer.Serialize(payload);
            await File.WriteAllTextAsync(filePath, json);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"保存媒体缓存文件失败: {filePath}");
        }
    }
}
