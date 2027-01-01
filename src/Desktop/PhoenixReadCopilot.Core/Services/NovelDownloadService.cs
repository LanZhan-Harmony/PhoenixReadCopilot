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
/// 小说离线下载与 EPUB / TXT 导出服务实现（主存储为 metadata.json + chapters/001.json）.
/// </summary>
public sealed class NovelDownloadService : INovelDownloadService, IDisposable
{
    private const int BatchSize = 10;
    private const int MaxRetryRounds = 2;
    private static readonly TimeSpan BatchInterval = TimeSpan.FromMilliseconds(1500);

    private readonly PhoenixReadApiClient _apiClient;
    private readonly INovelService _novelService;
    private readonly ISettingsService _settingsService;
    private readonly IPathService _pathService;
    private readonly INotificationService _notificationService;
    private readonly HttpClient _httpClient;
    private readonly ILogger<NovelDownloadService> _logger;
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _activeTasks = new();

    public NovelDownloadService(
        PhoenixReadApiClient apiClient,
        INovelService novelService,
        ISettingsService settingsService,
        IPathService pathService,
        INotificationService notificationService,
        IHttpClientFactory httpClientFactory,
        ILogger<NovelDownloadService> logger
    )
    {
        _apiClient = apiClient;
        _novelService = novelService;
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
    public string GetNovelFolderPath(string title, string novelId) =>
        LocalDownloadStore.ResolveWorkFolder(DownloadFolderPath, MediaType.Novel, title, novelId);

    /// <inheritdoc/>
    public async Task<string?> DownloadSingleChapterAsync(
        NovelDetails details,
        NovelChapter chapter,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(chapter);

        string tag = $"novel_ch_{details.Novel.Id}_{chapter.Id}_{Guid.NewGuid():N}";
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        _activeTasks[tag] = linked;
        string displayTitle = NovelContentParser.FormatChapterDisplayTitle(
            chapter.ChapterNumber,
            chapter.Title
        );

        _notificationService.UpdateProgressNotification(
            tag: tag,
            headerTitle: "DownloadingItemFormat".GetLocalized(details.Novel.Title),
            progressBarTitle: displayTitle,
            status: "NovelFetchingChapterContent".GetLocalized(),
            progress: 0,
            isCompleted: false,
            showCancelButton: true
        );

        try
        {
            string folderPath = GetNovelFolderPath(details.Novel.Title, details.Novel.Id);
            string? coverFile = await EnsureCoverSavedAsync(
                details.Novel,
                folderPath,
                linked.Token
            );
            string relFile = await LocalDownloadStore.ExecuteWithRetryAsync(
                async token =>
                {
                    NovelChapterContent content = await _novelService.GetChapterContentAsync(
                        details.Novel.Id,
                        chapter.Id,
                        token
                    );

                    return await SaveChapterJsonAsync(
                        folderPath,
                        details,
                        chapter,
                        content,
                        coverFile,
                        token
                    );
                },
                linked.Token
            );
            string fullPath = Path.Combine(folderPath, relFile);

            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemCompletedFormat".GetLocalized(details.Novel.Title),
                message: "ItemDownloadCompletedExclaimFormat".GetLocalized(displayTitle),
                folderPath: folderPath
            );

            OpenFolderIfConfigured(folderPath);
            return fullPath;
        }
        catch (OperationCanceledException)
        {
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemCancelledFormat".GetLocalized(details.Novel.Title),
                message: "ItemDownloadCancelledCleanedFormat".GetLocalized(displayTitle)
            );
            return null;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(
                ex,
                $"下载小说章节失败: novelId={details.Novel.Id}, chapterId={chapter.Id}"
            );
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemFailedFormat".GetLocalized(details.Novel.Title),
                message: "ItemDownloadFailedWithReasonFormat".GetLocalized(displayTitle, ex.Message)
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
        NovelDetails details,
        IReadOnlyList<NovelChapter> chapters,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(details);
        if (chapters.Count == 0)
        {
            return;
        }

        string tag = $"novel_batch_{details.Novel.Id}_{Guid.NewGuid():N}";
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        _activeTasks[tag] = linked;
        CancellationToken ct = linked.Token;

        string folderPath = GetNovelFolderPath(details.Novel.Title, details.Novel.Id);
        int total = chapters.Count;
        int done = 0;

        _notificationService.UpdateProgressNotification(
            tag: tag,
            headerTitle: "DownloadingItemFormat".GetLocalized(details.Novel.Title),
            progressBarTitle: details.Novel.Title,
            status: "PreparingChapterDownloadFormat".GetLocalizedPlural(
                total,
                "PreparingChapterDownloadSingularFormat",
                total
            ),
            progress: 0.0,
            isCompleted: false,
            showCancelButton: true
        );

        try
        {
            string? coverFile = await EnsureCoverSavedAsync(details.Novel, folderPath, ct);

            // 分离已下载与待下载章节
            List<NovelChapter> missing = [];
            foreach (NovelChapter ch in chapters)
            {
                string rel = GetChapterRelativePath(ch.ChapterNumber);
                if (File.Exists(Path.Combine(folderPath, rel)))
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
                ReportChapterDownloadProgress(tag, details.Novel.Title, done, total);
            }

            List<NovelChapter> failedChapters = await DownloadBatchesAsync(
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
                    headerTitle: "DownloadingItemFormat".GetLocalized(details.Novel.Title),
                    progressBarTitle: details.Novel.Title,
                    status: "RetryingFailedChaptersFormat".GetLocalized(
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
                    title: "DownloadItemCompletedFormat".GetLocalized(details.Novel.Title),
                    message: "AllChaptersDownloadedFormat".GetLocalizedPlural(
                        total,
                        "AllChaptersDownloadedSingularFormat",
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
                    title: "DownloadItemCompletedFormat".GetLocalized(details.Novel.Title),
                    message: "PartialChaptersDownloadFailedFormat".GetLocalizedPlural(
                        total,
                        "PartialChaptersDownloadFailedSingularFormat",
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

            async Task<List<NovelChapter>> DownloadBatchesAsync(
                NovelDetails targetDetails,
                List<NovelChapter> targets,
                string targetFolder,
                string? targetCoverFile,
                CancellationToken batchCt
            )
            {
                List<NovelChapter> failed = [];
                for (int offset = 0; offset < targets.Count; offset += BatchSize)
                {
                    batchCt.ThrowIfCancellationRequested();
                    List<NovelChapter> batch = [.. targets.Skip(offset).Take(BatchSize)];
                    Dictionary<string, NovelChapterContent> fetched = await FetchBatchSafelyAsync(
                        targetDetails.Novel.Id,
                        batch,
                        batchCt
                    );

                    foreach (NovelChapter ch in batch)
                    {
                        if (fetched.TryGetValue(ch.Id, out NovelChapterContent? content))
                        {
                            try
                            {
                                await SaveChapterJsonAsync(
                                    targetFolder,
                                    targetDetails,
                                    ch,
                                    content,
                                    targetCoverFile,
                                    batchCt
                                );
                                done++;
                                ReportChapterDownloadProgress(
                                    tag,
                                    targetDetails.Novel.Title,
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
                                    $"写入小说章节失败: novelId={targetDetails.Novel.Id}, chapter={ch.ChapterNumber}"
                                );
                                failed.Add(ch);
                            }
                        }
                        else
                        {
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
                title: "DownloadItemCancelledFormat".GetLocalized(details.Novel.Title),
                message: "KeptCompletedChaptersCleanedFormat".GetLocalizedPlural(
                    done,
                    "KeptCompletedChaptersCleanedSingularFormat",
                    done
                ),
                folderPath: done > 0 && Directory.Exists(folderPath) ? folderPath : null
            );
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"批量下载小说失败: novelId={details.Novel.Id}");
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemFailedFormat".GetLocalized(details.Novel.Title),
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
        NovelDetails details,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(details);
        string folderPath = GetNovelFolderPath(details.Novel.Title, details.Novel.Id);
        string? fileName = await EnsureCoverSavedAsync(
            details.Novel,
            folderPath,
            cancellationToken
        );
        if (fileName is null)
        {
            return null;
        }

        await LocalDownloadStore.UpsertItemAsync(
            folderPath,
            CreateWorkInfo(details),
            episode: null,
            coverFileName: fileName,
            cancellationToken: cancellationToken
        );
        OpenFolderIfConfigured(folderPath);
        return Path.Combine(folderPath, fileName);
    }

    /// <inheritdoc/>
    public async Task<string?> ExportEpubAsync(
        NovelDetails details,
        IReadOnlyList<NovelChapter> chapters,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(details);
        if (chapters.Count == 0)
        {
            return null;
        }

        string tag = $"novel_epub_{details.Novel.Id}_{Guid.NewGuid():N}";
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        _activeTasks[tag] = linked;
        CancellationToken ct = linked.Token;

        string folderPath = GetNovelFolderPath(details.Novel.Title, details.Novel.Id);
        Directory.CreateDirectory(folderPath);
        string safeName = LocalDownloadStore.SanitizeFileName(details.Novel.Title, "novel");
        string fileName = $"{safeName}.epub";
        string epubPath = Path.Combine(folderPath, fileName);
        string tempPath = epubPath + ".tmp";

        try
        {
            List<(NovelChapter Chapter, NovelChapterDocument Doc)> resolved =
                await ResolveChaptersForExportAsync(details, chapters, tag, fileName, ct);
            if (resolved.Count == 0)
            {
                await _notificationService.RemoveNotificationAsync(tag);
                _notificationService.ShowSystemNotification(
                    title: "DownloadItemFailedFormat".GetLocalized(details.Novel.Title),
                    message: "NovelExportNoChaptersLoaded".GetLocalized()
                );
                return null;
            }

            string? coverFile = await EnsureCoverSavedAsync(details.Novel, folderPath, ct);
            byte[]? coverBytes =
                coverFile is not null && File.Exists(Path.Combine(folderPath, coverFile))
                    ? await File.ReadAllBytesAsync(Path.Combine(folderPath, coverFile), ct)
                    : null;

            await Task.Run(
                () => WriteEpubArchive(tempPath, details.Novel, resolved, coverBytes),
                ct
            );
            File.Move(tempPath, epubPath, overwrite: true);

            await NotifyExportCompletedAsync(
                details.Novel.Title,
                tag,
                fileName,
                chapters,
                resolved,
                folderPath
            );
            OpenFolderIfConfigured(folderPath);
            return epubPath;
        }
        catch (OperationCanceledException)
        {
            TryDeleteFile(tempPath);
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "ExportItemCancelledFormat".GetLocalized(details.Novel.Title),
                message: "NovelExportCancelledFormat".GetLocalized(fileName)
            );
            return null;
        }
        catch (Exception ex)
        {
            TryDeleteFile(tempPath);
            _logger.ZLogError(ex, $"导出 EPUB 失败: novelId={details.Novel.Id}");
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemFailedFormat".GetLocalized(details.Novel.Title),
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
    public async Task<string?> ExportTxtAsync(
        NovelDetails details,
        IReadOnlyList<NovelChapter> chapters,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(details);
        if (chapters.Count == 0)
        {
            return null;
        }

        string tag = $"novel_txt_{details.Novel.Id}_{Guid.NewGuid():N}";
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        _activeTasks[tag] = linked;
        CancellationToken ct = linked.Token;

        string folderPath = GetNovelFolderPath(details.Novel.Title, details.Novel.Id);
        Directory.CreateDirectory(folderPath);
        string safeName = LocalDownloadStore.SanitizeFileName(details.Novel.Title, "novel");
        string fileName = $"{safeName}.txt";
        string txtPath = Path.Combine(folderPath, fileName);
        string tempPath = txtPath + ".tmp";

        try
        {
            List<(NovelChapter Chapter, NovelChapterDocument Doc)> resolved =
                await ResolveChaptersForExportAsync(details, chapters, tag, fileName, ct);
            if (resolved.Count == 0)
            {
                await _notificationService.RemoveNotificationAsync(tag);
                _notificationService.ShowSystemNotification(
                    title: "DownloadItemFailedFormat".GetLocalized(details.Novel.Title),
                    message: "NovelExportNoChaptersLoaded".GetLocalized()
                );
                return null;
            }

            StringBuilder sb = new(resolved.Count * 4096);
            sb.AppendLine(details.Novel.Title);
            if (!string.IsNullOrWhiteSpace(details.Novel.Author.Name))
            {
                sb.AppendLine($"作者：{details.Novel.Author.Name}");
            }

            if (!string.IsNullOrWhiteSpace(details.Novel.Description))
            {
                sb.AppendLine();
                sb.AppendLine(details.Novel.Description.Trim());
            }

            foreach ((_, NovelChapterDocument doc) in resolved)
            {
                sb.AppendLine();
                sb.AppendLine("========================================");
                sb.AppendLine(doc.Title);
                sb.AppendLine();
                foreach (NovelParagraph p in doc.Paragraphs)
                {
                    sb.AppendLine(p.Text);
                }

                if (!string.IsNullOrWhiteSpace(doc.AuthorNote))
                {
                    sb.AppendLine();
                    sb.AppendLine($"【作者说】{doc.AuthorNote}");
                }
            }

            await File.WriteAllTextAsync(tempPath, sb.ToString(), new UTF8Encoding(false), ct);
            File.Move(tempPath, txtPath, overwrite: true);

            await NotifyExportCompletedAsync(
                details.Novel.Title,
                tag,
                fileName,
                chapters,
                resolved,
                folderPath
            );
            OpenFolderIfConfigured(folderPath);
            return txtPath;
        }
        catch (OperationCanceledException)
        {
            TryDeleteFile(tempPath);
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "ExportItemCancelledFormat".GetLocalized(details.Novel.Title),
                message: "NovelExportCancelledFormat".GetLocalized(fileName)
            );
            return null;
        }
        catch (Exception ex)
        {
            TryDeleteFile(tempPath);
            _logger.ZLogError(ex, $"导出 TXT 失败: novelId={details.Novel.Id}");
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemFailedFormat".GetLocalized(details.Novel.Title),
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
    public async Task<NovelChapterContent?> TryLoadLocalChapterAsync(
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
            return JsonAotSerializer.Deserialize<NovelChapterContent>(json);
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"读取本地小说章节失败: {path}");
            return null;
        }
    }

    /// <inheritdoc/>
    public NovelDetails BuildLocalDetails(LocalLibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        Novel novel = new()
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

        List<NovelChapter> chapters =
        [
            .. entry
                .AvailableItems.OrderBy(e => e.ItemNumber)
                .Select(e => new NovelChapter
                {
                    Id = e.ItemId,
                    ChapterNumber = e.ItemNumber,
                    Title = e.Title,
                    VolumeName = e.VolumeName,
                }),
        ];

        return new NovelDetails { Novel = novel, Chapters = chapters };
    }

    private async Task<
        List<(NovelChapter Chapter, NovelChapterDocument Doc)>
    > ResolveChaptersForExportAsync(
        NovelDetails details,
        IReadOnlyList<NovelChapter> chapters,
        string tag,
        string fileName,
        CancellationToken ct
    )
    {
        string folderPath = GetNovelFolderPath(details.Novel.Title, details.Novel.Id);
        List<(NovelChapter Chapter, NovelChapterDocument Doc)> results = [with(chapters.Count)];
        Dictionary<string, NovelChapterContent> contentMap = [with(StringComparer.Ordinal)];
        List<NovelChapter> missing = [];
        int total = chapters.Count;

        _notificationService.UpdateProgressNotification(
            tag: tag,
            headerTitle: "NovelExportingItemFormat".GetLocalized(details.Novel.Title),
            progressBarTitle: fileName,
            status: "PreparingChapterDownloadFormat".GetLocalizedPlural(
                total,
                "PreparingChapterDownloadSingularFormat",
                total
            ),
            progress: 0.0,
            isCompleted: false,
            showCancelButton: true
        );

        foreach (NovelChapter ch in chapters)
        {
            string localPath = Path.Combine(folderPath, GetChapterRelativePath(ch.ChapterNumber));
            if (File.Exists(localPath))
            {
                try
                {
                    string json = await File.ReadAllTextAsync(localPath, Encoding.UTF8, ct);
                    NovelChapterContent? local = JsonAotSerializer.Deserialize<NovelChapterContent>(
                        json
                    );
                    if (local is not null && !string.IsNullOrWhiteSpace(local.Id))
                    {
                        contentMap[ch.Id] = local;
                        continue;
                    }
                }
                catch { }
            }

            NovelChapterContent? mem = _novelService.TryGetCachedChapterContent(
                details.Novel.Id,
                ch.Id
            );
            if (mem is not null)
            {
                contentMap[ch.Id] = mem;
                continue;
            }

            missing.Add(ch);
        }

        int ready = contentMap.Count;
        if (ready > 0 && missing.Count > 0)
        {
            ReportChapterExportProgress(tag, details.Novel.Title, fileName, ready, total);
        }

        List<NovelChapter> remaining = await FetchExportBatchesAsync(missing);
        for (int round = 1; round <= MaxRetryRounds && remaining.Count > 0; round++)
        {
            _notificationService.UpdateProgressNotification(
                tag: tag,
                headerTitle: "NovelExportingItemFormat".GetLocalized(details.Novel.Title),
                progressBarTitle: fileName,
                status: "RetryingFailedChaptersFormat".GetLocalized(round, remaining.Count),
                progress: (double)ready / total,
                isCompleted: false,
                showCancelButton: true
            );

            await Task.Delay(TimeSpan.FromSeconds(2 * round), ct);
            remaining = await FetchExportBatchesAsync(remaining);
        }

        async Task<List<NovelChapter>> FetchExportBatchesAsync(List<NovelChapter> targets)
        {
            List<NovelChapter> failed = [];
            for (int offset = 0; offset < targets.Count; offset += BatchSize)
            {
                ct.ThrowIfCancellationRequested();
                List<NovelChapter> batch = [.. targets.Skip(offset).Take(BatchSize)];
                Dictionary<string, NovelChapterContent> fetched = await FetchBatchSafelyAsync(
                    details.Novel.Id,
                    batch,
                    ct
                );
                foreach (NovelChapter ch in batch)
                {
                    if (fetched.TryGetValue(ch.Id, out NovelChapterContent? content))
                    {
                        contentMap[ch.Id] = content;
                        ready++;
                        ReportChapterExportProgress(
                            tag,
                            details.Novel.Title,
                            fileName,
                            ready,
                            total
                        );
                    }
                    else
                    {
                        failed.Add(ch);
                    }
                }

                if (offset + BatchSize < targets.Count)
                {
                    await Task.Delay(BatchInterval, ct);
                }
            }

            return failed;
        }

        foreach (NovelChapter ch in chapters)
        {
            if (contentMap.TryGetValue(ch.Id, out NovelChapterContent? content))
            {
                results.Add((ch, NovelContentParser.Parse(content, ch)));
            }
        }

        return results;
    }

    private void ReportChapterDownloadProgress(string tag, string title, int done, int total) =>
        _notificationService.UpdateProgressNotification(
            tag: tag,
            headerTitle: "DownloadingItemFormat".GetLocalized(title),
            progressBarTitle: title,
            status: "DownloadedChaptersProgressFormat".GetLocalizedPlural(
                total,
                "DownloadedChaptersProgressSingularFormat",
                done,
                total
            ),
            progress: total > 0 ? (double)done / total : 0.0,
            isCompleted: false,
            showCancelButton: true
        );

    private void ReportChapterExportProgress(
        string tag,
        string title,
        string fileName,
        int ready,
        int total
    ) =>
        _notificationService.UpdateProgressNotification(
            tag: tag,
            headerTitle: "NovelExportingItemFormat".GetLocalized(title),
            progressBarTitle: fileName,
            status: "DownloadedChaptersProgressFormat".GetLocalizedPlural(
                total,
                "DownloadedChaptersProgressSingularFormat",
                ready,
                total
            ),
            progress: total > 0 ? (double)ready / total : 0.0,
            isCompleted: false,
            showCancelButton: true
        );

    private async Task NotifyExportCompletedAsync(
        string bookTitle,
        string tag,
        string fileName,
        IReadOnlyList<NovelChapter> requested,
        IReadOnlyList<(NovelChapter Chapter, NovelChapterDocument Doc)> resolved,
        string folderPath
    )
    {
        await _notificationService.RemoveNotificationAsync(tag);
        if (resolved.Count >= requested.Count)
        {
            _notificationService.ShowSystemNotification(
                title: "ExportItemCompletedFormat".GetLocalized(bookTitle),
                message: "NovelFileExportedFormat".GetLocalized(fileName),
                folderPath: folderPath
            );
            return;
        }

        HashSet<string> okIds = [.. resolved.Select(r => r.Chapter.Id)];
        string missingNums = string.Join(
            "NumberListSeparator".GetLocalized(),
            requested
                .Where(c => !okIds.Contains(c.Id))
                .Select(c => c.ChapterNumber)
                .Distinct()
                .OrderBy(n => n)
        );
        _notificationService.ShowSystemNotification(
            title: "ExportItemCompletedFormat".GetLocalized(bookTitle),
            message: "NovelPartialChaptersExportedFormat".GetLocalized(
                fileName,
                resolved.Count,
                requested.Count,
                missingNums
            ),
            folderPath: folderPath
        );
    }

    private async Task<Dictionary<string, NovelChapterContent>> FetchBatchSafelyAsync(
        string novelId,
        List<NovelChapter> batch,
        CancellationToken ct
    )
    {
        Dictionary<string, NovelChapterContent> map = [with(StringComparer.Ordinal)];
        try
        {
            IReadOnlyList<NovelChapterContent> list =
                await _apiClient.GetBatchNovelChapterContentsAsync(novelId, batch, ct);
            foreach (NovelChapterContent item in list)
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
                $"批量拉取章节失败，回退逐章补拉: novelId={novelId}, count={batch.Count}"
            );
        }

        // 若服务端短窗口截断了少量章节，逐章兜底补齐
        if (map.Count < batch.Count)
        {
            foreach (NovelChapter ch in batch)
            {
                if (map.ContainsKey(ch.Id))
                {
                    continue;
                }

                try
                {
                    await Task.Delay(250, ct);
                    NovelChapterContent single = await _apiClient.GetNovelChapterContentAsync(
                        novelId,
                        ch.Id,
                        ct
                    );
                    map[ch.Id] = single;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.ZLogWarning(ex, $"补拉章节失败: novelId={novelId}, chapterId={ch.Id}");
                }
            }
        }

        return map;
    }

    private static async Task<string> SaveChapterJsonAsync(
        string folderPath,
        NovelDetails details,
        NovelChapter chapter,
        NovelChapterContent content,
        string? coverFileName,
        CancellationToken ct
    )
    {
        string relPath = GetChapterRelativePath(chapter.ChapterNumber);
        string fullPath = Path.Combine(folderPath, relPath);
        string? dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string json = JsonAotSerializer.Serialize(content);
        string tmp = fullPath + ".tmp";
        await File.WriteAllTextAsync(tmp, json, new UTF8Encoding(false), ct);
        File.Move(tmp, fullPath, overwrite: true);

        await LocalDownloadStore.UpsertItemAsync(
            folderPath,
            CreateWorkInfo(details),
            new LocalItemMetadata
            {
                ItemNumber = chapter.ChapterNumber,
                ItemId = chapter.Id,
                Title = chapter.Title,
                VolumeName = chapter.VolumeName,
                FileName = relPath,
            },
            coverFileName,
            ct
        );

        return relPath;
    }

    private async Task<string?> EnsureCoverSavedAsync(
        Novel novel,
        string folderPath,
        CancellationToken ct
    )
    {
        string coverPath = Path.Combine(folderPath, "cover.jpg");
        if (File.Exists(coverPath))
        {
            return "cover.jpg";
        }

        if (!Uri.TryCreate(novel.CoverUrl, UriKind.Absolute, out Uri? uri))
        {
            return null;
        }

        try
        {
            Directory.CreateDirectory(folderPath);
            byte[] bytes = await _httpClient.GetByteArrayAsync(uri, ct);
            if (bytes.Length == 0)
            {
                return null;
            }

            string tmp = coverPath + ".tmp";
            await File.WriteAllBytesAsync(tmp, bytes, ct);
            File.Move(tmp, coverPath, overwrite: true);
            return "cover.jpg";
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"下载小说封面失败: novelId={novel.Id}");
            return null;
        }
    }

    private static void WriteEpubArchive(
        string outputPath,
        Novel novel,
        List<(NovelChapter Chapter, NovelChapterDocument Doc)> chapters,
        byte[]? coverBytes
    )
    {
        using FileStream stream = new(
            outputPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None
        );
        using ZipArchive zip = new(stream, ZipArchiveMode.Create, leaveOpen: false);

        // 1. mimetype 必须为首个条目且不压缩
        ZipArchiveEntry mimeEntry = zip.CreateEntry("mimetype", CompressionLevel.NoCompression);
        using (Stream s = mimeEntry.Open())
        {
            byte[] mimeBytes = Encoding.ASCII.GetBytes("application/epub+zip");
            s.Write(mimeBytes, 0, mimeBytes.Length);
        }

        // 2. META-INF/container.xml
        WriteZipText(
            zip,
            "META-INF/container.xml",
            """
            <?xml version="1.0" encoding="UTF-8"?>
            <container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container">
              <rootfiles>
                <rootfile full-path="OEBPS/content.opf" media-type="application/oebps-package+xml"/>
              </rootfiles>
            </container>
            """
        );

        // 3. OEBPS/style.css
        WriteZipText(
            zip,
            "OEBPS/style.css",
            "body{line-height:1.8;margin:1em;}h1{font-size:1.4em;margin-bottom:1em;}p{text-indent:2em;margin:0.6em 0;}.author-speak{margin-top:1.5em;padding:0.8em;border-top:1px solid #ccc;font-size:0.9em;}"
        );

        bool hasCover = coverBytes is { Length: > 0 };
        if (hasCover)
        {
            ZipArchiveEntry coverEntry = zip.CreateEntry(
                "OEBPS/cover.jpg",
                CompressionLevel.NoCompression
            );
            using Stream cs = coverEntry.Open();
            cs.Write(coverBytes!, 0, coverBytes!.Length);
        }

        // 4. 章节 XHTML
        StringBuilder manifestItems = new();
        StringBuilder spineItems = new();
        StringBuilder navItems = new();
        StringBuilder ncxPoints = new();

        manifestItems.AppendLine(
            "    <item id=\"style\" href=\"style.css\" media-type=\"text/css\"/>"
        );
        manifestItems.AppendLine(
            "    <item id=\"nav\" href=\"nav.xhtml\" media-type=\"application/xhtml+xml\" properties=\"nav\"/>"
        );
        manifestItems.AppendLine(
            "    <item id=\"ncx\" href=\"toc.ncx\" media-type=\"application/x-dtbncx+xml\"/>"
        );
        if (hasCover)
        {
            manifestItems.AppendLine(
                "    <item id=\"cover-img\" href=\"cover.jpg\" media-type=\"image/jpeg\" properties=\"cover-image\"/>"
            );
        }

        for (int i = 0; i < chapters.Count; i++)
        {
            (_, NovelChapterDocument doc) = chapters[i];
            string fileId = $"ch{i + 1:D4}";
            string fileName = $"{fileId}.xhtml";
            string escapedTitle = EscapeXml(doc.Title);

            StringBuilder body = new(4096);
            body.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            body.AppendLine(
                "<!DOCTYPE html><html xmlns=\"http://www.w3.org/1999/xhtml\" xml:lang=\"zh-CN\"><head>"
            );
            body.AppendLine($"<meta charset=\"UTF-8\"/><title>{escapedTitle}</title>");
            body.AppendLine("<link rel=\"stylesheet\" type=\"text/css\" href=\"style.css\"/>");
            body.AppendLine($"</head><body><h1>{escapedTitle}</h1>");
            foreach (NovelParagraph p in doc.Paragraphs)
            {
                string tag = p.Kind == NovelParagraphKind.Heading ? "h2" : "p";
                body.AppendLine($"<{tag}>{EscapeXml(p.Text)}</{tag}>");
            }

            if (!string.IsNullOrWhiteSpace(doc.AuthorNote))
            {
                body.AppendLine(
                    $"<div class=\"author-speak\"><strong>作者说</strong><p>{EscapeXml(doc.AuthorNote)}</p></div>"
                );
            }

            body.AppendLine("</body></html>");
            WriteZipText(zip, $"OEBPS/{fileName}", body.ToString());

            manifestItems.AppendLine(
                $"    <item id=\"{fileId}\" href=\"{fileName}\" media-type=\"application/xhtml+xml\"/>"
            );
            spineItems.AppendLine($"    <itemref idref=\"{fileId}\"/>");
            navItems.AppendLine($"      <li><a href=\"{fileName}\">{escapedTitle}</a></li>");
            ncxPoints.AppendLine(
                $"    <navPoint id=\"np-{i + 1}\" playOrder=\"{i + 1}\"><navLabel><text>{escapedTitle}</text></navLabel><content src=\"{fileName}\"/></navPoint>"
            );
        }

        string bookId = EscapeXml(
            string.IsNullOrWhiteSpace(novel.Id) ? Guid.NewGuid().ToString("N") : novel.Id
        );
        string bookTitle = EscapeXml(novel.Title);
        string author = EscapeXml(novel.Author.Name);
        string description = EscapeXml(novel.Description);

        // 5. nav.xhtml
        WriteZipText(
            zip,
            "OEBPS/nav.xhtml",
            $$"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE html>
            <html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops" xml:lang="zh-CN">
            <head><meta charset="UTF-8"/><title>{{bookTitle}}</title></head>
            <body>
              <nav epub:type="toc" id="toc">
                <h1>目录</h1>
                <ol>
            {{navItems}}
                </ol>
              </nav>
            </body>
            </html>
            """
        );

        // 6. toc.ncx
        WriteZipText(
            zip,
            "OEBPS/toc.ncx",
            $$"""
            <?xml version="1.0" encoding="UTF-8"?>
            <ncx xmlns="http://www.daisy.org/z3986/2005/ncx/" version="2005-1">
              <head><meta name="dtb:uid" content="{{bookId}}"/></head>
              <docTitle><text>{{bookTitle}}</text></docTitle>
              <navMap>
            {{ncxPoints}}
              </navMap>
            </ncx>
            """
        );

        // 7. content.opf
        string coverMeta = hasCover
            ? "\n    <meta name=\"cover\" content=\"cover-img\"/>"
            : string.Empty;
        string modified = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
        WriteZipText(
            zip,
            "OEBPS/content.opf",
            $$"""
            <?xml version="1.0" encoding="UTF-8"?>
            <package xmlns="http://www.idpf.org/2007/opf" version="3.0" unique-identifier="uid">
              <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
                <dc:identifier id="uid">{{bookId}}</dc:identifier>
                <dc:title>{{bookTitle}}</dc:title>
                <dc:language>zh-CN</dc:language>
                <dc:creator>{{author}}</dc:creator>
                <dc:description>{{description}}</dc:description>
                <meta property="dcterms:modified">{{modified}}</meta>{{coverMeta}}
              </metadata>
              <manifest>
            {{manifestItems}}
              </manifest>
              <spine toc="ncx">
            {{spineItems}}
              </spine>
            </package>
            """
        );
    }

    private static void WriteZipText(ZipArchive zip, string entryName, string content)
    {
        ZipArchiveEntry entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        using Stream stream = entry.Open();
        using StreamWriter writer = new(stream, new UTF8Encoding(false));
        writer.Write(content);
    }

    private static string EscapeXml(string? value) =>
        SecurityElement.Escape(value ?? string.Empty) ?? string.Empty;

    private static string GetChapterRelativePath(int chapterNumber) =>
        $"chapters/{LocalDownloadStore.FormatItemStem(chapterNumber)}.json";

    private static DownloadWorkInfo CreateWorkInfo(NovelDetails details) =>
        new(
            MediaType: MediaType.Novel,
            MediaId: details.Novel.Id,
            Title: details.Novel.Title,
            Author: details.Novel.Author.Name,
            Description: details.Novel.Description,
            CoverUri: Uri.TryCreate(details.Novel.CoverUrl, UriKind.Absolute, out Uri? uri)
                ? uri
                : null,
            TotalItemCount: details.Chapters.Count > 0
                ? details.Chapters.Count
                : details.Novel.ChapterCount
        );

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
        catch { }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch { }
    }

    private void OnCancelDownloadRequested(object? sender, string tag)
    {
        if (_activeTasks.TryRemove(tag, out CancellationTokenSource? cts))
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException) { }
            catch (AggregateException) { }
        }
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
