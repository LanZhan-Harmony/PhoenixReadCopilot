using PhoenixReadCopilot.Core.Enums;

namespace PhoenixReadCopilot.Core.Models.Download;

/// <summary>
/// 本地已下载作品元数据（对应下载目录下的 metadata.json）.
/// </summary>
public sealed class LocalMediaMetadata
{
    /// <summary>
    /// 元数据版本号.
    /// </summary>
    public int Version { get; set; } = 2;

    /// <summary>
    /// 媒体类型（Drama / VideoAlbum / Video）.
    /// </summary>
    public MediaType MediaType { get; set; } = MediaType.Drama;

    /// <summary>
    /// 作品唯一标识（dramaId / albumId / videoId）.
    /// </summary>
    public string MediaId { get; set; } = string.Empty;

    /// <summary>
    /// 作品标题.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// 作者或发布者名称.
    /// </summary>
    public string Author { get; set; } = string.Empty;

    /// <summary>
    /// 作品简介.
    /// </summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// 本地封面文件名（如 cover.jpg）.
    /// </summary>
    public string CoverFileName { get; set; } = string.Empty;

    /// <summary>
    /// 作品总条目数（集数 / 章节数 / 图片数）.
    /// </summary>
    public int TotalItemCount { get; set; }

    /// <summary>
    /// 最近更新时间.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// 已记录的条目信息列表（分集 / 章节 / 图片）.
    /// </summary>
    public List<LocalItemMetadata> Items { get; set; } = [];
}

/// <summary>
/// 本地已下载分集元数据.
/// </summary>
public sealed class LocalItemMetadata
{
    /// <summary>
    /// 条目序号（从 1 开始）.
    /// </summary>
    public int ItemNumber { get; set; }

    /// <summary>
    /// 条目唯一标识（视频 ID / 章节 ID / 图片文件名）.
    /// </summary>
    public string ItemId { get; set; } = string.Empty;

    /// <summary>
    /// 分集标题.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// 所属分卷名称（小说/漫画/有声书适用）.
    /// </summary>
    public string VolumeName { get; set; } = string.Empty;

    /// <summary>
    /// 有声书音色 ID（非有声书默认为 -1）.
    /// </summary>
    public int ToneId { get; set; } = -1;

    /// <summary>
    /// 有声书音色名称（仅当 ToneId &gt;= 0 时有效）.
    /// </summary>
    public string ToneTitle { get; set; } = string.Empty;

    /// <summary>
    /// 本地视频文件名（如 001.mp4）.
    /// </summary>
    public string FileName { get; set; } = string.Empty;

    /// <summary>
    /// 本地弹幕文件名（如 001.xml）.
    /// </summary>
    public string DanmakuFileName { get; set; } = string.Empty;

    /// <summary>
    /// 分集画质分辨率（如 1080 / 720）.
    /// </summary>
    public int Quality { get; set; }

    /// <summary>
    /// 分集时长（毫秒）.
    /// </summary>
    public long DurationMs { get; set; }
}

/// <summary>
/// 本地下载库扫描条目.
/// </summary>
public sealed record LocalLibraryEntry(
    string FolderPath,
    string? CoverPath,
    LocalMediaMetadata Metadata,
    IReadOnlyList<LocalItemMetadata> AvailableItems
);
