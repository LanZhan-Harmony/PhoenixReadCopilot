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
    INotificationService notificationService,
    IStatisticsService statisticsService,
    IHttpClientFactory httpClientFactory
) : IPostDownloadService
{
    private readonly ILogger<PostDownloadService> _logger = logger;
    private readonly ISettingsService _settingsService = settingsService;
    private readonly INotificationService _notificationService = notificationService;
    private readonly IStatisticsService _statisticsService = statisticsService;
    private readonly HttpClient _httpClient = httpClientFactory.CreateClient("PhoenixReadClient");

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
                !string.IsNullOrWhiteSpace(post.PureText)
                    ? post.PureText[..Math.Min(24, post.PureText.Length)]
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
