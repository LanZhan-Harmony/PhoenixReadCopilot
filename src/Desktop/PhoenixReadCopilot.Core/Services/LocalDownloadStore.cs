using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using PhoenixReadCopilot.Core.Compatibility;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Download;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 本地下载目录、元数据 (metadata.json) 与 M3U8 播放列表存储辅助类.
/// </summary>
internal static class LocalDownloadStore
{
    private const string MetadataFileName = "metadata.json";
    private const string PlaylistFileName = "playlist.m3u8";
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> FolderLocks = new(
        StringComparer.OrdinalIgnoreCase
    );

    /// <summary>
    /// 通用异步重试辅助（最多重试 <paramref name="maxRetries"/> 次，线性退避，不吞取消异常）.
    /// </summary>
    public static async Task<T> ExecuteWithRetryAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken,
        int maxRetries = 2
    )
    {
        for (int attempt = 0; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return await action(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch when (attempt < maxRetries)
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt + 1), cancellationToken)
                    .ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// 通用异步重试辅助（无返回值版本）.
    /// </summary>
    public static async Task ExecuteWithRetryAsync(
        Func<CancellationToken, Task> action,
        CancellationToken cancellationToken,
        int maxRetries = 2
    )
    {
        await ExecuteWithRetryAsync<object?>(
                async token =>
                {
                    await action(token).ConfigureAwait(false);
                    return null;
                },
                cancellationToken,
                maxRetries
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// 获取媒体类型对应的英文分类目录名.
    /// </summary>
    public static string GetCategoryFolderName(MediaType mediaType) =>
        mediaType switch
        {
            MediaType.Drama => "Drama",
            MediaType.VideoAlbum => "VideoAlbum",
            MediaType.ShortVideo => "ShortVideo",
            MediaType.Post => "Post",
            MediaType.Novel => "Novel",
            MediaType.Comic => "Comic",
            MediaType.Audiobook => "Audiobook",
            _ => "Other",
        };

    /// <summary>
    /// 计算作品保存目录路径（不主动创建目录）.
    /// </summary>
    public static string ResolveWorkFolder(
        string rootFolder,
        MediaType mediaType,
        string title,
        string mediaId
    )
    {
        string categoryDir = Path.Combine(rootFolder, GetCategoryFolderName(mediaType));
        string safeTitle = SanitizeFileName(title, GetDefaultTitle(mediaType));
        string candidate = Path.Combine(categoryDir, safeTitle);

        if (Directory.Exists(candidate))
        {
            string metaPath = Path.Combine(candidate, MetadataFileName);
            if (File.Exists(metaPath))
            {
                try
                {
                    string json = File.ReadAllText(metaPath, Encoding.UTF8);
                    LocalMediaMetadata? existing =
                        JsonAotSerializer.Deserialize<LocalMediaMetadata>(json);
                    if (
                        existing is not null
                        && !string.IsNullOrEmpty(existing.MediaId)
                        && !string.Equals(existing.MediaId, mediaId, StringComparison.Ordinal)
                    )
                    {
                        string safeId = SanitizeFileName(mediaId, "id");
                        return Path.Combine(categoryDir, $"{safeTitle}_{safeId}");
                    }
                }
                catch { }
            }
        }

        return candidate;
    }

    /// <summary>
    /// 格式化固定宽度分集文件名（不含扩展名），保证资源管理器自然排序.
    /// </summary>
    public static string FormatItemStem(int index) => index > 0 ? index.ToString("D3") : "001";

    /// <summary>
    /// 线程安全地增量更新作品 metadata.json 与（针对短剧/合集）playlist.m3u8.
    /// </summary>
    public static async Task UpsertItemAsync(
        string folderPath,
        DownloadWorkInfo work,
        LocalItemMetadata? episode,
        string? coverFileName = null,
        CancellationToken cancellationToken = default
    )
    {
        SemaphoreSlim gate = FolderLocks.GetOrAdd(folderPath, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(folderPath);
            string metaPath = Path.Combine(folderPath, MetadataFileName);
            LocalMediaMetadata metadata = await ReadMetadataCoreAsync(metaPath, cancellationToken)
                .ConfigureAwait(false)
                ?? new LocalMediaMetadata
                {
                    MediaType = work.MediaType,
                    MediaId = work.MediaId,
                    Title = work.Title,
                };

            metadata.MediaType = work.MediaType;
            metadata.MediaId = work.MediaId;
            if (!string.IsNullOrWhiteSpace(work.Title))
            {
                metadata.Title = work.Title;
            }
            if (!string.IsNullOrWhiteSpace(work.Author))
            {
                metadata.Author = work.Author;
            }
            if (!string.IsNullOrWhiteSpace(work.Description))
            {
                metadata.Description = work.Description;
            }
            if (work.TotalItemCount > 0)
            {
                metadata.TotalItemCount = work.TotalItemCount;
            }
            if (!string.IsNullOrWhiteSpace(coverFileName))
            {
                metadata.CoverFileName = coverFileName;
            }
            metadata.UpdatedAt = DateTimeOffset.UtcNow;

            if (episode is not null)
            {
                LocalItemMetadata? existingEp = metadata.Items.FirstOrDefault(e =>
                    work.MediaType == MediaType.Audiobook
                        ? e.ToneId == episode.ToneId
                            && (
                                e.ItemNumber == episode.ItemNumber
                                || (
                                    !string.IsNullOrEmpty(episode.ItemId)
                                    && string.Equals(
                                        e.ItemId,
                                        episode.ItemId,
                                        StringComparison.Ordinal
                                    )
                                )
                            )
                        : e.ItemNumber == episode.ItemNumber
                            || (
                                !string.IsNullOrEmpty(episode.ItemId)
                                && string.Equals(e.ItemId, episode.ItemId, StringComparison.Ordinal)
                            )
                );

                if (existingEp is null)
                {
                    metadata.Items.Add(episode);
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(episode.ItemId))
                    {
                        existingEp.ItemId = episode.ItemId;
                    }
                    if (!string.IsNullOrWhiteSpace(episode.Title))
                    {
                        existingEp.Title = episode.Title;
                    }
                    if (!string.IsNullOrWhiteSpace(episode.VolumeName))
                    {
                        existingEp.VolumeName = episode.VolumeName;
                    }
                    if (episode.ToneId >= 0)
                    {
                        existingEp.ToneId = episode.ToneId;
                    }
                    if (!string.IsNullOrWhiteSpace(episode.ToneTitle))
                    {
                        existingEp.ToneTitle = episode.ToneTitle;
                    }
                    if (!string.IsNullOrWhiteSpace(episode.FileName))
                    {
                        existingEp.FileName = episode.FileName;
                    }
                    if (!string.IsNullOrWhiteSpace(episode.DanmakuFileName))
                    {
                        existingEp.DanmakuFileName = episode.DanmakuFileName;
                    }
                    if (episode.Quality > 0)
                    {
                        existingEp.Quality = episode.Quality;
                    }
                    if (episode.DurationMs > 0)
                    {
                        existingEp.DurationMs = episode.DurationMs;
                    }
                }

                metadata.Items.Sort((a, b) => a.ItemNumber.CompareTo(b.ItemNumber));
            }

            string json = JsonAotSerializer.Serialize(metadata);
            await WriteAtomicTextAsync(metaPath, json, cancellationToken).ConfigureAwait(false);

            if (work.MediaType is MediaType.Drama or MediaType.VideoAlbum)
            {
                await WriteM3u8PlaylistCoreAsync(folderPath, metadata, cancellationToken)
                    .ConfigureAwait(false);
            }
            else if (work.MediaType == MediaType.Audiobook)
            {
                await WriteAudiobookTonePlaylistsCoreAsync(
                        folderPath,
                        metadata,
                        episode?.ToneId,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// 保存图文帖子离线元数据 (metadata.json).
    /// </summary>
    public static async Task SavePostMetadataAsync(
        string folderPath,
        DownloadWorkInfo work,
        IReadOnlyList<LocalItemMetadata> imageItems,
        string? coverFileName,
        CancellationToken cancellationToken = default
    )
    {
        SemaphoreSlim gate = FolderLocks.GetOrAdd(folderPath, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(folderPath);
            string metaPath = Path.Combine(folderPath, MetadataFileName);
            LocalMediaMetadata metadata = new()
            {
                MediaType = MediaType.Post,
                MediaId = work.MediaId,
                Title = work.Title,
                Author = work.Author,
                Description = work.Description,
                CoverFileName = coverFileName ?? string.Empty,
                TotalItemCount = imageItems.Count,
                UpdatedAt = DateTimeOffset.UtcNow,
                Items = [.. imageItems],
            };

            string json = JsonAotSerializer.Serialize(metadata);
            await WriteAtomicTextAsync(metaPath, json, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// 扫描指定媒体类型的本地已下载作品列表.
    /// </summary>
    public static async Task<IReadOnlyList<LocalLibraryEntry>> ScanEntriesAsync(
        string rootFolder,
        MediaType mediaType,
        CancellationToken cancellationToken = default
    )
    {
        string categoryDir = Path.Combine(rootFolder, GetCategoryFolderName(mediaType));
        if (!Directory.Exists(categoryDir))
        {
            return [];
        }

        List<LocalLibraryEntry> entries = [];
        foreach (string dir in Directory.EnumerateDirectories(categoryDir))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string metaPath = Path.Combine(dir, MetadataFileName);
            if (!File.Exists(metaPath))
            {
                continue;
            }

            LocalMediaMetadata? metadata = await ReadMetadataCoreAsync(metaPath, cancellationToken)
                .ConfigureAwait(false);
            if (metadata is null)
            {
                continue;
            }

            List<LocalItemMetadata> available =
            [
                .. metadata
                    .Items.Where(ep =>
                        !string.IsNullOrWhiteSpace(ep.FileName)
                        && File.Exists(Path.Combine(dir, ep.FileName))
                    )
                    .OrderBy(ep => ep.ItemNumber),
            ];

            if (mediaType == MediaType.Post)
            {
                LegacyPostFileMigrator.MigrateMarkdownFile(dir);
            }

            if (
                available.Count == 0
                && !(mediaType == MediaType.Post && File.Exists(Path.Combine(dir, "post.md")))
            )
            {
                continue;
            }

            string? coverPath = null;
            if (!string.IsNullOrWhiteSpace(metadata.CoverFileName))
            {
                string candidateCover = Path.Combine(dir, metadata.CoverFileName);
                if (File.Exists(candidateCover))
                {
                    coverPath = candidateCover;
                }
            }
            coverPath ??= File.Exists(Path.Combine(dir, "cover.jpg"))
                ? Path.Combine(dir, "cover.jpg")
                : (
                    mediaType == MediaType.Post && available.Count > 0
                        ? Path.Combine(dir, available[0].FileName)
                        : null
                );

            entries.Add(new LocalLibraryEntry(dir, coverPath, metadata, available));
        }

        return [.. entries.OrderByDescending(e => e.Metadata.UpdatedAt)];
    }

    private static async Task WriteM3u8PlaylistCoreAsync(
        string folderPath,
        LocalMediaMetadata metadata,
        CancellationToken cancellationToken
    )
    {
        List<LocalItemMetadata> validItems =
        [
            .. metadata
                .Items.Where(ep =>
                    !string.IsNullOrWhiteSpace(ep.FileName)
                    && File.Exists(Path.Combine(folderPath, ep.FileName))
                )
                .OrderBy(ep => ep.ItemNumber),
        ];

        if (validItems.Count == 0)
        {
            return;
        }

        StringBuilder sb = new();
        sb.AppendLine("#EXTM3U");
        sb.AppendLine($"#PLAYLIST:{metadata.Title}");

        foreach (LocalItemMetadata ep in validItems)
        {
            int durationSec = ep.DurationMs > 0 ? (int)Math.Ceiling(ep.DurationMs / 1000.0) : -1;
            string epTitle = string.IsNullOrWhiteSpace(ep.Title)
                ? "EpisodeNumberFormat".GetLocalized(ep.ItemNumber)
                : ep.Title.Replace('\r', ' ').Replace('\n', ' ');
            sb.AppendLine($"#EXTINF:{durationSec},{epTitle}");
            sb.AppendLine(ep.FileName);
        }

        string m3u8Path = Path.Combine(folderPath, PlaylistFileName);
        await WriteAtomicTextAsync(m3u8Path, sb.ToString(), cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task WriteAudiobookTonePlaylistsCoreAsync(
        string folderPath,
        LocalMediaMetadata metadata,
        int? targetToneId,
        CancellationToken cancellationToken
    )
    {
        IEnumerable<IGrouping<int, LocalItemMetadata>> groups = metadata
            .Items.Where(ep =>
                !string.IsNullOrWhiteSpace(ep.FileName)
                && (!targetToneId.HasValue || ep.ToneId == targetToneId.Value)
                && File.Exists(Path.Combine(folderPath, ep.FileName))
            )
            .GroupBy(ep => ep.ToneId);

        foreach (IGrouping<int, LocalItemMetadata> group in groups)
        {
            List<LocalItemMetadata> validItems = [.. group.OrderBy(ep => ep.ItemNumber)];
            if (validItems.Count == 0)
            {
                continue;
            }

            string? relDir = Path.GetDirectoryName(validItems[0].FileName);
            string targetDir = string.IsNullOrWhiteSpace(relDir)
                ? Path.Combine(folderPath, "chapters", group.Key.ToString())
                : Path.Combine(folderPath, relDir);
            Directory.CreateDirectory(targetDir);

            string? toneTitle = validItems
                .Select(ep => ep.ToneTitle)
                .FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
            string playlistTitle = string.IsNullOrWhiteSpace(toneTitle)
                ? metadata.Title
                : $"{metadata.Title} - {toneTitle}";
            playlistTitle = playlistTitle.Replace('\r', ' ').Replace('\n', ' ');

            StringBuilder sb = new();
            sb.AppendLine("#EXTM3U");
            sb.AppendLine($"#PLAYLIST:{playlistTitle}");

            foreach (LocalItemMetadata ep in validItems)
            {
                int durationSec =
                    ep.DurationMs > 0 ? (int)Math.Ceiling(ep.DurationMs / 1000.0) : -1;
                string epTitle = string.IsNullOrWhiteSpace(ep.Title)
                    ? "EpisodeNumberFormat".GetLocalized(ep.ItemNumber)
                    : ep.Title.Replace('\r', ' ').Replace('\n', ' ');
                sb.AppendLine($"#EXTINF:{durationSec},{epTitle}");
                sb.AppendLine(Path.GetFileName(ep.FileName));
            }

            string m3u8Path = Path.Combine(targetDir, PlaylistFileName);
            await WriteAtomicTextAsync(m3u8Path, sb.ToString(), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private static async Task<LocalMediaMetadata?> ReadMetadataCoreAsync(
        string metaPath,
        CancellationToken cancellationToken
    )
    {
        if (!File.Exists(metaPath))
        {
            return null;
        }

        try
        {
            string json = await File.ReadAllTextAsync(metaPath, Encoding.UTF8, cancellationToken)
                .ConfigureAwait(false);
            (string migratedJson, bool migrated) = LegacyJsonMigrator.MigrateLocalMediaMetadataJson(
                json
            );
            if (migrated)
            {
                json = migratedJson;
                await WriteAtomicTextAsync(metaPath, json, cancellationToken).ConfigureAwait(false);
            }

            return JsonAotSerializer.Deserialize<LocalMediaMetadata>(json);
        }
        catch
        {
            return null;
        }
    }

    private static async Task WriteAtomicTextAsync(
        string targetPath,
        string content,
        CancellationToken cancellationToken
    )
    {
        string tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllTextAsync(tempPath, content, Encoding.UTF8, cancellationToken)
                .ConfigureAwait(false);
            File.Move(tempPath, targetPath, overwrite: true);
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

    private static string GetDefaultTitle(MediaType mediaType) =>
        mediaType switch
        {
            MediaType.Drama => "Drama",
            MediaType.VideoAlbum => "VideoAlbum",
            MediaType.ShortVideo => "ShortVideo",
            MediaType.Post => "Post",
            MediaType.Novel => "Novel",
            MediaType.Comic => "Comic",
            MediaType.Audiobook => "Audiobook",
            _ => "Media",
        };

    public static string SanitizeFileName(string name, string fallback = "Media")
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return fallback;
        }

        string invalid =
            new string(Path.GetInvalidFileNameChars()) + new string(Path.GetInvalidPathChars());
        Regex regex = new($"[{Regex.Escape(invalid)}]");
        string sanitized = regex.Replace(name.Trim(), "_").TrimEnd('.');
        return string.IsNullOrWhiteSpace(sanitized) ? fallback : sanitized;
    }
}
