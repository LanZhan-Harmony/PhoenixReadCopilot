using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Models.Storage;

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
                : [new PostImage { Url = source.CoverUrl }],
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
            ChapterCount = source.ChapterCount,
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
            ChapterCount = source.ChapterCount,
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
            ChapterCount = source.ChapterCount,
        };

    public static Comic ToComic(this StoredBook source) =>
        new()
        {
            Id = source.Id,
            Title = source.Title,
            Author = new PhoenixReadApi.User { Id = source.AuthorId, Name = source.AuthorName },
            CoverUrl = source.CoverUrl,
            Status = source.Status,
            ChapterCount = source.ChapterCount,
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
            ChapterCount = source.ChapterCount,
        };

    public static Audiobook ToApi(this StoredAudiobook source) =>
        new()
        {
            Id = source.Id,
            Title = source.Title,
            Author = new PhoenixReadApi.User { Id = source.AuthorId, Name = source.AuthorName },
            CoverUrl = source.CoverUrl,
            Status = source.Status,
            ChapterCount = source.ChapterCount,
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
