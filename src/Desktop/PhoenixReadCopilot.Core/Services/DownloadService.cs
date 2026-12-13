using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Security;
using System.Text;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Download;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 短剧、视频合集与短视频媒体下载服务实现.
/// </summary>
public sealed class DownloadService : IDownloadService, IDisposable
{
    private readonly ILogger<DownloadService> _logger;
    private readonly ISettingsService _settingsService;
    private readonly INotificationService _notificationService;
    private readonly IPlaybackMediaService _playbackMediaService;
    private readonly IDanmakuService _danmakuService;
    private readonly IStatisticsService _statisticsService;
    private readonly HttpClient _httpClient;
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _activeDownloads = new();

    public DownloadService(
        ILogger<DownloadService> logger,
        ISettingsService settingsService,
        INotificationService notificationService,
        IPlaybackMediaService playbackMediaService,
        IDanmakuService danmakuService,
        IStatisticsService statisticsService,
        IHttpClientFactory httpClientFactory
    )
    {
        _logger = logger;
        _settingsService = settingsService;
        _notificationService = notificationService;
        _playbackMediaService = playbackMediaService;
        _danmakuService = danmakuService;
        _statisticsService = statisticsService;
        _httpClient = httpClientFactory.CreateClient("PhoenixReadClient");
        _notificationService.CancelDownloadRequested += OnCancelDownloadRequested;
    }

    /// <inheritdoc/>
    public string DownloadFolderPath
    {
        get
        {
            string folder = _settingsService.Settings.DownloadFolder;
            if (string.IsNullOrWhiteSpace(folder))
            {
                folder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
                    "PhoenixRead Downloads"
                );
            }

            return folder;
        }
    }

    /// <inheritdoc/>
    public string GetWorkFolderPath(MediaType mediaType, string title, string mediaId) =>
        LocalDownloadStore.ResolveWorkFolder(DownloadFolderPath, mediaType, title, mediaId);

    /// <inheritdoc/>
    public async Task<string?> DownloadSingleVideoAsync(
        DownloadWorkInfo work,
        DownloadEpisodeItem episode,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(work.MediaId);
        ArgumentException.ThrowIfNullOrWhiteSpace(episode.VideoId);

        string tag = $"single_video_{work.MediaId}_{episode.VideoId}_{Guid.NewGuid():N}";
        using CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        _activeDownloads[tag] = linkedCts;

        string targetDir = GetWorkFolderPath(work.MediaType, work.Title, work.MediaId);
        string itemLabel = FormatItemLabel(work.MediaType, episode);

        _notificationService.UpdateProgressNotification(
            tag: tag,
            headerTitle: "DownloadingItemFormat".GetLocalized(work.Title),
            progressBarTitle: itemLabel,
            status: "ResolvingPlaybackSource".GetLocalized(),
            progress: 0.0,
            isCompleted: false,
            showCancelButton: true
        );

        try
        {
            CancellationToken ct = linkedCts.Token;
            IReadOnlyList<PlaybackMedia> mediaList = await ResolveMediaAsync(
                work.MediaType,
                work.MediaId,
                episode.VideoId,
                ct
            );

            PlaybackMedia? targetMedia = MediaQualityHelper.SelectBestMedia(
                mediaList,
                _settingsService.Settings.DownloadPreferQuality
            );

            if (targetMedia is null)
            {
                await _notificationService.RemoveNotificationAsync(tag);
                _notificationService.ShowSystemNotification(
                    title: "DownloadItemFailedFormat".GetLocalized(work.Title),
                    message: "NoPlaybackSourceForItemFormat".GetLocalized(itemLabel)
                );
                return null;
            }

            string stem = LocalDownloadStore.FormatEpisodeStem(episode.Index);
            string fileName = $"{stem}.mp4";

            string? outputPath = await DownloadMediaToFileAsync(
                targetMedia,
                targetDir,
                fileName,
                progress =>
                    _notificationService.UpdateProgressNotification(
                        tag: tag,
                        headerTitle: "DownloadingItemFormat".GetLocalized(work.Title),
                        progressBarTitle: itemLabel,
                        status: "DownloadingVideo".GetLocalized(),
                        progress: progress,
                        isCompleted: false,
                        showCancelButton: true
                    ),
                ct
            );

            if (outputPath is not null)
            {
                string? coverName = await EnsureCoverSavedAsync(work, targetDir, ct);
                await LocalDownloadStore.UpsertEpisodeAsync(
                    targetDir,
                    work,
                    new LocalEpisodeMetadata
                    {
                        Index = episode.Index > 0 ? episode.Index : 1,
                        VideoId = episode.VideoId,
                        Title = episode.Title,
                        FileName = fileName,
                        Quality = MediaQualityHelper.GetQualityScore(targetMedia),
                        DurationMs = episode.DurationMs,
                    },
                    coverName,
                    ct
                );

                await _notificationService.RemoveNotificationAsync(tag);
                _notificationService.ShowSystemNotification(
                    title: "DownloadItemCompletedFormat".GetLocalized(work.Title),
                    message: "ItemDownloadCompletedExclaimFormat".GetLocalized(itemLabel),
                    folderPath: targetDir
                );
                await _statisticsService.RecordActionAsync(
                    StatisticsActionType.DownloadCompleted,
                    1,
                    ct
                );
                OpenFolderIfConfigured(targetDir);
            }

            return outputPath;
        }
        catch (OperationCanceledException)
        {
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemCancelledFormat".GetLocalized(work.Title),
                message: "ItemDownloadCancelledCleanedFormat".GetLocalized(itemLabel)
            );
            return null;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"下载失败 ({itemLabel}): {ex.Message}");
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemFailedFormat".GetLocalized(work.Title),
                message: "ItemDownloadFailedWithReasonFormat".GetLocalized(itemLabel, ex.Message)
            );
            return null;
        }
        finally
        {
            _activeDownloads.TryRemove(tag, out _);
        }
    }

    /// <inheritdoc/>
    public async Task BatchDownloadVideosAsync(
        DownloadWorkInfo work,
        IReadOnlyList<DownloadEpisodeItem> episodes,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(work.MediaId);
        if (episodes is null || episodes.Count == 0)
        {
            return;
        }

        string tag = $"batch_video_{work.MediaId}_{Guid.NewGuid():N}";
        using CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        _activeDownloads[tag] = linkedCts;

        List<DownloadEpisodeItem> list = [.. episodes];
        int total = list.Count;
        string targetDir = GetWorkFolderPath(work.MediaType, work.Title, work.MediaId);

        _notificationService.UpdateProgressNotification(
            tag: tag,
            headerTitle: "DownloadingItemFormat".GetLocalized(work.Title),
            progressBarTitle: work.Title,
            status: "PreparingEpisodeDownloadFormat".GetLocalizedPlural(
                total,
                "PreparingEpisodeDownloadSingularFormat",
                total
            ),
            progress: 0.0,
            isCompleted: false,
            showCancelButton: true
        );

        int completedCount = 0;
        ConcurrentBag<(int Index, string Reason)> failedItems = [];
        VideoQualityPreference preferQuality = _settingsService.Settings.DownloadPreferQuality;

        try
        {
            CancellationToken ct = linkedCts.Token;
            string? coverName = await EnsureCoverSavedAsync(work, targetDir, ct);

            ParallelOptions parallelOptions = new()
            {
                MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount * 2, 4, 16),
                CancellationToken = ct,
            };

            await Parallel.ForEachAsync(list, parallelOptions, async (ep, itemCt) =>
            {
                try
                {
                    IReadOnlyList<PlaybackMedia> mediaList = await ResolveMediaAsync(
                        work.MediaType,
                        work.MediaId,
                        ep.VideoId,
                        itemCt
                    );

                    PlaybackMedia? targetMedia = MediaQualityHelper.SelectBestMedia(
                        mediaList,
                        preferQuality
                    );

                    if (targetMedia is null)
                    {
                        failedItems.Add((ep.Index, "FetchPlaybackSourceFailed".GetLocalized()));
                        return;
                    }

                    string stem = LocalDownloadStore.FormatEpisodeStem(ep.Index);
                    string fileName = $"{stem}.mp4";
                    string? result = await DownloadMediaToFileAsync(
                        targetMedia,
                        targetDir,
                        fileName,
                        onProgress: null,
                        itemCt
                    );

                    if (result is not null)
                    {
                        await LocalDownloadStore.UpsertEpisodeAsync(
                            targetDir,
                            work,
                            new LocalEpisodeMetadata
                            {
                                Index = ep.Index > 0 ? ep.Index : 1,
                                VideoId = ep.VideoId,
                                Title = ep.Title,
                                FileName = fileName,
                                Quality = MediaQualityHelper.GetQualityScore(targetMedia),
                                DurationMs = ep.DurationMs,
                            },
                            coverName,
                            itemCt
                        );

                        int done = Interlocked.Increment(ref completedCount);
                        await _statisticsService.RecordActionAsync(
                            StatisticsActionType.DownloadCompleted,
                            1,
                            itemCt
                        );
                        _notificationService.UpdateProgressNotification(
                            tag: tag,
                            headerTitle: "DownloadingItemFormat".GetLocalized(work.Title),
                            progressBarTitle: work.Title,
                            status: "DownloadedEpisodesProgressFormat".GetLocalizedPlural(
                                total,
                                "DownloadedEpisodesProgressSingularFormat",
                                done,
                                total
                            ),
                            progress: (double)done / total,
                            isCompleted: false,
                            showCancelButton: true
                        );
                    }
                    else
                    {
                        failedItems.Add((ep.Index, "WriteVideoFileFailed".GetLocalized()));
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.ZLogError(ex, $"第 {ep.Index} 集下载异常: {ex.Message}");
                    failedItems.Add((ep.Index, ex.Message));
                }
            });

            await _notificationService.RemoveNotificationAsync(tag);

            if (failedItems.IsEmpty)
            {
                _notificationService.ShowSystemNotification(
                    title: "DownloadItemCompletedFormat".GetLocalized(work.Title),
                    message: "AllEpisodesDownloadedFormat".GetLocalizedPlural(
                        total,
                        "AllEpisodesDownloadedSingularFormat",
                        total
                    ),
                    folderPath: targetDir
                );
                OpenFolderIfConfigured(targetDir);
            }
            else
            {
                string failedNums = string.Join(
                    "、",
                    failedItems.Select(f => f.Index).OrderBy(n => n)
                );
                _notificationService.ShowSystemNotification(
                    title: "DownloadItemCompletedFormat".GetLocalized(work.Title),
                    message: "PartialEpisodesDownloadFailedFormat".GetLocalizedPlural(
                        total,
                        "PartialEpisodesDownloadFailedSingularFormat",
                        completedCount,
                        total,
                        failedNums
                    ),
                    folderPath: targetDir
                );
                if (completedCount > 0)
                {
                    OpenFolderIfConfigured(targetDir);
                }
            }
        }
        catch (OperationCanceledException)
        {
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemCancelledFormat".GetLocalized(work.Title),
                message: "KeptCompletedEpisodesCleanedFormat".GetLocalizedPlural(
                    completedCount,
                    "KeptCompletedEpisodesCleanedSingularFormat",
                    completedCount
                ),
                folderPath: completedCount > 0 && Directory.Exists(targetDir) ? targetDir : null
            );
        }
        finally
        {
            _activeDownloads.TryRemove(tag, out _);
        }
    }

    /// <inheritdoc/>
    public async Task<string?> DownloadCoverAsync(
        DownloadWorkInfo work,
        CancellationToken cancellationToken = default
    )
    {
        string targetDir = GetWorkFolderPath(work.MediaType, work.Title, work.MediaId);
        if (work.CoverUri is null)
        {
            _notificationService.ShowSystemNotification(
                title: "CoverDownloadFailedFormat".GetLocalized(work.Title),
                message: "CoverImageUrlNotFound".GetLocalized()
            );
            return null;
        }

        try
        {
            Directory.CreateDirectory(targetDir);
            string savePath = Path.Combine(targetDir, "cover.jpg");
            byte[] bytes = await _httpClient.GetByteArrayAsync(work.CoverUri, cancellationToken);
            await File.WriteAllBytesAsync(savePath, bytes, cancellationToken);

            await LocalDownloadStore.UpsertEpisodeAsync(
                targetDir,
                work,
                episode: null,
                coverFileName: "cover.jpg",
                cancellationToken
            );

            _notificationService.ShowSystemNotification(
                title: "CoverDownloadCompletedFormat".GetLocalized(work.Title),
                message: "CoverSavedToLocalSucceed".GetLocalized(),
                folderPath: targetDir
            );
            OpenFolderIfConfigured(targetDir);

            return savePath;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"下载封面失败.");
            _notificationService.ShowSystemNotification(
                title: "CoverDownloadFailedFormat".GetLocalized(work.Title),
                message: "DownloadCoverFailedWithReasonFormat".GetLocalized(ex.Message)
            );
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task<string?> DownloadSingleDanmakuAsync(
        DownloadWorkInfo work,
        DownloadEpisodeItem episode,
        CancellationToken cancellationToken = default
    )
    {
        string targetDir = GetWorkFolderPath(work.MediaType, work.Title, work.MediaId);
        string itemLabel = FormatItemLabel(work.MediaType, episode);

        if (string.IsNullOrWhiteSpace(episode.VideoId))
        {
            _notificationService.ShowSystemNotification(
                title: "DanmakuDownloadTipFormat".GetLocalized(work.Title),
                message: "NoDanmakuDataForItemFormat".GetLocalized(itemLabel)
            );
            return null;
        }

        try
        {
            (string? path, bool empty) = await DownloadDanmakuFileCoreAsync(
                work,
                episode,
                targetDir,
                cancellationToken
            );

            if (empty)
            {
                _notificationService.ShowSystemNotification(
                    title: "DanmakuDownloadTipFormat".GetLocalized(work.Title),
                    message: "NoDanmakuYetForItemFormat".GetLocalized(itemLabel),
                    folderPath: Directory.Exists(targetDir) ? targetDir : null
                );
                return null;
            }

            if (path is not null)
            {
                _notificationService.ShowSystemNotification(
                    title: "DanmakuDownloadCompletedFormat".GetLocalized(work.Title),
                    message: "ItemDanmakuDownloadedFormat".GetLocalized(itemLabel),
                    folderPath: targetDir
                );
                OpenFolderIfConfigured(targetDir);
            }

            return path;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"下载{itemLabel}弹幕失败.");
            _notificationService.ShowSystemNotification(
                title: "DanmakuDownloadFailedFormat".GetLocalized(work.Title),
                message: "DownloadItemDanmakuFailedWithReasonFormat".GetLocalized(
                    itemLabel,
                    ex.Message
                )
            );
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task BatchDownloadDanmakuAsync(
        DownloadWorkInfo work,
        IReadOnlyList<DownloadEpisodeItem> episodes,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(work.MediaId);
        if (episodes is null || episodes.Count == 0)
        {
            return;
        }

        string tag = $"batch_danmaku_{work.MediaId}_{Guid.NewGuid():N}";
        using CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        _activeDownloads[tag] = linkedCts;

        List<DownloadEpisodeItem> list = [.. episodes];
        int total = list.Count;
        string targetDir = GetWorkFolderPath(work.MediaType, work.Title, work.MediaId);

        _notificationService.UpdateProgressNotification(
            tag: tag,
            headerTitle: "DownloadingDanmakuForItemFormat".GetLocalized(work.Title),
            progressBarTitle: work.Title,
            status: "PreparingDanmakuDownloadFormat".GetLocalizedPlural(
                total,
                "PreparingDanmakuDownloadSingularFormat",
                total
            ),
            progress: 0.0,
            isCompleted: false,
            showCancelButton: true
        );

        int completedCount = 0;
        int savedCount = 0;

        try
        {
            CancellationToken ct = linkedCts.Token;
            ParallelOptions parallelOptions = new()
            {
                MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount * 2, 4, 16),
                CancellationToken = ct,
            };

            await Parallel.ForEachAsync(list, parallelOptions, async (ep, itemCt) =>
            {
                try
                {
                    (string? path, _) = await DownloadDanmakuFileCoreAsync(
                        work,
                        ep,
                        targetDir,
                        itemCt
                    );
                    if (path is not null)
                    {
                        Interlocked.Increment(ref savedCount);
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.ZLogWarning(ex, $"第 {ep.Index} 集弹幕下载失败: {ex.Message}");
                }
                finally
                {
                    int done = Interlocked.Increment(ref completedCount);
                    _notificationService.UpdateProgressNotification(
                        tag: tag,
                        headerTitle: "DownloadingDanmakuForItemFormat".GetLocalized(work.Title),
                        progressBarTitle: work.Title,
                        status: "ProcessedEpisodesProgressFormat".GetLocalizedPlural(
                            total,
                            "ProcessedEpisodesProgressSingularFormat",
                            done,
                            total
                        ),
                        progress: (double)done / total,
                        isCompleted: false,
                        showCancelButton: true
                    );
                }
            });

            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DanmakuDownloadCompletedFormat".GetLocalized(work.Title),
                message: "SavedDanmakuEpisodesFormat".GetLocalizedPlural(
                    total,
                    "SavedDanmakuEpisodesSingularFormat",
                    savedCount,
                    total
                ),
                folderPath: savedCount > 0 && Directory.Exists(targetDir) ? targetDir : null
            );
            if (savedCount > 0)
            {
                OpenFolderIfConfigured(targetDir);
            }
        }
        catch (OperationCanceledException)
        {
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DanmakuDownloadCancelledFormat".GetLocalized(work.Title),
                message: "KeptDownloadedDanmakuCleanedFormat".GetLocalizedPlural(
                    savedCount,
                    "KeptDownloadedDanmakuCleanedSingularFormat",
                    savedCount
                ),
                folderPath: savedCount > 0 && Directory.Exists(targetDir) ? targetDir : null
            );
        }
        finally
        {
            _activeDownloads.TryRemove(tag, out _);
        }
    }

    /// <inheritdoc/>
    public async Task<string?> DownloadPostAsync(
        Post post,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(post);
        if (string.IsNullOrWhiteSpace(post.Id))
        {
            return null;
        }

        string title = !string.IsNullOrWhiteSpace(post.Title)
            ? post.Title
            : (
                !string.IsNullOrWhiteSpace(post.PureText)
                    ? post.PureText[..Math.Min(24, post.PureText.Length)]
                    : post.Id
            );
        string targetDir = GetWorkFolderPath(MediaType.Post, title, post.Id);

        _notificationService.ShowSystemNotification(
            title: "DownloadingItemFormat".GetLocalized(title),
            message: title
        );

        try
        {
            Directory.CreateDirectory(targetDir);

            List<LocalEpisodeMetadata> imageMetas = [];
            for (int i = 0; i < post.Images.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                CircleImage img = post.Images[i];
                if (string.IsNullOrWhiteSpace(img.Url))
                {
                    continue;
                }

                string ext = ResolveImageExtension(img.Url);
                string fileName = $"{i + 1:D3}{ext}";
                string savePath = Path.Combine(targetDir, fileName);

                byte[] bytes = await _httpClient.GetByteArrayAsync(img.Url, cancellationToken);
                await File.WriteAllBytesAsync(savePath, bytes, cancellationToken);

                imageMetas.Add(
                    new LocalEpisodeMetadata
                    {
                        Index = i + 1,
                        VideoId = fileName,
                        Title = fileName,
                        FileName = fileName,
                    }
                );
            }

            StringBuilder md = new();
            if (!string.IsNullOrWhiteSpace(post.Title))
            {
                md.AppendLine($"# {post.Title}");
                md.AppendLine();
            }

            if (!string.IsNullOrWhiteSpace(post.Author.Name))
            {
                string timePart =
                    post.CreatedAtUnixSeconds > 0
                        ? $" · {DateTimeOffset.FromUnixTimeSeconds(post.CreatedAtUnixSeconds).ToLocalTime():yyyy-MM-dd HH:mm}"
                        : string.Empty;
                md.AppendLine($"> {post.Author.Name}{timePart}");
                md.AppendLine();
            }

            if (!string.IsNullOrWhiteSpace(post.PureText))
            {
                md.AppendLine(post.PureText);
                md.AppendLine();
            }

            foreach (LocalEpisodeMetadata ep in imageMetas)
            {
                md.AppendLine($"![]({ep.FileName})");
                md.AppendLine();
            }

            string mdPath = Path.Combine(targetDir, "article.md");
            await File.WriteAllTextAsync(mdPath, md.ToString(), Encoding.UTF8, cancellationToken);

            string? coverFileName = imageMetas.FirstOrDefault()?.FileName;
            DownloadWorkInfo work = new(
                MediaType.Post,
                post.Id,
                title,
                post.Author.Name,
                post.PureText,
                CoverUri: null,
                TotalEpisodeCount: imageMetas.Count
            );
            await LocalDownloadStore.SavePostMetadataAsync(
                targetDir,
                work,
                imageMetas,
                coverFileName,
                cancellationToken
            );

            _notificationService.ShowSystemNotification(
                title: "DownloadItemCompletedFormat".GetLocalized(title),
                message: "DownloadPostSucceed".GetLocalized(),
                folderPath: targetDir
            );
            await _statisticsService.RecordActionAsync(
                StatisticsActionType.DownloadCompleted,
                1,
                cancellationToken
            );
            OpenFolderIfConfigured(targetDir);
            return targetDir;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"下载图文失败: {post.Id}");
            _notificationService.ShowSystemNotification(
                title: "DownloadItemFailedFormat".GetLocalized(title),
                message: "ItemDownloadFailedWithReasonFormat".GetLocalized(title, ex.Message)
            );
            return null;
        }
    }

    private static string ResolveImageExtension(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            string ext = Path.GetExtension(uri.AbsolutePath).ToLowerInvariant();
            if (ext is ".jpg" or ".jpeg" or ".png" or ".webp" or ".gif" or ".bmp")
            {
                return ext;
            }
        }
        return ".jpg";
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<LocalLibraryEntry>> GetDownloadedLibraryAsync(
        MediaType mediaType,
        CancellationToken cancellationToken = default
    ) => LocalDownloadStore.ScanEntriesAsync(DownloadFolderPath, mediaType, cancellationToken);

    /// <inheritdoc/>
    public Task DeleteLocalWorkAsync(
        string folderPath,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
        {
            return Task.CompletedTask;
        }

        return Task.Run(
            () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                Directory.Delete(folderPath, recursive: true);
            },
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public Task DecryptVideoAsync(
        string inputFilePath,
        string outputFilePath,
        string hexKey,
        CancellationToken cancellationToken = default
    )
    {
        byte[] keyBytes = Convert.FromHexString(hexKey);
        Mp4CencDecryptor.DecryptFile(inputFilePath, outputFilePath, keyBytes, cancellationToken);
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _notificationService.CancelDownloadRequested -= OnCancelDownloadRequested;
    }

    private void OnCancelDownloadRequested(object? sender, string tag)
    {
        if (_activeDownloads.TryGetValue(tag, out CancellationTokenSource? cts))
        {
            try
            {
                cts.Cancel();
            }
            catch { }
        }
    }

    private Task<IReadOnlyList<PlaybackMedia>> ResolveMediaAsync(
        MediaType mediaType,
        string mediaId,
        string videoId,
        CancellationToken cancellationToken
    ) =>
        mediaType == MediaType.Drama
            ? _playbackMediaService.ResolveDramaMediaAsync(
                mediaId,
                videoId,
                forceRefresh: false,
                cancellationToken
            )
            : _playbackMediaService.ResolveShortVideoMediaAsync(
                videoId,
                forceRefresh: false,
                cancellationToken
            );

    private async Task<string?> DownloadMediaToFileAsync(
        PlaybackMedia targetMedia,
        string targetDir,
        string fileName,
        Action<double>? onProgress,
        CancellationToken cancellationToken
    )
    {
        Directory.CreateDirectory(targetDir);
        string outputPath = Path.Combine(targetDir, fileName);
        string tempPath = Path.Combine(targetDir, $".temp_{Guid.NewGuid():N}.mp4");

        try
        {
            using (HttpRequestMessage request = new(HttpMethod.Get, targetMedia.Url))
            {
                string referer = !string.IsNullOrEmpty(targetMedia.Referer)
                    ? targetMedia.Referer
                    : "https://novel.snssdk.com";
                request.Headers.Referrer = new Uri(referer);
                request.Headers.TryAddWithoutValidation(
                    "User-Agent",
                    "com.phoenix.read/69132 (Linux; U; Android 16; zh_CN; WKL-AN20; Build/CP2A.260605.012; Cronet/TTNetVersion:04657795 2026-01-23 QuicVersion:c67e9834 2025-09-08)"
                );

                using HttpResponseMessage response = await _httpClient.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken
                );
                response.EnsureSuccessStatusCode();

                long? totalBytes = response.Content.Headers.ContentLength;
                await using Stream contentStream = await response.Content.ReadAsStreamAsync(
                    cancellationToken
                );
                await using FileStream fs = new(
                    tempPath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 81920,
                    FileOptions.Asynchronous
                );

                byte[] buffer = new byte[81920];
                long totalRead = 0;
                int lastPercent = -1;
                int read;
                while ((read = await contentStream.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await fs.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    totalRead += read;

                    if (onProgress is not null && totalBytes is > 0)
                    {
                        double ratio = Math.Clamp((double)totalRead / totalBytes.Value, 0.0, 0.99);
                        int percent = (int)(ratio * 100);
                        if (percent > lastPercent)
                        {
                            lastPercent = percent;
                            onProgress(ratio);
                        }
                    }
                }
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (!string.IsNullOrWhiteSpace(targetMedia.DecryptionKey))
            {
                byte[] keyBytes = Convert.FromHexString(targetMedia.DecryptionKey);
                await using FileStream encFs = new(
                    tempPath,
                    FileMode.Open,
                    FileAccess.ReadWrite,
                    FileShare.None,
                    bufferSize: 65536,
                    useAsync: false
                );

                Mp4CencDecryptor.DecryptInPlace(encFs, keyBytes, cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(tempPath, outputPath, overwrite: true);
            return outputPath;
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch { }
            }
        }
    }

    private async Task<(string? Path, bool IsEmpty)> DownloadDanmakuFileCoreAsync(
        DownloadWorkInfo work,
        DownloadEpisodeItem episode,
        string targetDir,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(episode.VideoId))
        {
            return (null, true);
        }

        DanmakuPage danmakuPage =
            work.MediaType == MediaType.Drama
                ? await _danmakuService.GetDramaEpisodeDanmakuAsync(
                    work.MediaId,
                    episode.VideoId,
                    0,
                    3600000,
                    cancellationToken: cancellationToken
                )
                : await _danmakuService.GetShortVideoDanmakuAsync(
                    episode.VideoId,
                    0,
                    3600000,
                    cancellationToken: cancellationToken
                );

        if (danmakuPage.Items is null || danmakuPage.Items.Count == 0)
        {
            return (null, true);
        }

        Directory.CreateDirectory(targetDir);
        string stem = LocalDownloadStore.FormatEpisodeStem(episode.Index);
        string fileName = $"{stem}.xml";
        string savePath = Path.Combine(targetDir, fileName);
        string tempPath = Path.Combine(targetDir, $".temp_{stem}_{Guid.NewGuid():N}.xml");

        try
        {
            StringBuilder sb = new();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            sb.AppendLine("<i>");
            sb.AppendLine("<chatserver>phoenixread</chatserver>");
            sb.AppendLine($"<chatid>{episode.VideoId}</chatid>");
            sb.AppendLine("<mission>0</mission>");
            sb.AppendLine($"<maxlimit>{danmakuPage.Items.Count}</maxlimit>");

            foreach (DanmakuItem item in danmakuPage.Items)
            {
                double timeSec = item.OffsetMs / 1000.0;
                sb.AppendLine(
                    CultureInfo.InvariantCulture,
                    $"<d p=\"{timeSec:F2},1,25,16777215,0,0,0,0\">{SecurityElement.Escape(item.Text)}</d>"
                );
            }

            sb.AppendLine("</i>");

            await File.WriteAllTextAsync(tempPath, sb.ToString(), Encoding.UTF8, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(tempPath, savePath, overwrite: true);

            await LocalDownloadStore.UpsertEpisodeAsync(
                targetDir,
                work,
                new LocalEpisodeMetadata
                {
                    Index = episode.Index > 0 ? episode.Index : 1,
                    VideoId = episode.VideoId,
                    Title = episode.Title,
                    DanmakuFileName = fileName,
                    DurationMs = episode.DurationMs,
                },
                coverFileName: null,
                cancellationToken
            );

            return (savePath, false);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch { }
            }
        }
    }

    private async Task<string?> EnsureCoverSavedAsync(
        DownloadWorkInfo work,
        string targetDir,
        CancellationToken cancellationToken
    )
    {
        string coverPath = Path.Combine(targetDir, "cover.jpg");
        if (File.Exists(coverPath))
        {
            return "cover.jpg";
        }

        if (work.CoverUri is null)
        {
            return null;
        }

        try
        {
            Directory.CreateDirectory(targetDir);
            byte[] bytes = await _httpClient.GetByteArrayAsync(work.CoverUri, cancellationToken);
            await File.WriteAllBytesAsync(coverPath, bytes, cancellationToken);
            return "cover.jpg";
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"自动保存封面失败: {ex.Message}");
            return null;
        }
    }

    private void OpenFolderIfConfigured(string folderPath)
    {
        if (!_settingsService.Settings.OpenFolderAfterDownload || !Directory.Exists(folderPath))
        {
            return;
        }

        try
        {
            Process.Start(
                new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{Path.GetFullPath(folderPath)}\"",
                    UseShellExecute = true,
                }
            );
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"打开下载文件夹失败: {folderPath}");
        }
    }

    private static string FormatItemLabel(MediaType mediaType, DownloadEpisodeItem episode) =>
        mediaType == MediaType.ShortVideo
            ? (
                string.IsNullOrWhiteSpace(episode.Title)
                    ? "CurrentVideo".GetLocalized()
                    : episode.Title
            )
            : "EpisodeNumberFormat".GetLocalized(episode.Index);
}
