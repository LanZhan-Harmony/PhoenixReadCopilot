using System.Diagnostics;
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
/// 图文帖子离线下载服务实现.
/// </summary>
public sealed class PostDownloadService(
    ILogger<PostDownloadService> logger,
    ISettingsService settingsService,
    IPathService pathService,
    INotificationService notificationService,
    IStatisticsService statisticsService,
    IHttpClientFactory httpClientFactory
) : IPostDownloadService
{
    private readonly ILogger<PostDownloadService> _logger = logger;
    private readonly ISettingsService _settingsService = settingsService;
    private readonly IPathService _pathService = pathService;
    private readonly INotificationService _notificationService = notificationService;
    private readonly IStatisticsService _statisticsService = statisticsService;
    private readonly HttpClient _httpClient = httpClientFactory.CreateClient("MediaDownloadClient");

    /// <inheritdoc/>
    public string DownloadFolderPath
    {
        get
        {
            string folder = _settingsService.Settings.DownloadFolder;
            if (string.IsNullOrWhiteSpace(folder))
            {
                folder = Path.Combine(_pathService.SystemDownloadsFolder, "PhoenixRead Downloads");
            }

            return folder;
        }
    }

    /// <inheritdoc/>
    public string GetPostFolderPath(string title, string postId) =>
        LocalDownloadStore.ResolveWorkFolder(DownloadFolderPath, MediaType.Post, title, postId);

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
                !string.IsNullOrWhiteSpace(post.Text)
                    ? post.Text[..Math.Min(24, post.Text.Length)]
                    : post.Id
            );
        string targetDir = GetPostFolderPath(title, post.Id);

        _notificationService.ShowSystemNotification(
            title: "DownloadingItemFormat".GetLocalized(title),
            message: title
        );

        try
        {
            Directory.CreateDirectory(targetDir);

            List<LocalItemMetadata> imageMetas = [];
            for (int i = 0; i < post.Images.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                PostImage img = post.Images[i];
                if (string.IsNullOrWhiteSpace(img.Url))
                {
                    continue;
                }

                string ext = ResolveImageExtension(img.Url);
                string fileName = $"{i + 1:D3}{ext}";
                string savePath = Path.Combine(targetDir, fileName);

                await LocalDownloadStore.ExecuteWithRetryAsync(
                    async token =>
                    {
                        byte[] bytes = await _httpClient.GetByteArrayAsync(img.Url, token);
                        await File.WriteAllBytesAsync(savePath, bytes, token);
                    },
                    cancellationToken
                );

                imageMetas.Add(
                    new LocalItemMetadata
                    {
                        ItemNumber = i + 1,
                        ItemId = fileName,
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

            if (!string.IsNullOrWhiteSpace(post.Text))
            {
                md.AppendLine(post.Text);
                md.AppendLine();
            }

            foreach (LocalItemMetadata ep in imageMetas)
            {
                md.AppendLine($"![]({ep.FileName})");
                md.AppendLine();
            }

            string mdPath = Path.Combine(targetDir, "post.md");
            await File.WriteAllTextAsync(mdPath, md.ToString(), Encoding.UTF8, cancellationToken);

            string? coverFileName = imageMetas.FirstOrDefault()?.FileName;
            DownloadWorkInfo work = new(
                MediaType.Post,
                post.Id,
                title,
                post.Author.Name,
                post.Text,
                CoverUri: null,
                TotalItemCount: imageMetas.Count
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

    /// <inheritdoc/>
    public Task<IReadOnlyList<LocalLibraryEntry>> GetDownloadedPostsAsync(
        CancellationToken cancellationToken = default
    ) => LocalDownloadStore.ScanEntriesAsync(DownloadFolderPath, MediaType.Post, cancellationToken);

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
}
