using PhoenixReadApi;
using PhoenixReadCopilot.Core.Models.Download;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 图文帖子离线下载服务契约.
/// </summary>
public interface IPostDownloadService
{
    /// <summary>
    /// 获取当前配置的本地下载保存根目录（不主动创建）.
    /// </summary>
    string DownloadFolderPath { get; }

    /// <summary>
    /// 计算指定图文帖子专属下载目录路径（不主动创建）.
    /// </summary>
    string GetPostFolderPath(string title, string postId);

    /// <summary>
    /// 下载图文帖子（保存图片、article.md 与 metadata.json）.
    /// </summary>
    Task<string?> DownloadPostAsync(Post post, CancellationToken cancellationToken = default);

    /// <summary>
    /// 扫描本地已下载的图文帖子列表.
    /// </summary>
    Task<IReadOnlyList<LocalLibraryEntry>> GetDownloadedPostsAsync(
        CancellationToken cancellationToken = default
    );
}
