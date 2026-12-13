using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Models.Storage;

/// <summary>
/// 通用用户列表轻量索引（用于收藏、点赞、稍后再看等）.
/// </summary>
public sealed class StoredUserItemIndex
{
    public string Id { get; init; } = string.Empty;
    public long AddedAtUnixMilliseconds { get; init; }
}

/// <summary>
/// 剧集预约轻量索引.
/// </summary>
public sealed class StoredReservationIndex
{
    public string Id { get; init; } = string.Empty;
    public long AddedAtUnixMilliseconds { get; init; }
    public long ReleaseAtUnixSeconds { get; init; }
    public bool IsAvailable { get; init; }
    public IReadOnlyList<string> TrailerVideoIds { get; init; } = [];
}

/// <summary>
/// 历史记录轻量索引（区分在线与本地下载记录）.
/// </summary>
public sealed class StoredHistoryIndex
{
    public string Id { get; init; } = string.Empty;
    public bool IsLocal { get; init; }
    public string VideoId { get; init; } = string.Empty;
    public int EpisodeNumber { get; init; }
    public long CurrentPositionMs { get; init; }
    public long DurationMs { get; init; }
    public long UpdatedAtUnixMilliseconds { get; init; }
}

/// <summary>
/// 短剧精简存储实体.
/// </summary>
public sealed class StoredDrama
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string CoverUrl { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public int EpisodeCount { get; init; }
    public ReleaseStatus Status { get; init; } = ReleaseStatus.Unknown;
}

/// <summary>
/// 视频合集精简存储实体.
/// </summary>
public sealed class StoredVideoAlbum
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string CoverUrl { get; init; } = string.Empty;
    public int VideoCount { get; init; }
    public string AuthorId { get; init; } = string.Empty;
    public string AuthorName { get; init; } = string.Empty;
    public string AuthorAvatarUrl { get; init; } = string.Empty;
    public ReleaseStatus Status { get; init; } = ReleaseStatus.Unknown;
}

/// <summary>
/// 短视频精简存储实体.
/// </summary>
public sealed class StoredShortVideo
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string CoverUrl { get; init; } = string.Empty;
    public TimeSpan Duration { get; init; }
    public string AuthorId { get; init; } = string.Empty;
    public string AuthorName { get; init; } = string.Empty;
    public string AuthorAvatarUrl { get; init; } = string.Empty;
}

/// <summary>
/// 图文帖子精简存储实体.
/// </summary>
public sealed class StoredPost
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string CoverUrl { get; init; } = string.Empty;
    public string AuthorId { get; init; } = string.Empty;
    public string AuthorName { get; init; } = string.Empty;
    public string AuthorAvatarUrl { get; init; } = string.Empty;
}

/// <summary>
/// 书籍精简存储实体（统一小说与漫画）.
/// </summary>
public sealed class StoredBook
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string AuthorId { get; init; } = string.Empty;
    public string AuthorName { get; init; } = string.Empty;
    public string CoverUrl { get; init; } = string.Empty;
    public ReleaseStatus Status { get; init; } = ReleaseStatus.Unknown;
    public int SerialCount { get; init; }
    public bool IsComic { get; init; }
}

/// <summary>
/// 有声书精简存储实体.
/// </summary>
public sealed class StoredAudiobook
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string AuthorId { get; init; } = string.Empty;
    public string AuthorName { get; init; } = string.Empty;
    public string CoverUrl { get; init; } = string.Empty;
    public ReleaseStatus Status { get; init; } = ReleaseStatus.Unknown;
    public int SerialCount { get; init; }
}

/// <summary>
/// 用户精简存储实体.
/// </summary>
public sealed class StoredUser
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string AvatarUrl { get; init; } = string.Empty;
}

/// <summary>
/// 关注/粉丝关系精简存储实体.
/// </summary>
public sealed class StoredUserRelationItem
{
    public StoredUser User { get; init; } = new();
    public int Gender { get; init; }
    public bool IsVerified { get; init; }
    public bool IsCreator { get; init; }
    public bool CanFollow { get; init; }
    public bool IsFollowing { get; init; }
}
