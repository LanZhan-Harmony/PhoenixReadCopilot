using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 弹幕服务实现，负责短剧分集与短视频弹幕在线拉取、发送与互动操作.
/// </summary>
public sealed class DanmakuService(
    PhoenixReadApiClient apiClient,
    IStatisticsService statisticsService,
    ILogger<DanmakuService> logger
) : IDanmakuService
{
    private readonly PhoenixReadApiClient _apiClient = apiClient;
    private readonly IStatisticsService _statisticsService = statisticsService;
    private readonly ILogger<DanmakuService> _logger = logger;

    /// <inheritdoc/>
    public async Task<DanmakuPage> GetDramaEpisodeDanmakuAsync(
        string dramaId,
        string videoId,
        long startMs = 0,
        long durationMs = 3600000,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dramaId);
        ArgumentException.ThrowIfNullOrWhiteSpace(videoId);

        try
        {
            return await _apiClient.GetDramaEpisodeDanmakuAsync(
                dramaId,
                videoId,
                startMs,
                durationMs,
                cancellationToken
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"拉取短剧分集弹幕失败: dramaId={dramaId}, videoId={videoId}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<DanmakuPage> GetShortVideoDanmakuAsync(
        string videoId,
        long startMs = 0,
        long durationMs = 3600000,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(videoId);

        try
        {
            return await _apiClient.GetShortVideoDanmakuAsync(
                videoId,
                startMs,
                durationMs,
                cancellationToken
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"拉取短视频弹幕失败: videoId={videoId}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<DanmakuItem> SendDramaEpisodeDanmakuAsync(
        string dramaId,
        string videoId,
        string text,
        long offsetMs = 0,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dramaId);
        ArgumentException.ThrowIfNullOrWhiteSpace(videoId);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        DanmakuItem item = await _apiClient.SendDramaEpisodeDanmakuAsync(
            dramaId,
            videoId,
            text.Trim(),
            Math.Max(0, offsetMs),
            cancellationToken
        );
        await _statisticsService.RecordActionAsync(
            StatisticsActionType.DanmakuSent,
            1,
            cancellationToken
        );
        return item;
    }

    /// <inheritdoc/>
    public async Task<DanmakuItem> SendShortVideoDanmakuAsync(
        string videoId,
        string text,
        long offsetMs = 0,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(videoId);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        DanmakuItem item = await _apiClient.SendShortVideoDanmakuAsync(
            videoId,
            text.Trim(),
            Math.Max(0, offsetMs),
            cancellationToken
        );
        await _statisticsService.RecordActionAsync(
            StatisticsActionType.DanmakuSent,
            1,
            cancellationToken
        );
        return item;
    }

    /// <inheritdoc/>
    public Task<PhoenixOperationResult> SetDanmakuLikeAsync(
        string commentId,
        string videoId,
        bool active = true,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(commentId);
        ArgumentException.ThrowIfNullOrWhiteSpace(videoId);

        return _apiClient.SetDanmakuLikeAsync(commentId, videoId, active, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<PhoenixOperationResult> DeleteDanmakuAsync(
        string commentId,
        string videoId,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(commentId);
        ArgumentException.ThrowIfNullOrWhiteSpace(videoId);

        return _apiClient.DeleteDanmakuAsync(commentId, videoId, cancellationToken);
    }
}
