using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.ViewModels.Items;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 播放历史与观看进度上报协调器.
/// </summary>
internal sealed class PlaybackProgressReporter(
    IHistoryService historyService,
    ISettingsService settingsService,
    ILogger<PlaybackProgressReporter> logger
)
{
    private readonly IHistoryService _historyService = historyService;
    private readonly ISettingsService _settingsService = settingsService;
    private readonly ILogger<PlaybackProgressReporter> _logger = logger;

    /// <summary>
    /// 上报当前播放进度快照.
    /// </summary>
    public async Task ReportSnapshotAsync(
        VideoPlayerMetadataViewModel metadata,
        PlayerPartItem? currentPart,
        int progress
    )
    {
        if (
            metadata.IsIncognito
            || !_settingsService.Settings.ShouldReportProgress
            || string.IsNullOrEmpty(metadata.DramaId)
            || string.IsNullOrEmpty(metadata.CurrentVideoId)
            || progress <= 0
        )
        {
            return;
        }

        MediaType mediaType = metadata.CurrentMediaType;
        string mediaId = metadata.DramaId;
        string videoId = metadata.CurrentVideoId;
        int epNumber = currentPart?.Number ?? 1;
        long posMs = progress * 1000L;
        long durMs = currentPart is not null ? (long)currentPart.Duration.TotalMilliseconds : 0;
        bool isLocal = metadata.IsLocalMode;
        bool reportOnline = !isLocal;
        LocalLibraryEntry? localEntry = metadata.LocalEntry;

        Drama? drama =
            isLocal && localEntry is not null
                ? new Drama
                {
                    Id = mediaId,
                    Title = localEntry.Metadata.Title,
                    CoverUrl = localEntry.CoverPath ?? string.Empty,
                    EpisodeCount =
                        localEntry.Metadata.TotalEpisodeCount > 0
                            ? localEntry.Metadata.TotalEpisodeCount
                            : localEntry.AvailableEpisodes.Count,
                    Remark = localEntry.Metadata.Description,
                }
                : metadata.DramaDetails?.Drama;

        VideoAlbum? album =
            isLocal && localEntry is not null
                ? new VideoAlbum
                {
                    Id = mediaId,
                    Title = localEntry.Metadata.Title,
                    CoverUrl = localEntry.CoverPath ?? string.Empty,
                    Description = localEntry.Metadata.Description,
                    VideoCount =
                        localEntry.Metadata.TotalEpisodeCount > 0
                            ? localEntry.Metadata.TotalEpisodeCount
                            : localEntry.AvailableEpisodes.Count,
                }
                : metadata.AlbumDetails?.Album;

        ShortVideo? shortVideo =
            isLocal && localEntry is not null
                ? new ShortVideo
                {
                    Id = !string.IsNullOrWhiteSpace(videoId) ? videoId : mediaId,
                    Title = localEntry.Metadata.Title,
                    CoverUrl = localEntry.CoverPath ?? string.Empty,
                    Duration = durMs > 0 ? TimeSpan.FromMilliseconds(durMs) : TimeSpan.Zero,
                    Author = new User { Name = localEntry.Metadata.Author },
                }
                : (metadata.CurrentShortVideo ?? currentPart?.ShortVideo);

        try
        {
            using CancellationTokenSource cts = new(TimeSpan.FromSeconds(2));
            switch (mediaType)
            {
                case MediaType.Drama:
                    await _historyService.ReportDramaHistoryAsync(
                        mediaId,
                        videoId,
                        epNumber,
                        posMs,
                        durMs,
                        drama,
                        reportOnline,
                        cts.Token
                    );
                    break;
                case MediaType.VideoAlbum:
                    await _historyService.ReportVideoAlbumHistoryAsync(
                        mediaId,
                        videoId,
                        epNumber,
                        posMs,
                        durMs,
                        album,
                        reportOnline,
                        cts.Token
                    );
                    break;
                case MediaType.ShortVideo:
                    await _historyService.ReportShortVideoHistoryAsync(
                        videoId,
                        posMs,
                        durMs,
                        shortVideo,
                        reportOnline,
                        cts.Token
                    );
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"尝试上报播放历史与进度时失败.");
        }
    }
}
