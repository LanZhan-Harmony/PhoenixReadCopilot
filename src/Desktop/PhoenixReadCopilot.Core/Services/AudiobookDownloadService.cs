using System.Collections.Concurrent;
using System.Diagnostics;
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
/// 有声听书离线下载实现（按音色分目录 chapters/{toneId}/001.m4a + 001.json，就地 CENC 解密）.
/// </summary>
public sealed class AudiobookDownloadService : IAudiobookDownloadService, IDisposable
{
    private const int MaxRetryRounds = 2;
    private static readonly TimeSpan ChapterInterval = TimeSpan.FromMilliseconds(300);

    private readonly IAudiobookService _audiobookService;
    private readonly INovelService _novelService;
    private readonly ISettingsService _settingsService;
    private readonly IPathService _pathService;
    private readonly INotificationService _notificationService;
    private readonly HttpClient _httpClient;
    private readonly ILogger<AudiobookDownloadService> _logger;
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _activeTasks = new();

    public AudiobookDownloadService(
        IAudiobookService audiobookService,
        INovelService novelService,
        ISettingsService settingsService,
        IPathService pathService,
        INotificationService notificationService,
        IHttpClientFactory httpClientFactory,
        ILogger<AudiobookDownloadService> logger
    )
    {
        _audiobookService = audiobookService;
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
    public string GetAudiobookFolderPath(string title, string audiobookId) =>
        LocalDownloadStore.ResolveWorkFolder(
            DownloadFolderPath,
            MediaType.Audiobook,
            title,
            audiobookId
        );

    /// <inheritdoc/>
    public async Task<string?> DownloadSingleChapterAsync(
        AudiobookDetails details,
        AudiobookChapter chapter,
        string playbackBookId,
        int toneId,
        string toneTitle,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(chapter);

        string tag = $"audio_ch_{details.Audiobook.Id}_{toneId}_{chapter.Id}_{Guid.NewGuid():N}";
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        _activeTasks[tag] = linked;
        CancellationToken ct = linked.Token;

        string displayTitle = NovelContentParser.FormatChapterDisplayTitle(
            chapter.ChapterNumber,
            chapter.Title
        );
        string folderPath = GetAudiobookFolderPath(details.Audiobook.Title, details.Audiobook.Id);

        _notificationService.UpdateProgressNotification(
            tag: tag,
            headerTitle: "DownloadingItemFormat".GetLocalized(details.Audiobook.Title),
            progressBarTitle: displayTitle,
            status: "AudiobookFetchingChapterMedia".GetLocalized(),
            progress: 0.0,
            isCompleted: false,
            showCancelButton: true
        );

        try
        {
            string? coverFile = await EnsureCoverSavedAsync(details.Audiobook, folderPath, ct);
            string relPath = await LocalDownloadStore.ExecuteWithRetryAsync(
                token =>
                    DownloadAndDecryptChapterCoreAsync(
                        details,
                        chapter,
                        playbackBookId,
                        toneId,
                        toneTitle,
                        folderPath,
                        coverFile,
                        onByteProgress: p =>
                        {
                            _notificationService.UpdateProgressNotification(
                                tag: tag,
                                headerTitle: "DownloadingItemFormat".GetLocalized(
                                    details.Audiobook.Title
                                ),
                                progressBarTitle: displayTitle,
                                status: "AudiobookDownloadingSingleProgressFormat".GetLocalized(
                                    $"{(int)Math.Clamp(p * 100d, 0d, 100d)}%"
                                ),
                                progress: Math.Clamp(p, 0d, 1d),
                                isCompleted: false,
                                showCancelButton: true
                            );
                        },
                        token
                    ),
                ct
            );

            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemCompletedFormat".GetLocalized(details.Audiobook.Title),
                message: "AudiobookSingleChapterDownloadedFormat".GetLocalized(displayTitle),
                folderPath: folderPath
            );
            OpenFolderIfConfigured(folderPath);
            return Path.Combine(folderPath, relPath);
        }
        catch (OperationCanceledException)
        {
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemCancelledFormat".GetLocalized(details.Audiobook.Title),
                message: "SingleChapterCancelledFormat".GetLocalized(displayTitle)
            );
            return null;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(
                ex,
                $"下载有声章节失败: audiobookId={details.Audiobook.Id}, chapterId={chapter.Id}, toneId={toneId}"
            );
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemFailedFormat".GetLocalized(details.Audiobook.Title),
                message: "AudiobookSingleChapterDownloadFailedFormat".GetLocalized(displayTitle)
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
        AudiobookDetails details,
        IReadOnlyList<AudiobookChapter> chapters,
        string playbackBookId,
        int toneId,
        string toneTitle,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(chapters);
        if (chapters.Count == 0)
        {
            return;
        }

        string tag = $"audio_batch_{details.Audiobook.Id}_{toneId}_{Guid.NewGuid():N}";
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        _activeTasks[tag] = linked;
        CancellationToken ct = linked.Token;

        string folderPath = GetAudiobookFolderPath(details.Audiobook.Title, details.Audiobook.Id);
        int total = chapters.Count;
        int completed = 0;

        _notificationService.UpdateProgressNotification(
            tag: tag,
            headerTitle: "DownloadingItemFormat".GetLocalized(details.Audiobook.Title),
            progressBarTitle: details.Audiobook.Title,
            status: "DownloadedChaptersProgressFormat".GetLocalizedPlural(
                total,
                "DownloadedChaptersProgressSingularFormat",
                0,
                total
            ),
            progress: 0.0,
            isCompleted: false,
            showCancelButton: true
        );

        try
        {
            string? coverFile = await EnsureCoverSavedAsync(details.Audiobook, folderPath, ct);
            List<AudiobookChapter> pending = [.. chapters];

            for (int round = 0; round <= MaxRetryRounds && pending.Count > 0; round++)
            {
                if (round > 0)
                {
                    TimeSpan delay = TimeSpan.FromSeconds(round * 2);
                    await Task.Delay(delay, ct);
                }

                List<AudiobookChapter> nextRound = [];
                foreach (AudiobookChapter chapter in pending)
                {
                    ct.ThrowIfCancellationRequested();
                    string relAudio = BuildRelativeAudioPath(toneId, chapter.ChapterNumber);
                    string absAudio = Path.Combine(folderPath, relAudio);
                    string absManifest = Path.Combine(
                        folderPath,
                        BuildRelativeManifestPath(toneId, chapter.ChapterNumber)
                    );

                    if (File.Exists(absAudio) && File.Exists(absManifest))
                    {
                        completed++;
                        UpdateBatchProgress(tag, details.Audiobook.Title, completed, total);
                        continue;
                    }

                    try
                    {
                        await DownloadAndDecryptChapterCoreAsync(
                            details,
                            chapter,
                            playbackBookId,
                            toneId,
                            toneTitle,
                            folderPath,
                            coverFile,
                            onByteProgress: null,
                            ct
                        );
                        completed++;
                        UpdateBatchProgress(tag, details.Audiobook.Title, completed, total);
                        if (ChapterInterval > TimeSpan.Zero)
                        {
                            await Task.Delay(ChapterInterval, ct);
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
                            $"批量下载有声章节第 {round + 1} 轮失败: chapter={chapter.ChapterNumber}, id={chapter.Id}"
                        );
                        nextRound.Add(chapter);
                    }
                }

                pending = nextRound;
            }

            await _notificationService.RemoveNotificationAsync(tag);
            if (pending.Count == 0)
            {
                _notificationService.ShowSystemNotification(
                    title: "DownloadItemCompletedFormat".GetLocalized(details.Audiobook.Title),
                    message: "AudiobookBatchDownloadCompletedFormat".GetLocalizedPlural(
                        completed,
                        "AudiobookBatchDownloadCompletedSingularFormat",
                        completed
                    ),
                    folderPath: folderPath
                );
                OpenFolderIfConfigured(folderPath);
            }
            else
            {
                _notificationService.ShowSystemNotification(
                    title: "DownloadItemFailedFormat".GetLocalized(details.Audiobook.Title),
                    message: "AudiobookBatchDownloadPartialFailedFormat".GetLocalized(
                        completed,
                        pending.Count
                    ),
                    folderPath: folderPath
                );
            }
        }
        catch (OperationCanceledException)
        {
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemCancelledFormat".GetLocalized(details.Audiobook.Title),
                message: "AudiobookBatchDownloadCancelledFormat".GetLocalizedPlural(
                    total,
                    "AudiobookBatchDownloadCancelledSingularFormat",
                    completed,
                    total
                )
            );
        }
        catch (Exception ex)
        {
            _logger.ZLogError(
                ex,
                $"批量下载有声书失败: audiobookId={details.Audiobook.Id}, toneId={toneId}"
            );
            await _notificationService.RemoveNotificationAsync(tag);
            _notificationService.ShowSystemNotification(
                title: "DownloadItemFailedFormat".GetLocalized(details.Audiobook.Title),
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
        AudiobookDetails details,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(details);
        string folderPath = GetAudiobookFolderPath(details.Audiobook.Title, details.Audiobook.Id);
        string? coverFile = await EnsureCoverSavedAsync(
            details.Audiobook,
            folderPath,
            cancellationToken
        );
        if (string.IsNullOrWhiteSpace(coverFile))
        {
            return null;
        }

        string fullPath = Path.Combine(folderPath, coverFile);
        _notificationService.ShowSystemNotification(
            title: "DownloadItemCompletedFormat".GetLocalized(details.Audiobook.Title),
            message: "AudiobookCoverDownloaded".GetLocalized(),
            folderPath: folderPath
        );
        OpenFolderIfConfigured(folderPath);
        return fullPath;
    }

    /// <inheritdoc/>
    public async Task<AudiobookChapterLocalManifest?> TryLoadLocalChapterManifestAsync(
        LocalLibraryEntry entry,
        int toneId,
        string chapterId,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(entry);
        LocalItemMetadata? ep = entry.AvailableItems.FirstOrDefault(e =>
            (e.ToneId == toneId || toneId < 0)
            && string.Equals(e.ItemId, chapterId, StringComparison.Ordinal)
        );
        if (ep is null || string.IsNullOrWhiteSpace(ep.FileName))
        {
            return null;
        }

        string manifestRel = Path.ChangeExtension(ep.FileName, ".json");
        string manifestAbs = Path.Combine(entry.FolderPath, manifestRel);
        if (!File.Exists(manifestAbs))
        {
            return null;
        }

        try
        {
            string json = await File.ReadAllTextAsync(manifestAbs, cancellationToken)
                .ConfigureAwait(false);
            return JsonAotSerializer.Deserialize<AudiobookChapterLocalManifest>(json);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"读取本地有声章节清单失败: {manifestAbs}");
            return null;
        }
    }

    /// <inheritdoc/>
    public string ResolveLocalAudioPath(LocalLibraryEntry entry, string relativeFileName)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Path.Combine(entry.FolderPath, relativeFileName);
    }

    /// <inheritdoc/>
    public IReadOnlyList<int> GetDownloadedToneIds(LocalLibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return
        [
            .. entry.AvailableItems.Select(e => e.ToneId >= 0 ? e.ToneId : 0).Distinct().Order(),
        ];
    }

    /// <inheritdoc/>
    public AudiobookDetails BuildLocalDetails(LocalLibraryEntry entry, int? toneId = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        List<LocalItemMetadata> filtered = toneId is { } tid
            ? [.. entry.AvailableItems.Where(e => (e.ToneId >= 0 ? e.ToneId : 0) == tid)]
            : [.. entry.AvailableItems];

        if (filtered.Count == 0)
        {
            filtered = [.. entry.AvailableItems];
        }

        // 若未指定 toneId 且包含多个音色，默认取首个音色对应的章节去重列表
        if (toneId is null)
        {
            int firstTone = filtered.Count > 0 && filtered[0].ToneId >= 0 ? filtered[0].ToneId : 0;
            filtered = [.. filtered.Where(e => (e.ToneId >= 0 ? e.ToneId : 0) == firstTone)];
        }

        List<AudiobookChapter> chapters = [with(filtered.Count)];
        foreach (LocalItemMetadata ep in filtered.OrderBy(e => e.ItemNumber))
        {
            chapters.Add(
                new AudiobookChapter
                {
                    Id = ep.ItemId,
                    Title = ep.Title,
                    VolumeName = ep.VolumeName,
                    ChapterNumber = ep.ItemNumber,
                }
            );
        }

        Audiobook audiobook = new()
        {
            Id = entry.Metadata.MediaId,
            Title = entry.Metadata.Title,
            Description = entry.Metadata.Description,
            CoverUrl = entry.CoverPath ?? string.Empty,
            Author = new User { Name = entry.Metadata.Author },
            ChapterCount =
                entry.Metadata.TotalItemCount > 0 ? entry.Metadata.TotalItemCount : chapters.Count,
        };

        return new AudiobookDetails { Audiobook = audiobook, Chapters = chapters };
    }

    private async Task<string> DownloadAndDecryptChapterCoreAsync(
        AudiobookDetails details,
        AudiobookChapter chapter,
        string playbackBookId,
        int toneId,
        string toneTitle,
        string folderPath,
        string? coverFile,
        Action<double>? onByteProgress,
        CancellationToken ct
    )
    {
        AudiobookMedia media = await _audiobookService.ResolveMediaAsync(
            playbackBookId,
            chapter.Id,
            toneId,
            ct
        );

        string url = !string.IsNullOrWhiteSpace(media.Url) ? media.Url : media.BackupUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            throw new InvalidOperationException("服务端未返回有效音频地址.");
        }

        string relAudio = BuildRelativeAudioPath(toneId, chapter.ChapterNumber);
        string absAudio = Path.Combine(folderPath, relAudio);
        string relManifest = BuildRelativeManifestPath(toneId, chapter.ChapterNumber);
        string absManifest = Path.Combine(folderPath, relManifest);
        string tmpAudio = absAudio + ".tmp";
        string tmpManifest = absManifest + ".tmp";

        string? audioDir = Path.GetDirectoryName(absAudio);
        if (!string.IsNullOrEmpty(audioDir))
        {
            Directory.CreateDirectory(audioDir);
        }

        try
        {
            using HttpResponseMessage response = await _httpClient.GetAsync(
                url,
                HttpCompletionOption.ResponseHeadersRead,
                ct
            );
            response.EnsureSuccessStatusCode();

            long totalBytes = response.Content.Headers.ContentLength ?? media.Size;
            await using (
                FileStream fs = new(
                    tmpAudio,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 65536,
                    useAsync: true
                )
            )
            await using (Stream netStream = await response.Content.ReadAsStreamAsync(ct))
            {
                byte[] buffer = new byte[65536];
                long written = 0;
                int lastReportedPercent = -1;
                while (true)
                {
                    int read = await netStream.ReadAsync(buffer, ct);
                    if (read <= 0)
                    {
                        break;
                    }

                    await fs.WriteAsync(buffer.AsMemory(0, read), ct);
                    written += read;
                    if (onByteProgress is not null && totalBytes > 0 && !ct.IsCancellationRequested)
                    {
                        int pct = (int)(written * 100L / totalBytes);
                        if (pct != lastReportedPercent)
                        {
                            lastReportedPercent = pct;
                            onByteProgress((double)written / totalBytes);
                        }
                    }
                }
            }

            if (media.IsEncrypted && !string.IsNullOrWhiteSpace(media.DecryptionKey))
            {
                byte[] key = Convert.FromHexString(media.DecryptionKey);
                await Task.Run(() => Mp4CencDecryptor.DecryptFile(tmpAudio, tmpAudio, key, ct), ct);
            }

            File.Move(tmpAudio, absAudio, overwrite: true);

            // 若存在时间轴，一并缓存字幕与章节正文快照以便离线同步高亮
            IReadOnlyList<AudiobookTimepoint> timepoints =
                await _audiobookService.GetTimepointsAsync(playbackBookId, chapter.Id, toneId, ct);
            NovelChapterContent? chapterContent = null;
            if (timepoints.Count > 0)
            {
                try
                {
                    chapterContent = await _novelService.GetChapterContentAsync(
                        playbackBookId,
                        chapter.Id,
                        ct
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
                        $"离线缓存有声章节正文失败（保留音频）: bookId={playbackBookId}, chapterId={chapter.Id}"
                    );
                }
            }

            AudiobookChapterLocalManifest manifest = new()
            {
                AudiobookId = details.Audiobook.Id,
                SourceNovelId = details.Audiobook.SourceNovelId,
                PlaybackBookId = playbackBookId,
                ChapterId = chapter.Id,
                ChapterNumber = chapter.ChapterNumber,
                Title = chapter.Title,
                VolumeName = chapter.VolumeName,
                ToneId = toneId,
                ToneTitle = toneTitle,
                AudioFileName = Path.GetFileName(absAudio),
                DurationMs = (long)media.Duration.TotalMilliseconds,
                PublishedAtUnixSeconds = chapter.PublishedAtUnixSeconds,
                Timepoints = [.. timepoints],
                ChapterContent = chapterContent,
            };

            string manifestJson = JsonAotSerializer.Serialize(manifest);
            await File.WriteAllTextAsync(tmpManifest, manifestJson, ct);
            File.Move(tmpManifest, absManifest, overwrite: true);

            DownloadWorkInfo workInfo = new(
                MediaType.Audiobook,
                details.Audiobook.Id,
                details.Audiobook.Title,
                details.Audiobook.Author.Name,
                details.Audiobook.Description,
                UriHelper.TryCreateAbsolute(details.Audiobook.CoverUrl),
                details.Audiobook.ChapterCount > 0
                    ? details.Audiobook.ChapterCount
                    : details.Chapters.Count
            );
            LocalItemMetadata epMeta = new()
            {
                ItemNumber = chapter.ChapterNumber,
                ItemId = chapter.Id,
                Title = chapter.Title,
                VolumeName = chapter.VolumeName,
                ToneId = toneId,
                ToneTitle = toneTitle,
                FileName = relAudio.Replace('\\', '/'),
                Quality = media.Quality,
                DurationMs = (long)media.Duration.TotalMilliseconds,
            };
            await LocalDownloadStore.UpsertItemAsync(folderPath, workInfo, epMeta, coverFile, ct);
            return relAudio;
        }
        catch
        {
            TryDeleteFile(tmpAudio);
            TryDeleteFile(tmpManifest);
            throw;
        }
    }

    private void UpdateBatchProgress(string tag, string title, int completed, int total)
    {
        double progress = total > 0 ? Math.Clamp((double)completed / total, 0d, 1d) : 0d;
        _notificationService.UpdateProgressNotification(
            tag: tag,
            headerTitle: "DownloadingItemFormat".GetLocalized(title),
            progressBarTitle: title,
            status: "DownloadedChaptersProgressFormat".GetLocalizedPlural(
                total,
                "DownloadedChaptersProgressSingularFormat",
                completed,
                total
            ),
            progress: progress,
            isCompleted: false,
            showCancelButton: true
        );
    }

    private async Task<string?> EnsureCoverSavedAsync(
        Audiobook audiobook,
        string folderPath,
        CancellationToken ct
    )
    {
        Directory.CreateDirectory(folderPath);
        string coverPath = Path.Combine(folderPath, "cover.jpg");
        if (File.Exists(coverPath))
        {
            return "cover.jpg";
        }

        if (string.IsNullOrWhiteSpace(audiobook.CoverUrl))
        {
            return null;
        }

        try
        {
            byte[] bytes = await _httpClient.GetByteArrayAsync(audiobook.CoverUrl, ct);
            if (bytes.Length == 0)
            {
                return null;
            }

            await File.WriteAllBytesAsync(coverPath, bytes, ct);
            return "cover.jpg";
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"下载有声书封面失败: {audiobook.Id}");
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
                new ProcessStartInfo("explorer.exe", $"\"{folderPath}\"") { UseShellExecute = true }
            );
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"打开下载目录失败: {folderPath}");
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

    private static string BuildRelativeAudioPath(int toneId, int chapterNumber) =>
        Path.Combine(
            "chapters",
            toneId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            $"{Math.Max(1, chapterNumber):D3}.m4a"
        );

    private static string BuildRelativeManifestPath(int toneId, int chapterNumber) =>
        Path.Combine(
            "chapters",
            toneId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            $"{Math.Max(1, chapterNumber):D3}.json"
        );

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

    public void Dispose()
    {
        _notificationService.CancelDownloadRequested -= OnCancelDownloadRequested;
    }
}
