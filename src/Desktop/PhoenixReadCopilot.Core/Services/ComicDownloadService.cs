using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;
using System.Security;
using System.Text;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Core.Models.Reading;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 漫画离线下载（解密图片目录 chapters/001/001.jpg + chapter.json）与 CBZ 导出服务实现.
/// </summary>
public sealed class ComicDownloadService : IComicDownloadService, IDisposable
{
    private const int BatchSize = 10;
    private const int MaxRetryRounds = 2;
    private static readonly TimeSpan BatchInterval = TimeSpan.FromMilliseconds(1500);

    private readonly PhoenixReadApiClient _apiClient;
    private readonly IComicService _comicService;
    private readonly ISettingsService _settingsService;
    private readonly IPathService _pathService;
    private readonly INotificationService _notificationService;
    private readonly HttpClient _httpClient;
    private readonly ILogger<ComicDownloadService> _logger;
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _activeTasks = new();

    public ComicDownloadService(
        PhoenixReadApiClient apiClient,
        IComicService comicService,
        ISettingsService settingsService,
        IPathService pathService,
        INotificationService notificationService,
        IHttpClientFactory httpClientFactory,
        ILogger<ComicDownloadService> logger
    )
    {
        _apiClient = apiClient;
        _comicService = comicService;
        _settingsService = settingsService;
        _pathService = pathService;
        _notificationService = notificationService;
        _httpClient = httpClientFactory.CreateClient("MediaDownloadClient");
        _logger = logger;
        _notificationService.CancelDownloadRequested += OnCancelDownloadRequested;
    }

    /// <inheritdoc/>
    public string DownloadFolderPath
    {
        get
        {
            string folder = _settingsService.Settings.DownloadFolder;
            return string.IsNullOrWhiteSpace(folder)
                ? Path.Combine(_pathService.SystemDownloadsFolder, "PhoenixRead Downloads")
                : folder;
        }
    }

    /// <inheritdoc/>
    public string GetComicFolderPath(string title, string comicId) =>
        LocalDownloadStore.ResolveWorkFolder(DownloadFolderPath, MediaType.Comic, title, comicId);

    /// <inheritdoc/>
    public async Task<string?> DownloadSingleChapterAsync(
        ComicDetails details,
        ComicChapter chapter,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(chapter);

        string tag = $"comic_ch_{details.Comic.Id}_{chapter.Id}_{Guid.NewGuid():N}";
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        _activeTasks[tag] = linked;
        CancellationToken ct = linked.Token;

        string displayTitle = NovelContentParser.FormatChapterDisplayTitle(
            chapter.ChapterNumber,
            chapter.Title
        );
        string folderPath = GetComicFolderPath(details.Comic.Title, details.Comic.Id);

        _notificationService.UpdateProgressNotification(
            tag: tag,
            headerTitle: "DownloadingItemFormat".GetLocalized(details.Comic.Title),
            progressBarTitle: displayTitle,
            status: "ComicFetchingChapterContent".GetLocalized(),
            progress: 0.0,
            isCompleted: false,
            showCancelButton: true
        );

        try
        {
            string? coverFile = await EnsureCoverSavedAsync(details.Comic, folderPath, ct);
            string relManifest = await LocalDownloadStore.ExecuteWithRetryAsync(
                async token =>
                {
                    ComicChapterContent content = await _comicService.GetChapterContentAsync(
                        details.Comic.Id,
                        chapter.Id,
                        token
                    );

                    return await SaveChapterImagesAsync(
                        details,
                        chapter,
                        content,
                        folderPath,
                        coverFile,
                        onImageProgress: (imgDone, imgTotal) =>
                        {
                            if (imgTotal > 0)
                            {
                                _notificationService.UpdateProgressNotification(
                                    tag: tag,
                                    headerTitle: "DownloadingItemFormat".GetLocalized(
                                        details.Comic.Title
                                    ),
                                    progressBarTitle: displayTitle,
                                    status: "ComicDownloadingImagesProgressFormat".GetLocalizedPlural(
                                        imgTotal,
                                        "ComicDownloadingImagesProgressSingularFormat",
                                        imgDone,
                                        imgTotal
                                    ),
                                    progress: Math.Clamp((double)imgDone / imgTotal, 0d, 1d),
                                    isCompleted: false,
                                    showCancelButton: true
                                );
                            }
                        },
                        token
                    );
                },
                ct
            );

            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemCompletedFormat".GetLocalized(details.Comic.Title),
                message: "ComicSingleChapterDownloadedFormat".GetLocalized(displayTitle),
                folderPath: folderPath
            );
            OpenFolderIfConfigured(folderPath);
            return Path.Combine(folderPath, relManifest);
        }
        catch (OperationCanceledException)
        {
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemCancelledFormat".GetLocalized(details.Comic.Title),
                message: "SingleChapterCancelledFormat".GetLocalized(displayTitle)
            );
            return null;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(
                ex,
                $"下载漫画话次失败: comicId={details.Comic.Id}, chapterId={chapter.Id}"
            );
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemFailedFormat".GetLocalized(details.Comic.Title),
                message: ex.Message
            );
            return null;
        }
        finally
        {
            _activeTasks.TryRemove(tag, out _);
        }
    }

    /// <inheritdoc/>
    public async Task DownloadChaptersAsync(
        ComicDetails details,
        IReadOnlyList<ComicChapter> chapters,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(details);
        if (chapters.Count == 0)
        {
            return;
        }

        string tag = $"comic_batch_{details.Comic.Id}_{Guid.NewGuid():N}";
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        _activeTasks[tag] = linked;
        CancellationToken ct = linked.Token;

        string folderPath = GetComicFolderPath(details.Comic.Title, details.Comic.Id);
        int total = chapters.Count;
        int done = 0;

        _notificationService.UpdateProgressNotification(
            tag: tag,
            headerTitle: "DownloadingItemFormat".GetLocalized(details.Comic.Title),
            progressBarTitle: details.Comic.Title,
            status: "ComicPreparingChapterDownloadFormat".GetLocalizedPlural(
                total,
                "ComicPreparingChapterDownloadSingularFormat",
                total
            ),
            progress: 0.0,
            isCompleted: false,
            showCancelButton: true
        );

        try
        {
            string? coverFile = await EnsureCoverSavedAsync(details.Comic, folderPath, ct);

            List<ComicChapter> missing = [];
            foreach (ComicChapter ch in chapters)
            {
                if (IsChapterCompleteOnDisk(folderPath, ch.ChapterNumber))
                {
                    done++;
                }
                else
                {
                    missing.Add(ch);
                }
            }

            if (done > 0 && missing.Count > 0)
            {
                ReportChapterDownloadProgress(tag, details.Comic.Title, done, total);
            }

            List<ComicChapter> failedChapters = await DownloadBatchesAsync(
                details,
                missing,
                folderPath,
                coverFile,
                ct
            );

            for (int round = 1; round <= MaxRetryRounds && failedChapters.Count > 0; round++)
            {
                _notificationService.UpdateProgressNotification(
                    tag: tag,
                    headerTitle: "DownloadingItemFormat".GetLocalized(details.Comic.Title),
                    progressBarTitle: details.Comic.Title,
                    status: "ComicRetryingFailedChaptersFormat".GetLocalized(
                        round,
                        failedChapters.Count
                    ),
                    progress: (double)done / total,
                    isCompleted: false,
                    showCancelButton: true
                );

                await Task.Delay(TimeSpan.FromSeconds(2 * round), ct);
                failedChapters = await DownloadBatchesAsync(
                    details,
                    failedChapters,
                    folderPath,
                    coverFile,
                    ct
                );
            }

            await _notificationService.RemoveNotificationAsync(tag);

            if (failedChapters.Count == 0)
            {
                _notificationService.ShowSystemNotification(
                    title: "DownloadItemCompletedFormat".GetLocalized(details.Comic.Title),
                    message: "ComicAllChaptersDownloadedFormat".GetLocalizedPlural(
                        total,
                        "ComicAllChaptersDownloadedSingularFormat",
                        total
                    ),
                    folderPath: folderPath
                );
                OpenFolderIfConfigured(folderPath);
            }
            else
            {
                string failedNums = string.Join(
                    "NumberListSeparator".GetLocalized(),
                    failedChapters.Select(c => c.ChapterNumber).Distinct().OrderBy(n => n)
                );
                _notificationService.ShowSystemNotification(
                    title: "DownloadItemCompletedFormat".GetLocalized(details.Comic.Title),
                    message: "ComicPartialChaptersDownloadFailedFormat".GetLocalizedPlural(
                        total,
                        "ComicPartialChaptersDownloadFailedSingularFormat",
                        done,
                        total,
                        failedNums
                    ),
                    folderPath: folderPath
                );
                if (done > 0)
                {
                    OpenFolderIfConfigured(folderPath);
                }
            }

            async Task<List<ComicChapter>> DownloadBatchesAsync(
                ComicDetails targetDetails,
                List<ComicChapter> targets,
                string targetFolder,
                string? targetCoverFile,
                CancellationToken batchCt
            )
            {
                List<ComicChapter> failed = [];
                for (int offset = 0; offset < targets.Count; offset += BatchSize)
                {
                    batchCt.ThrowIfCancellationRequested();
                    List<ComicChapter> batch = [.. targets.Skip(offset).Take(BatchSize)];
                    Dictionary<string, ComicChapterContent> fetched = await FetchBatchSafelyAsync(
                        targetDetails.Comic.Id,
                        batch,
                        batchCt
                    );

                    foreach (ComicChapter ch in batch)
                    {
                        batchCt.ThrowIfCancellationRequested();
                        try
                        {
                            ComicChapterContent? content = fetched.TryGetValue(
                                ch.Id,
                                out ComicChapterContent? value
                            )
                                ? value
                                : await _comicService.GetChapterContentAsync(
                                    targetDetails.Comic.Id,
                                    ch.Id,
                                    batchCt
                                );

                            if (content is null || content.Images.Count == 0)
                            {
                                failed.Add(ch);
                                continue;
                            }

                            await SaveChapterImagesAsync(
                                targetDetails,
                                ch,
                                content,
                                targetFolder,
                                targetCoverFile,
                                onImageProgress: null,
                                batchCt
                            );
                            done++;
                            ReportChapterDownloadProgress(
                                tag,
                                targetDetails.Comic.Title,
                                done,
                                total
                            );
                        }
                        catch (OperationCanceledException)
                        {
                            throw;
                        }
                        catch (Exception ex)
                        {
                            _logger.ZLogWarning(
                                ex,
                                $"下载漫画话次失败: comicId={targetDetails.Comic.Id}, chapter={ch.ChapterNumber}"
                            );
                            failed.Add(ch);
                        }
                    }

                    if (offset + BatchSize < targets.Count)
                    {
                        await Task.Delay(BatchInterval, batchCt);
                    }
                }

                return failed;
            }
        }
        catch (OperationCanceledException)
        {
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemCancelledFormat".GetLocalized(details.Comic.Title),
                message: "ComicKeptCompletedChaptersCleanedFormat".GetLocalizedPlural(
                    done,
                    "ComicKeptCompletedChaptersCleanedSingularFormat",
                    done
                )
            );
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"批量下载漫画失败: comicId={details.Comic.Id}");
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemFailedFormat".GetLocalized(details.Comic.Title),
                message: ex.Message
            );
        }
        finally
        {
            _activeTasks.TryRemove(tag, out _);
        }
    }

    /// <inheritdoc/>
    public async Task<string?> DownloadCoverAsync(
        ComicDetails details,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(details);
        string folderPath = GetComicFolderPath(details.Comic.Title, details.Comic.Id);
        if (string.IsNullOrWhiteSpace(details.Comic.CoverUrl))
        {
            _notificationService.ShowSystemNotification(
                title: "CoverDownloadFailedFormat".GetLocalized(details.Comic.Title),
                message: "CoverImageUrlNotFound".GetLocalized()
            );
            return null;
        }

        try
        {
            string? coverFile = await EnsureCoverSavedAsync(
                details.Comic,
                folderPath,
                cancellationToken,
                force: true
            );
            if (coverFile is not null)
            {
                await LocalDownloadStore.UpsertItemAsync(
                    folderPath,
                    BuildWorkInfo(details),
                    episode: null,
                    coverFileName: coverFile,
                    cancellationToken
                );
                _notificationService.ShowSystemNotification(
                    title: "CoverDownloadCompletedFormat".GetLocalized(details.Comic.Title),
                    message: "CoverSavedToLocalSucceed".GetLocalized(),
                    folderPath: folderPath
                );
                OpenFolderIfConfigured(folderPath);
                return Path.Combine(folderPath, coverFile);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"下载漫画封面失败: comicId={details.Comic.Id}");
            _notificationService.ShowSystemNotification(
                title: "CoverDownloadFailedFormat".GetLocalized(details.Comic.Title),
                message: "DownloadCoverFailedWithReasonFormat".GetLocalized(ex.Message)
            );
        }

        return null;
    }

    /// <inheritdoc/>
    public async Task<string?> ExportCbzAsync(
        ComicDetails details,
        IReadOnlyList<ComicChapter> chapters,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(details);
        if (chapters.Count == 0)
        {
            return null;
        }

        string tag = $"comic_cbz_{details.Comic.Id}_{Guid.NewGuid():N}";
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        _activeTasks[tag] = linked;
        CancellationToken ct = linked.Token;

        string folderPath = GetComicFolderPath(details.Comic.Title, details.Comic.Id);
        Directory.CreateDirectory(folderPath);
        string safeName = LocalDownloadStore.SanitizeFileName(details.Comic.Title, "Comic");
        string fileName = $"{safeName}.cbz";
        string outputPath = Path.Combine(folderPath, fileName);
        string tempPath = $"{outputPath}.{Guid.NewGuid():N}.tmp";

        _notificationService.UpdateProgressNotification(
            tag: tag,
            headerTitle: "ComicExportingCbzFormat".GetLocalized(details.Comic.Title),
            progressBarTitle: fileName,
            status: "ComicPreparingChapterDownloadFormat".GetLocalizedPlural(
                chapters.Count,
                "ComicPreparingChapterDownloadSingularFormat",
                chapters.Count
            ),
            progress: 0.0,
            isCompleted: false,
            showCancelButton: true
        );

        try
        {
            int total = chapters.Count;
            int done = 0;
            List<ComicChapter> failed = [];

            using (FileStream fs = new(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (ZipArchive archive = new(fs, ZipArchiveMode.Create, leaveOpen: false))
            {
                // 写入 ComicInfo.xml 元数据（兼容 Komga / Kavita / Mihon / 小幻阅读等）
                ZipArchiveEntry infoEntry = archive.CreateEntry(
                    "ComicInfo.xml",
                    CompressionLevel.Optimal
                );
                await using (Stream infoStream = infoEntry.Open())
                {
                    byte[] xmlBytes = Encoding.UTF8.GetBytes(BuildComicInfoXml(details, total));
                    await infoStream.WriteAsync(xmlBytes, ct);
                }

                List<ComicChapter> remaining = [.. chapters];
                for (int round = 0; round <= MaxRetryRounds && remaining.Count > 0; round++)
                {
                    if (round > 0)
                    {
                        _notificationService.UpdateProgressNotification(
                            tag: tag,
                            headerTitle: "ComicExportingCbzFormat".GetLocalized(
                                details.Comic.Title
                            ),
                            progressBarTitle: fileName,
                            status: "ComicRetryingFailedChaptersFormat".GetLocalized(
                                round,
                                remaining.Count
                            ),
                            progress: (double)done / total,
                            isCompleted: false,
                            showCancelButton: true
                        );
                        await Task.Delay(TimeSpan.FromSeconds(2 * round), ct);
                    }

                    List<ComicChapter> roundFailed = [];
                    for (int offset = 0; offset < remaining.Count; offset += BatchSize)
                    {
                        ct.ThrowIfCancellationRequested();
                        List<ComicChapter> batch = [.. remaining.Skip(offset).Take(BatchSize)];

                        // 优先仅对本地未完整话次发批量请求
                        List<ComicChapter> needRemote =
                        [
                            .. batch.Where(ch =>
                                !IsChapterCompleteOnDisk(folderPath, ch.ChapterNumber)
                            ),
                        ];
                        Dictionary<string, ComicChapterContent> remoteMap =
                            needRemote.Count > 0
                                ? await FetchBatchSafelyAsync(details.Comic.Id, needRemote, ct)
                                : [];

                        foreach (ComicChapter ch in batch)
                        {
                            ct.ThrowIfCancellationRequested();
                            try
                            {
                                bool written = await WriteChapterToCbzAsync(
                                    archive,
                                    details.Comic.Id,
                                    ch,
                                    folderPath,
                                    remoteMap.TryGetValue(ch.Id, out ComicChapterContent? c)
                                        ? c
                                        : null,
                                    ct
                                );
                                if (!written)
                                {
                                    roundFailed.Add(ch);
                                    continue;
                                }

                                done++;
                                _notificationService.UpdateProgressNotification(
                                    tag: tag,
                                    headerTitle: "ComicExportingCbzFormat".GetLocalized(
                                        details.Comic.Title
                                    ),
                                    progressBarTitle: fileName,
                                    status: "ComicDownloadedChaptersProgressFormat".GetLocalizedPlural(
                                        total,
                                        "ComicDownloadedChaptersProgressSingularFormat",
                                        done,
                                        total
                                    ),
                                    progress: Math.Clamp((double)done / total, 0d, 1d),
                                    isCompleted: false,
                                    showCancelButton: true
                                );
                            }
                            catch (OperationCanceledException)
                            {
                                throw;
                            }
                            catch (Exception ex)
                            {
                                _logger.ZLogWarning(
                                    ex,
                                    $"导出 CBZ 话次失败: comicId={details.Comic.Id}, chapter={ch.ChapterNumber}"
                                );
                                roundFailed.Add(ch);
                            }
                        }

                        if (needRemote.Count > 0 && offset + BatchSize < remaining.Count)
                        {
                            await Task.Delay(BatchInterval, ct);
                        }
                    }

                    remaining = roundFailed;
                }

                failed = remaining;
            }

            await _notificationService.RemoveNotificationAsync(tag);

            if (done == 0)
            {
                TryDeleteFile(tempPath);
                _notificationService.ShowSystemNotification(
                    title: "DownloadItemFailedFormat".GetLocalized(details.Comic.Title),
                    message: "ComicExportNoChaptersLoaded".GetLocalized()
                );
                return null;
            }

            File.Move(tempPath, outputPath, overwrite: true);
            string message =
                failed.Count == 0
                    ? "ComicCbzExportedFormat".GetLocalized(fileName)
                    : "ComicPartialCbzExportedFormat".GetLocalized(
                        fileName,
                        done,
                        total,
                        string.Join(
                            "NumberListSeparator".GetLocalized(),
                            failed.Select(c => c.ChapterNumber).OrderBy(n => n)
                        )
                    );
            _notificationService.ShowSystemNotification(
                title: "ExportItemCompletedFormat".GetLocalized(details.Comic.Title),
                message: message,
                folderPath: folderPath
            );
            OpenFolderIfConfigured(folderPath);
            return outputPath;
        }
        catch (OperationCanceledException)
        {
            TryDeleteFile(tempPath);
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "ExportItemCancelledFormat".GetLocalized(details.Comic.Title),
                message: "ComicExportCancelledFormat".GetLocalized(fileName)
            );
            return null;
        }
        catch (Exception ex)
        {
            TryDeleteFile(tempPath);
            _logger.ZLogError(ex, $"导出 CBZ 失败: comicId={details.Comic.Id}");
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemFailedFormat".GetLocalized(details.Comic.Title),
                message: ex.Message
            );
            return null;
        }
        finally
        {
            _activeTasks.TryRemove(tag, out _);
        }
    }

    /// <inheritdoc/>
    public async Task<ComicChapterLocalManifest?> TryLoadLocalChapterManifestAsync(
        LocalLibraryEntry entry,
        string chapterId,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(entry);
        LocalItemMetadata? ep = entry.AvailableItems.FirstOrDefault(e =>
            string.Equals(e.ItemId, chapterId, StringComparison.Ordinal)
        );
        if (ep is null || string.IsNullOrWhiteSpace(ep.FileName))
        {
            return null;
        }

        string path = Path.Combine(entry.FolderPath, ep.FileName);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            string json = await File.ReadAllTextAsync(path, Encoding.UTF8, cancellationToken);
            return JsonAotSerializer.Deserialize<ComicChapterLocalManifest>(json);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"读取本地漫画话次清单失败: {path}");
            return null;
        }
    }

    /// <inheritdoc/>
    public string ResolveLocalImagePath(
        LocalLibraryEntry entry,
        int chapterNumber,
        string fileName
    ) =>
        Path.Combine(
            entry.FolderPath,
            "chapters",
            LocalDownloadStore.FormatItemStem(chapterNumber),
            fileName
        );

    /// <inheritdoc/>
    public ComicDetails BuildLocalDetails(LocalLibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        Comic comic = new()
        {
            Id = entry.Metadata.MediaId,
            Title = entry.Metadata.Title,
            Description = entry.Metadata.Description,
            CoverUrl = entry.CoverPath ?? string.Empty,
            Author = new User { Name = entry.Metadata.Author },
            ChapterCount =
                entry.Metadata.TotalItemCount > 0
                    ? entry.Metadata.TotalItemCount
                    : entry.AvailableItems.Count,
        };

        List<ComicChapter> chapters =
        [
            .. entry.AvailableItems.Select(ep => new ComicChapter
            {
                Id = ep.ItemId,
                Title = ep.Title,
                VolumeName = ResolveLocalChapterVolumeName(entry, ep),
                ChapterNumber = ep.ItemNumber,
            }),
        ];

        return new ComicDetails { Comic = comic, Chapters = chapters };
    }

    private static string ResolveLocalChapterVolumeName(
        LocalLibraryEntry entry,
        LocalItemMetadata ep
    )
    {
        if (!string.IsNullOrWhiteSpace(ep.VolumeName))
        {
            return ep.VolumeName;
        }

        if (string.IsNullOrWhiteSpace(ep.FileName))
        {
            return string.Empty;
        }

        try
        {
            string manifestPath = Path.Combine(entry.FolderPath, ep.FileName);
            if (!File.Exists(manifestPath))
            {
                return string.Empty;
            }

            ComicChapterLocalManifest? manifest =
                JsonAotSerializer.Deserialize<ComicChapterLocalManifest>(
                    File.ReadAllText(manifestPath, Encoding.UTF8)
                );
            return manifest?.VolumeName ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private async Task<string> SaveChapterImagesAsync(
        ComicDetails details,
        ComicChapter chapter,
        ComicChapterContent content,
        string folderPath,
        string? coverFile,
        Action<int, int>? onImageProgress,
        CancellationToken ct
    )
    {
        string stem = LocalDownloadStore.FormatItemStem(chapter.ChapterNumber);
        string chapterDir = Path.Combine(folderPath, "chapters", stem);
        Directory.CreateDirectory(chapterDir);

        List<ComicLocalImageEntry> localImages = [];
        int totalImages = content.Images.Count;
        for (int i = 0; i < totalImages; i++)
        {
            ct.ThrowIfCancellationRequested();
            ComicImage image = content.Images[i];
            string imgName = $"{(i + 1):D3}.jpg";
            string imgPath = Path.Combine(chapterDir, imgName);

            if (!File.Exists(imgPath) || new FileInfo(imgPath).Length == 0)
            {
                byte[] bytes = await _comicService.GetImageBytesAsync(
                    content,
                    image,
                    isThumbnail: false,
                    ct
                );
                string tmp = $"{imgPath}.{Guid.NewGuid():N}.tmp";
                try
                {
                    await File.WriteAllBytesAsync(tmp, bytes, ct);
                    File.Move(tmp, imgPath, overwrite: true);
                }
                finally
                {
                    TryDeleteFile(tmp);
                }
            }

            localImages.Add(
                new ComicLocalImageEntry
                {
                    FileName = imgName,
                    Width = image.Width,
                    Height = image.Height,
                    Md5 = image.Md5,
                }
            );
            onImageProgress?.Invoke(i + 1, totalImages);
        }

        ComicChapterLocalManifest manifest = new()
        {
            Id = chapter.Id,
            ComicId = details.Comic.Id,
            ChapterNumber = chapter.ChapterNumber,
            Title = chapter.Title,
            VolumeName = chapter.VolumeName,
            PublishedAtUnixSeconds = chapter.PublishedAtUnixSeconds,
            Images = localImages,
        };

        string relManifest = Path.Combine("chapters", stem, "chapter.json");
        string manifestPath = Path.Combine(folderPath, relManifest);
        string tmpManifest = $"{manifestPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllTextAsync(
                tmpManifest,
                JsonAotSerializer.Serialize(manifest),
                Encoding.UTF8,
                ct
            );
            File.Move(tmpManifest, manifestPath, overwrite: true);
        }
        finally
        {
            TryDeleteFile(tmpManifest);
        }

        await LocalDownloadStore.UpsertItemAsync(
            folderPath,
            BuildWorkInfo(details),
            new LocalItemMetadata
            {
                ItemNumber = chapter.ChapterNumber,
                ItemId = chapter.Id,
                Title = chapter.Title,
                VolumeName = chapter.VolumeName,
                FileName = relManifest,
            },
            coverFile,
            ct
        );

        return relManifest;
    }

    private async Task<bool> WriteChapterToCbzAsync(
        ZipArchive archive,
        string comicId,
        ComicChapter chapter,
        string folderPath,
        ComicChapterContent? prefetched,
        CancellationToken ct
    )
    {
        string stem = LocalDownloadStore.FormatItemStem(chapter.ChapterNumber);
        string safeChTitle = LocalDownloadStore.SanitizeFileName(
            NovelContentParser.FormatChapterDisplayTitle(chapter.ChapterNumber, chapter.Title),
            stem
        );
        string chapterPrefix = $"{stem}_{safeChTitle}";

        // 优先从本地已下载目录读取
        string manifestPath = Path.Combine(folderPath, "chapters", stem, "chapter.json");
        if (File.Exists(manifestPath))
        {
            ComicChapterLocalManifest? manifest =
                JsonAotSerializer.Deserialize<ComicChapterLocalManifest>(
                    await File.ReadAllTextAsync(manifestPath, Encoding.UTF8, ct)
                );
            if (manifest is { Images.Count: > 0 })
            {
                bool allLocal = manifest.Images.All(img =>
                    File.Exists(Path.Combine(folderPath, "chapters", stem, img.FileName))
                );
                if (allLocal)
                {
                    foreach (ComicLocalImageEntry img in manifest.Images)
                    {
                        ct.ThrowIfCancellationRequested();
                        string src = Path.Combine(folderPath, "chapters", stem, img.FileName);
                        ZipArchiveEntry entry = archive.CreateEntry(
                            $"{chapterPrefix}/{img.FileName}",
                            CompressionLevel.NoCompression
                        );
                        await using Stream dst = entry.Open();
                        await using FileStream input = File.OpenRead(src);
                        await input.CopyToAsync(dst, ct);
                    }

                    return true;
                }
            }
        }

        ComicChapterContent? content = prefetched
            ?? await _comicService.GetChapterContentAsync(comicId, chapter.Id, ct);
        if (content is null || content.Images.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < content.Images.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            byte[] bytes = await _comicService.GetImageBytesAsync(
                content,
                content.Images[i],
                isThumbnail: false,
                ct
            );
            ZipArchiveEntry entry = archive.CreateEntry(
                $"{chapterPrefix}/{(i + 1):D3}.jpg",
                CompressionLevel.NoCompression
            );
            await using Stream dst = entry.Open();
            await dst.WriteAsync(bytes, ct);
        }

        return true;
    }

    private async Task<Dictionary<string, ComicChapterContent>> FetchBatchSafelyAsync(
        string comicId,
        IReadOnlyList<ComicChapter> batch,
        CancellationToken ct
    )
    {
        Dictionary<string, ComicChapterContent> map = [with(StringComparer.Ordinal)];
        try
        {
            IReadOnlyList<ComicChapterContent> fetched =
                await _apiClient.GetBatchComicChapterContentsAsync(comicId, batch, ct);
            foreach (ComicChapterContent item in fetched)
            {
                if (!string.IsNullOrWhiteSpace(item.Id))
                {
                    map[item.Id] = item;
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(
                ex,
                $"批量获取漫画话次失败，将回退单话获取: comicId={comicId}, count={batch.Count}"
            );
        }

        return map;
    }

    private async Task<string?> EnsureCoverSavedAsync(
        Comic comic,
        string folderPath,
        CancellationToken ct,
        bool force = false
    )
    {
        if (string.IsNullOrWhiteSpace(comic.CoverUrl))
        {
            return null;
        }

        Directory.CreateDirectory(folderPath);
        string coverFile = "cover.jpg";
        string coverPath = Path.Combine(folderPath, coverFile);
        if (!force && File.Exists(coverPath) && new FileInfo(coverPath).Length > 0)
        {
            return coverFile;
        }

        try
        {
            byte[] bytes = await _httpClient.GetByteArrayAsync(comic.CoverUrl, ct);
            if (bytes.Length == 0)
            {
                return null;
            }

            string tmp = $"{coverPath}.{Guid.NewGuid():N}.tmp";
            try
            {
                await File.WriteAllBytesAsync(tmp, bytes, ct);
                File.Move(tmp, coverPath, overwrite: true);
            }
            finally
            {
                TryDeleteFile(tmp);
            }

            return coverFile;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"保存漫画封面失败: comicId={comic.Id}");
            return null;
        }
    }

    private void ReportChapterDownloadProgress(string tag, string title, int done, int total)
    {
        _notificationService.UpdateProgressNotification(
            tag: tag,
            headerTitle: "DownloadingItemFormat".GetLocalized(title),
            progressBarTitle: title,
            status: "ComicDownloadedChaptersProgressFormat".GetLocalizedPlural(
                total,
                "ComicDownloadedChaptersProgressSingularFormat",
                done,
                total
            ),
            progress: Math.Clamp((double)done / total, 0d, 1d),
            isCompleted: false,
            showCancelButton: true
        );
    }

    private static bool IsChapterCompleteOnDisk(string folderPath, int chapterNumber)
    {
        string stem = LocalDownloadStore.FormatItemStem(chapterNumber);
        string manifestPath = Path.Combine(folderPath, "chapters", stem, "chapter.json");
        if (!File.Exists(manifestPath))
        {
            return false;
        }

        try
        {
            ComicChapterLocalManifest? manifest =
                JsonAotSerializer.Deserialize<ComicChapterLocalManifest>(
                    File.ReadAllText(manifestPath, Encoding.UTF8)
                );
            return manifest is { Images.Count: > 0 }
                && manifest.Images.All(img =>
                    File.Exists(Path.Combine(folderPath, "chapters", stem, img.FileName))
                );
        }
        catch
        {
            return false;
        }
    }

    private static DownloadWorkInfo BuildWorkInfo(ComicDetails details) =>
        new(
            MediaType.Comic,
            details.Comic.Id,
            details.Comic.Title,
            details.Comic.Author.Name,
            details.Comic.Description,
            UriHelper.TryCreateAbsolute(details.Comic.CoverUrl),
            details.Chapters.Count > 0 ? details.Chapters.Count : details.Comic.ChapterCount
        );

    private static string BuildComicInfoXml(ComicDetails details, int pageCount)
    {
        Comic c = details.Comic;
        string tags = string.Join(
            ", ",
            c.Tags.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim())
        );
        return $"""
            <?xml version="1.0" encoding="utf-8"?>
            <ComicInfo xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
              <Title>{SecurityElement.Escape(c.Title)}</Title>
              <Summary>{SecurityElement.Escape(c.Description)}</Summary>
              <Writer>{SecurityElement.Escape(c.Author.Name)}</Writer>
              <Genre>{SecurityElement.Escape(c.Category)}</Genre>
              <Tags>{SecurityElement.Escape(tags)}</Tags>
              <Count>{pageCount}</Count>
              <Manga>No</Manga>
            </ComicInfo>
            """;
    }

    private void OpenFolderIfConfigured(string folderPath)
    {
        if (!_settingsService.Settings.OpenFolderAfterDownload || !Directory.Exists(folderPath))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo { FileName = folderPath, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"打开漫画下载目录失败: {folderPath}");
        }
    }

    private void OnCancelDownloadRequested(object? sender, string tag)
    {
        if (_activeTasks.TryGetValue(tag, out CancellationTokenSource? cts))
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException) { }
            catch (AggregateException) { }
        }
    }

    private static void TryDeleteFile(string path)
    {
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch { }
    }

    public void Dispose()
    {
        _notificationService.CancelDownloadRequested -= OnCancelDownloadRequested;
        foreach (CancellationTokenSource cts in _activeTasks.Values)
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException) { }
            catch (AggregateException) { }
        }
        _activeTasks.Clear();
    }
}
