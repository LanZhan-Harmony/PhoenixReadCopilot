using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Models.Storage;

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
    public long PlayCount { get; init; }
    public long LikeCount { get; init; }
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
    public long PlayCount { get; init; }
    public long LikeCount { get; init; }
}

/// <summary>
/// 短视频精简存储实体.
/// </summary>
public sealed class StoredShortVideo
{
    public string Id { get; init; } = string.Empty;
    public string VideoId { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string CoverUrl { get; init; } = string.Empty;
    public TimeSpan Duration { get; init; }
    public string AuthorId { get; init; } = string.Empty;
    public string AuthorName { get; init; } = string.Empty;
    public string AuthorAvatarUrl { get; init; } = string.Empty;
    public long PlayCount { get; init; }
    public long LikeCount { get; init; }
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
    public long LikeCount { get; init; }
    public long CommentCount { get; init; }
}

/// <summary>
/// 书籍精简存储实体（统一小说与漫画，当前预留）.
/// </summary>
public sealed class StoredBook
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string ShortTitle { get; init; } = string.Empty;
    public string AuthorName { get; init; } = string.Empty;
    public string CoverUrl { get; init; } = string.Empty;
    public ReleaseStatus Status { get; init; } = ReleaseStatus.Unknown;
    public int SerialCount { get; init; }
    public bool IsComic { get; init; }
}

/// <summary>
/// 有声书精简存储实体（当前预留）.
/// </summary>
public sealed class StoredAudiobook
{
    public string Id { get; init; } = string.Empty;
    public string ListenBookId { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string AuthorName { get; init; } = string.Empty;
    public string CoverUrl { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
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
/// 历史记录精简存储包装.
/// </summary>
public sealed class StoredHistoryItem<T>
{
    public required T Target { get; init; }
    public string VideoId { get; init; } = string.Empty;
    public int EpisodeNumber { get; init; }
    public long CurrentPositionMs { get; init; }
    public long DurationMs { get; init; }
    public long UpdatedAtUnixMilliseconds { get; init; }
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
            PlayCount = source.PlayCount,
            LikeCount = source.LikeCount,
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
            PlayCount = source.PlayCount,
            LikeCount = source.LikeCount,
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
            PlayCount = source.PlayCount,
            LikeCount = source.LikeCount,
        };

    public static VideoAlbum ToApi(this StoredVideoAlbum source) =>
        new()
        {
            Id = source.Id,
            Title = source.Title,
            CoverUrl = source.CoverUrl,
            VideoCount = source.VideoCount,
            PlayCount = source.PlayCount,
            LikeCount = source.LikeCount,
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
            VideoId = source.VideoId,
            Title = source.Title,
            CoverUrl = source.CoverUrl,
            Duration = source.Duration,
            AuthorId = source.Author.Id,
            AuthorName = source.Author.Name,
            AuthorAvatarUrl = source.Author.AvatarUrl,
            PlayCount = source.PlayCount,
            LikeCount = source.LikeCount,
        };

    public static ShortVideo ToApi(this StoredShortVideo source) =>
        new()
        {
            Id = source.Id,
            VideoId = source.VideoId,
            Title = source.Title,
            CoverUrl = source.CoverUrl,
            Duration = source.Duration,
            PlayCount = source.PlayCount,
            LikeCount = source.LikeCount,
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
            LikeCount = source.LikeCount,
            CommentCount = source.CommentCount,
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
            LikeCount = source.LikeCount,
            CommentCount = source.CommentCount,
        };

    public static StoredBook ToStored(this Novel source) =>
        new()
        {
            Id = source.Id,
            Title = source.Title,
            ShortTitle = source.ShortTitle,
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
            ShortTitle = source.ShortTitle,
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
            ShortTitle = source.ShortTitle,
            Author = new PhoenixReadApi.User { Name = source.AuthorName },
            CoverUrl = source.CoverUrl,
            Status = source.Status,
            SerialCount = source.SerialCount,
        };

    public static Comic ToComic(this StoredBook source) =>
        new()
        {
            Id = source.Id,
            Title = source.Title,
            ShortTitle = source.ShortTitle,
            Author = new PhoenixReadApi.User { Name = source.AuthorName },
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
            ListenBookId = source.ListenBookId,
            Title = source.Title,
            AuthorName = source.Author.Name,
            CoverUrl = source.CoverUrl,
            Status = source.Status,
            Category = source.Category,
            SerialCount = source.SerialCount,
        };

    public static Audiobook ToApi(this StoredAudiobook source) =>
        new()
        {
            Id = source.Id,
            ListenBookId = source.ListenBookId,
            Title = source.Title,
            Author = new PhoenixReadApi.User { Name = source.AuthorName },
            CoverUrl = source.CoverUrl,
            Status = source.Status,
            Category = source.Category,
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

    public static StoredHistoryItem<TStored> ToStored<TApi, TStored>(
        this HistoryItem<TApi> source,
        Func<TApi, TStored> mapTarget
    ) =>
        new()
        {
            Target = mapTarget(source.Target),
            VideoId = source.VideoId,
            EpisodeNumber = source.EpisodeNumber,
            CurrentPositionMs = source.CurrentPositionMs,
            DurationMs = source.DurationMs,
            UpdatedAtUnixMilliseconds = source.UpdatedAtUnixMilliseconds,
        };

    public static HistoryItem<TApi> ToApi<TStored, TApi>(
        this StoredHistoryItem<TStored> source,
        Func<TStored, TApi> mapTarget,
        string id
    ) =>
        new()
        {
            Id = id,
            Target = mapTarget(source.Target),
            VideoId = source.VideoId,
            EpisodeNumber = source.EpisodeNumber,
            CurrentPositionMs = source.CurrentPositionMs,
            AccumulatedPlayTimeMs = source.CurrentPositionMs,
            DurationMs = source.DurationMs,
            UpdatedAtUnixMilliseconds = source.UpdatedAtUnixMilliseconds,
        };

    public static List<TApi> DeserializeList<TStored, TApi>(string json, Func<TStored, TApi> map) =>
        [.. (Helpers.JsonAotSerializer.Deserialize<List<TStored>>(json) ?? []).Select(map)];

    public static string SerializeList<TApi, TStored>(
        IReadOnlyList<TApi> items,
        Func<TApi, TStored> map
    ) => Helpers.JsonAotSerializer.Serialize<List<TStored>>([.. items.Select(map)]);
}
