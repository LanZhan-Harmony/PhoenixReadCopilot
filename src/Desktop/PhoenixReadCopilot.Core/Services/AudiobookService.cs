using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 有声听书服务实现（详情/推荐/音色/时间轴内存缓存；播放地址实时解析不落盘密钥）.
/// </summary>
public sealed class AudiobookService : IAudiobookService
{
    private const int MaxTimepointCacheEntries = 48;

    private readonly PhoenixReadApiClient _apiClient;
    private readonly IMediaMetadataCacheService _metadataCache;
    private readonly ILogger<AudiobookService> _logger;

    private readonly ConcurrentDictionary<string, AudiobookDetails> _detailsCache = new(
        StringComparer.Ordinal
    );
    private readonly ConcurrentDictionary<string, AudiobookRecommendations> _recCache = new(
        StringComparer.Ordinal
    );
    private readonly ConcurrentDictionary<string, AudiobookChapterTones> _toneCache = new(
        StringComparer.Ordinal
    );

    private readonly object _timepointLock = new();
    private readonly Dictionary<
        string,
        LinkedListNode<(string Key, IReadOnlyList<AudiobookTimepoint> Value)>
    > _timepointMap = [with(StringComparer.Ordinal)];
    private readonly LinkedList<(
        string Key,
        IReadOnlyList<AudiobookTimepoint> Value
    )> _timepointLru = [];

    public AudiobookService(
        PhoenixReadApiClient apiClient,
        IMediaMetadataCacheService metadataCache,
        ILogger<AudiobookService> logger
    )
    {
        _apiClient = apiClient;
        _metadataCache = metadataCache;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<AudiobookDetails> GetAudiobookDetailsAsync(
        string audiobookId,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(audiobookId);
        string key = audiobookId.Trim();

        if (!forceRefresh && _detailsCache.TryGetValue(key, out AudiobookDetails? cached))
        {
            return cached;
        }

        AudiobookDetails details = await _apiClient.GetAudiobookDetailsAsync(
            key,
            cancellationToken
        );
        _detailsCache[key] = details;
        if (!string.IsNullOrWhiteSpace(details.Audiobook.Id))
        {
            _ = _metadataCache.UpsertAudiobooksAsync([details.Audiobook], CancellationToken.None);
        }

        return details;
    }

    /// <inheritdoc/>
    public async Task<AudiobookRecommendations> GetRecommendationsAsync(
        string audiobookId,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(audiobookId);
        string key = audiobookId.Trim();

        if (_recCache.TryGetValue(key, out AudiobookRecommendations? cached))
        {
            return cached;
        }

        AudiobookRecommendations recs = await _apiClient.GetAudiobookRecommendationsAsync(
            key,
            cancellationToken
        );
        _recCache[key] = recs;
        return recs;
    }

    /// <inheritdoc/>
    public async Task<AudiobookChapterTones?> GetChapterTonesAsync(
        string chapterId,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(chapterId))
        {
            return null;
        }

        string cid = chapterId.Trim();
        if (_toneCache.TryGetValue(cid, out AudiobookChapterTones? cached))
        {
            return cached;
        }

        try
        {
            IReadOnlyList<AudiobookChapterTones> batch =
                await _apiClient.GetBatchAudiobookTonesAsync([cid], cancellationToken);
            AudiobookChapterTones? match = batch.FirstOrDefault(x =>
                string.Equals(x.ChapterId, cid, StringComparison.Ordinal)
            ) ?? batch.FirstOrDefault();
            if (match is not null)
            {
                _toneCache[cid] = match;
            }

            return match;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"获取有声章节音色列表失败: chapterId={cid}");
            return null;
        }
    }

    /// <inheritdoc/>
    public Task<AudiobookMedia> ResolveMediaAsync(
        string playbackBookId,
        string chapterId,
        int toneId,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playbackBookId);
        ArgumentException.ThrowIfNullOrWhiteSpace(chapterId);
        return _apiClient.ResolveAudiobookMediaAsync(
            playbackBookId.Trim(),
            chapterId.Trim(),
            toneId,
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AudiobookTimepoint>> GetTimepointsAsync(
        string playbackBookId,
        string chapterId,
        int toneId,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playbackBookId);
        ArgumentException.ThrowIfNullOrWhiteSpace(chapterId);

        string key = $"{playbackBookId.Trim()}:{chapterId.Trim()}:{toneId}";
        lock (_timepointLock)
        {
            if (
                _timepointMap.TryGetValue(
                    key,
                    out LinkedListNode<(string Key, IReadOnlyList<AudiobookTimepoint> Value)>? node
                )
            )
            {
                _timepointLru.Remove(node);
                _timepointLru.AddFirst(node);
                return node.Value.Value;
            }
        }

        try
        {
            IReadOnlyList<AudiobookTimepoint> points = await _apiClient.GetAudiobookTimepointsAsync(
                playbackBookId.Trim(),
                chapterId.Trim(),
                toneId,
                cancellationToken
            );

            lock (_timepointLock)
            {
                if (
                    _timepointMap.TryGetValue(
                        key,
                        out LinkedListNode<(
                            string Key,
                            IReadOnlyList<AudiobookTimepoint> Value
                        )>? existing
                    )
                )
                {
                    existing.Value = (key, points);
                    _timepointLru.Remove(existing);
                    _timepointLru.AddFirst(existing);
                }
                else
                {
                    LinkedListNode<(string Key, IReadOnlyList<AudiobookTimepoint> Value)> node =
                        _timepointLru.AddFirst((key, points));
                    _timepointMap[key] = node;
                    while (
                        _timepointLru.Count > MaxTimepointCacheEntries
                        && _timepointLru.Last is { } oldest
                    )
                    {
                        _timepointLru.RemoveLast();
                        _timepointMap.Remove(oldest.Value.Key);
                    }
                }
            }

            return points;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(
                ex,
                $"获取有声时间轴失败: bookId={playbackBookId}, chapterId={chapterId}, toneId={toneId}"
            );
            return [];
        }
    }
}
