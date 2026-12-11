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

/// <summary>
/// API 领域模型与精简存储模型双向映射辅助类.
/// </summary>
public static class StorageModelMapper
{
    public static StoredDrama ToStored(this Drama source) =>
        new()
        {
            Id = source.Id,
            Title = source.Title,
            CoverUrl = source.CoverUrl,
            Category = source.Category,
            EpisodeCount = source.EpisodeCount,
            Status = source.Status,
        };

    public static Drama ToApi(this StoredDrama source) =>
        new()
        {
            Id = source.Id,
            Title = source.Title,
            CoverUrl = source.CoverUrl,
            Category = source.Category,
            EpisodeCount = source.EpisodeCount,
            Status = source.Status,
        };

    public static StoredVideoAlbum ToStored(this VideoAlbum source) =>
        new()
        {
            Id = source.Id,
            Title = source.Title,
            CoverUrl = source.CoverUrl,
            VideoCount = source.VideoCount,
            AuthorId = source.Author.Id,
            AuthorName = source.Author.Name,
            AuthorAvatarUrl = source.Author.AvatarUrl,
            Status = source.Status,
        };

    public static VideoAlbum ToApi(this StoredVideoAlbum source) =>
        new()
        {
            Id = source.Id,
            Title = source.Title,
            CoverUrl = source.CoverUrl,
            VideoCount = source.VideoCount,
            Status = source.Status,
            Author = new PhoenixReadApi.User
            {
                Id = source.AuthorId,
                Name = source.AuthorName,
                AvatarUrl = source.AuthorAvatarUrl,
            },
        };

    public static StoredShortVideo ToStored(this ShortVideo source) =>
        new()
        {
            Id = source.Id,
            Title = source.Title,
            CoverUrl = source.CoverUrl,
            Duration = source.Duration,
            AuthorId = source.Author.Id,
            AuthorName = source.Author.Name,
            AuthorAvatarUrl = source.Author.AvatarUrl,
        };

    public static ShortVideo ToApi(this StoredShortVideo source) =>
        new()
        {
            Id = source.Id,
            Title = source.Title,
            CoverUrl = source.CoverUrl,
            Duration = source.Duration,
            Author = new PhoenixReadApi.User
            {
                Id = source.AuthorId,
                Name = source.AuthorName,
                AvatarUrl = source.AuthorAvatarUrl,
            },
        };

    public static StoredPost ToStored(this Post source) =>
        new()
        {
            Id = source.Id,
            Title = source.Title,
            CoverUrl = source.Images.FirstOrDefault()?.Url ?? string.Empty,
            AuthorId = source.Author.Id,
            AuthorName = source.Author.Name,
            AuthorAvatarUrl = source.Author.AvatarUrl,
        };

    public static Post ToApi(this StoredPost source) =>
        new()
        {
            Id = source.Id,
            Title = source.Title,
            Images = string.IsNullOrEmpty(source.CoverUrl)
                ? []
                : [new CircleImage { Url = source.CoverUrl }],
            Author = new PhoenixReadApi.User
            {
                Id = source.AuthorId,
                Name = source.AuthorName,
                AvatarUrl = source.AuthorAvatarUrl,
            },
        };

    public static StoredBook ToStored(this Novel source) =>
        new()
        {
            Id = source.Id,
            Title = source.Title,
            AuthorId = source.Author.Id,
            AuthorName = source.Author.Name,
            CoverUrl = source.CoverUrl,
            Status = source.Status,
            SerialCount = source.SerialCount,
            IsComic = false,
        };

    public static StoredBook ToStored(this Comic source) =>
        new()
        {
            Id = source.Id,
            Title = source.Title,
            AuthorId = source.Author.Id,
            AuthorName = source.Author.Name,
            CoverUrl = source.CoverUrl,
            Status = source.Status,
            SerialCount = source.SerialCount,
            IsComic = true,
        };

    public static StoredBook ToStored(this BookHistoryItem source) =>
        source.Value switch
        {
            Novel n => n.ToStored(),
            Comic c => c.ToStored(),
            _ => new StoredBook(),
        };

    public static Novel ToNovel(this StoredBook source) =>
        new()
        {
            Id = source.Id,
            Title = source.Title,
            Author = new PhoenixReadApi.User { Id = source.AuthorId, Name = source.AuthorName },
            CoverUrl = source.CoverUrl,
            Status = source.Status,
            SerialCount = source.SerialCount,
        };

    public static Comic ToComic(this StoredBook source) =>
        new()
        {
            Id = source.Id,
            Title = source.Title,
            Author = new PhoenixReadApi.User { Id = source.AuthorId, Name = source.AuthorName },
            CoverUrl = source.CoverUrl,
            Status = source.Status,
            SerialCount = source.SerialCount,
        };

    public static BookHistoryItem ToBookHistoryItem(this StoredBook source) =>
        source.IsComic
            ? new BookHistoryItem(source.ToComic())
            : new BookHistoryItem(source.ToNovel());

    public static StoredAudiobook ToStored(this Audiobook source) =>
        new()
        {
            Id = source.Id,
            Title = source.Title,
            AuthorId = source.Author.Id,
            AuthorName = source.Author.Name,
            CoverUrl = source.CoverUrl,
            Status = source.Status,
            SerialCount = source.SerialCount,
        };

    public static Audiobook ToApi(this StoredAudiobook source) =>
        new()
        {
            Id = source.Id,
            Title = source.Title,
            Author = new PhoenixReadApi.User { Id = source.AuthorId, Name = source.AuthorName },
            CoverUrl = source.CoverUrl,
            Status = source.Status,
            SerialCount = source.SerialCount,
        };

    public static StoredUser ToStored(this PhoenixReadApi.User source) =>
        new()
        {
            Id = source.Id,
            Name = source.Name,
            AvatarUrl = source.AvatarUrl,
        };

    public static PhoenixReadApi.User ToApi(this StoredUser source) =>
        new()
        {
            Id = source.Id,
            Name = source.Name,
            AvatarUrl = source.AvatarUrl,
        };

    public static StoredUserRelationItem ToStored(this UserRelationItem source) =>
        new()
        {
            User = source.User.ToStored(),
            Gender = source.Gender,
            IsVerified = source.IsVerified,
            IsCreator = source.IsCreator,
            CanFollow = source.CanFollow,
            IsFollowing = source.IsFollowing,
        };

    public static UserRelationItem ToApi(this StoredUserRelationItem source) =>
        new()
        {
            User = source.User.ToApi(),
            Gender = source.Gender,
            IsVerified = source.IsVerified,
            IsCreator = source.IsCreator,
            CanFollow = source.CanFollow,
            IsFollowing = source.IsFollowing,
        };

    public static List<TApi> DeserializeList<TStored, TApi>(string json, Func<TStored, TApi> map) =>
        [.. (Helpers.JsonAotSerializer.Deserialize<List<TStored>>(json) ?? []).Select(map)];

    public static string SerializeList<TApi, TStored>(
        IReadOnlyList<TApi> items,
        Func<TApi, TStored> map
    ) => Helpers.JsonAotSerializer.Serialize<List<TStored>>([.. items.Select(map)]);
}
