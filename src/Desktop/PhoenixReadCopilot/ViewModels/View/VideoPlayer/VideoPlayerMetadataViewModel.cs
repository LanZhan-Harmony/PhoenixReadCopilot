using CommunityToolkit.Mvvm.ComponentModel;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 播放器页面媒体元数据与统计信息视图模型.
/// </summary>
internal sealed partial class VideoPlayerMetadataViewModel(
    INotificationService notificationService,
    IFollowService followService
) : ViewModelBase
{
    private readonly INotificationService _notificationService = notificationService;
    private readonly IFollowService _followService = followService;

    /// <summary>
    /// 当前媒体类型.
    /// </summary>
    public MediaType CurrentMediaType { get; private set; } = MediaType.Drama;

    /// <summary>
    /// 当前媒体 ID（短剧 ID / 合集 ID / 短视频 ID）.
    /// </summary>
    public string MediaId { get; private set; } = string.Empty;

    /// <summary>
    /// 当前播放视频 ID.
    /// </summary>
    public string CurrentVideoId { get; set; } = string.Empty;

    /// <summary>
    /// 当前短剧详情.
    /// </summary>
    public DramaDetails? DramaDetails { get; set; }

    /// <summary>
    /// 当前合集详情.
    /// </summary>
    public VideoAlbumDetails? AlbumDetails { get; set; }

    /// <summary>
    /// 当前短视频详情.
    /// </summary>
    public ShortVideo? CurrentShortVideo { get; set; }

    private Drama? _fallbackRelatedDrama;

    /// <summary>
    /// 短视频关联的短剧（可预约待播剧或已上线可播放剧）.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(HasRelatedDrama),
        nameof(RelatedDramaTitle),
        nameof(RelatedDramaCoverUri),
        nameof(CanReserveRelatedDrama),
        nameof(CanPlayRelatedDrama)
    )]
    public partial Drama? RelatedDrama { get; set; }

    public bool HasRelatedDrama =>
        !IsLocalMode && CurrentMediaType == MediaType.ShortVideo && RelatedDrama is not null;

    public string RelatedDramaTitle => RelatedDrama?.Title ?? string.Empty;

    public Uri? RelatedDramaCoverUri => UriHelper.TryCreateAbsolute(RelatedDrama?.CoverUrl);

    public bool CanReserveRelatedDrama =>
        HasRelatedDrama
        && RelatedDrama is { } drama
        && (
            drama.Status == ReleaseStatus.Upcoming
            || drama is { EpisodeCount: 0, Status: ReleaseStatus.Unknown }
        );

    public bool CanPlayRelatedDrama => HasRelatedDrama && !CanReserveRelatedDrama;

    /// <summary>
    /// 当前合集作者.
    /// </summary>
    public User? AlbumAuthor { get; set; }

    /// <summary>
    /// 当前本地缓存条目.
    /// </summary>
    public LocalLibraryEntry? LocalEntry { get; private set; }

    /// <summary>
    /// 作品主标题.
    /// </summary>
    public string MediaTitle =>
        DramaDetails?.Drama?.Title
        ?? AlbumDetails?.Album?.Title
        ?? CurrentShortVideo?.Title
        ?? Title;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAuthor))]
    public partial bool IsLocalMode { get; set; }

    /// <summary>
    /// 是否为无痕播放模式（不记录历史、不提交历史、不写入统计）.
    /// </summary>
    [ObservableProperty]
    public partial bool IsIncognito { get; set; }

    [ObservableProperty]
    public partial Uri? CoverUri { get; set; }

    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DisplayTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Description { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PublishRelativeTime { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TotalDurationText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsAiGenerated { get; set; }

    [ObservableProperty]
    public partial double PlayCount { get; set; }

    [ObservableProperty]
    public partial double CommentCount { get; set; }

    [ObservableProperty]
    public partial double LikeCount { get; set; }

    [ObservableProperty]
    public partial double FavoriteCount { get; set; }

    [ObservableProperty]
    public partial string HeatCountText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial List<string>? Tags { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCredits))]
    public partial List<DramaCreditItemViewModel>? Credits { get; set; } = [];

    public bool HasCredits => Credits is { Count: > 0 };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAuthor))]
    public partial string AuthorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Uri? AuthorAvatarUri { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AuthorFollowText))]
    public partial bool IsFollowingAuthor { get; set; }

    public bool HasAuthor => !IsLocalMode && !string.IsNullOrEmpty(AuthorName);

    public string AuthorFollowText =>
        IsFollowingAuthor ? Strings.Resources.Following : Strings.Resources.Follow;

    /// <summary>
    /// 初始化媒体上下文.
    /// </summary>
    public void BeginMediaContext(PlayableMedia playable)
    {
        CurrentMediaType = playable.Type;
        MediaId = playable.MediaId;
        LocalEntry = playable.LocalEntry;
        IsLocalMode = playable.LocalEntry is not null;
        IsIncognito = playable.IsIncognito;
        _fallbackRelatedDrama =
            !IsLocalMode && playable is { Type: MediaType.ShortVideo, TrailerVideoIds.Count: > 0 }
                ? playable.Drama
                : null;
        RelatedDrama =
            !IsLocalMode && playable.Type == MediaType.ShortVideo
                ? (playable.ShortVideo?.RelatedDramas.FirstOrDefault() ?? _fallbackRelatedDrama)
                : null;
    }

    /// <summary>
    /// 应用传入的初始播放数据.
    /// </summary>
    public void ApplyInitialPlayableData(PlayableMedia playable)
    {
        if (playable is { Type: MediaType.Drama, Drama: { } drama })
        {
            ApplyDramaView(drama);
            return;
        }

        if (playable.VideoAlbum is { } album)
        {
            ApplyVideoAlbumView(album);
            return;
        }

        if (playable.ShortVideo is { } sv)
        {
            CurrentShortVideo = sv;
            ApplyShortVideoView(sv);
            return;
        }

        Title = playable.Title;
        DisplayTitle = playable.Title;
        CoverUri = playable.CoverUri;
    }

    /// <summary>
    /// 更新带集数信息的显示标题（剧集与合集拼接分集名称）.
    /// </summary>
    public void UpdateDisplayTitle(string? partTitle = null, int? partNumber = null)
    {
        if (CurrentMediaType is MediaType.Drama or MediaType.VideoAlbum)
        {
            string? episodeText = partNumber is > 0
                ? string.Format(Strings.Resources.EpisodeNumberFormat, partNumber.Value)
                : null;

            DisplayTitle =
                !string.IsNullOrWhiteSpace(Title) && !string.IsNullOrEmpty(episodeText)
                    ? $"{Title} • {episodeText}"
                    : Title;
        }
        else
        {
            DisplayTitle = Title;
        }
    }

    /// <summary>
    /// 设置总时长文本（剧集/合集累加分集时长，短视频使用自身时长）.
    /// </summary>
    public void ApplyTotalDuration(TimeSpan totalDuration) =>
        TotalDurationText =
            totalDuration > TimeSpan.Zero ? FormatDurationLong(totalDuration) : string.Empty;

    private static string FormatCreatedTime(long createdAtUnixSeconds)
    {
        if (createdAtUnixSeconds <= 0)
        {
            return string.Empty;
        }

        DateTimeOffset localTime = DateTimeOffset
            .FromUnixTimeSeconds(createdAtUnixSeconds)
            .ToLocalTime();
        return localTime.ToString("G", System.Globalization.CultureInfo.CurrentCulture);
    }

    private static string FormatDurationLong(TimeSpan duration) =>
        duration.TotalHours >= 1
            ? $"{(int)duration.TotalHours:D2}:{duration.Minutes:D2}:{duration.Seconds:D2}"
            : duration.ToString(@"mm\:ss");

    /// <summary>
    /// 应用短剧视图数据.
    /// </summary>
    public void ApplyDramaView(Drama drama)
    {
        MediaId = drama.Id;
        Title = drama.Title;
        DisplayTitle = drama.Title;
        Description = drama.Description;
        CoverUri = UriHelper.TryCreateAbsolute(drama.CoverUrl);
        PlayCount = drama.PlayCount;
        // 短剧整体无 LikeCount，单集赞数在分集加载/切换时从 Episode.LikeCount 填入
        FavoriteCount = drama.FavoriteCount;
        HeatCountText = FormatHelper.FormatCount(drama.Heat);
        IsAiGenerated = drama.IsAiGenerated;

        PublishRelativeTime = FormatCreatedTime(drama.CreatedAtUnixSeconds);

        Credits = drama
            .Credits?.Select(c => new DramaCreditItemViewModel(c, _notificationService))
            .ToList()
            ?? [];
        Tags = drama.Tags?.ToList() ?? [];
    }

    /// <summary>
    /// 应用视频合集视图数据.
    /// </summary>
    public void ApplyVideoAlbumView(VideoAlbum album)
    {
        MediaId = album.Id;
        Title = album.Title;
        DisplayTitle = album.Title;
        Description = album.Description;
        CoverUri = UriHelper.TryCreateAbsolute(album.CoverUrl);
        FavoriteCount = album.FavoriteCount;
        HeatCountText = FormatHelper.FormatCount(album.Heat);
        IsAiGenerated = album.IsAiGenerated;
        PublishRelativeTime = FormatCreatedTime(album.CreatedAtUnixSeconds);
    }

    /// <summary>
    /// 应用短视频视图数据.
    /// </summary>
    public void ApplyShortVideoView(ShortVideo video)
    {
        Title = video.Title;
        DisplayTitle = video.Title;
        Description = video.Description;
        CoverUri = UriHelper.TryCreateAbsolute(video.CoverUrl);
        HeatCountText = string.Empty;
        IsAiGenerated =
            CurrentMediaType == MediaType.ShortVideo
                ? video.IsAiGenerated
                : (IsAiGenerated || video.IsAiGenerated);
        PublishRelativeTime = FormatCreatedTime(video.CreatedAtUnixSeconds);
        if (CurrentMediaType == MediaType.ShortVideo)
        {
            ApplyTotalDuration(video.Duration);
        }

        if (video.Author is { Name.Length: > 0 } author)
        {
            SetAuthorInfo(author);
        }

        // 合集和短视频不显示演职人员，仅展示作者栏
        Credits = [];
        if (CurrentMediaType == MediaType.ShortVideo)
        {
            RelatedDrama = video.RelatedDramas.FirstOrDefault() ?? _fallbackRelatedDrama;
        }
        ApplyShortVideoStats(video);
    }

    /// <summary>
    /// 应用短剧单集统计数据.
    /// </summary>
    public void ApplyDramaEpisodeStats(Episode episode)
    {
        LikeCount = episode.LikeCount;
    }

    /// <summary>
    /// 应用短视频统计数据.
    /// </summary>
    public void ApplyShortVideoStats(ShortVideo video)
    {
        LikeCount = video.LikeCount;
        if (video.PlayCount > 0)
        {
            PlayCount = video.PlayCount;
        }

        if (CurrentMediaType == MediaType.ShortVideo)
        {
            FavoriteCount = video.FavoriteCount;
        }
    }

    /// <summary>
    /// 设置作者信息.
    /// </summary>
    public void SetAuthorInfo(User author)
    {
        AuthorName = author.Name;
        AuthorAvatarUri = UriHelper.TryCreateAbsolute(author.AvatarUrl);
        IsFollowingAuthor =
            !string.IsNullOrEmpty(author.Id) && _followService.IsFollowing(author.Id);
    }

    /// <summary>
    /// 更新短视频演职人员列表.
    /// </summary>
    public void ApplyCredits(IReadOnlyList<DramaCredit>? credits)
    {
        if (credits is not { Count: > 0 })
        {
            return;
        }

        List<DramaCreditItemViewModel> items = [with(credits.Count)];
        foreach (DramaCredit credit in credits)
        {
            items.Add(new DramaCreditItemViewModel(credit, _notificationService));
        }

        Credits = items;
    }

    /// <summary>
    /// 应用本地媒体元数据.
    /// </summary>
    public void ApplyLocalMetadata(LocalMediaMetadata meta)
    {
        Title = meta.Title;
        DisplayTitle = meta.Title;
        Description = meta.Description;
        AuthorName = meta.Author;
    }

    /// <summary>
    /// 重置全部元数据状态.
    /// </summary>
    public void Reset()
    {
        MediaId = string.Empty;
        CurrentVideoId = string.Empty;
        LocalEntry = null;
        IsLocalMode = false;
        IsIncognito = false;
        DramaDetails = null;
        AlbumDetails = null;
        CurrentShortVideo = null;
        _fallbackRelatedDrama = null;
        RelatedDrama = null;
        AlbumAuthor = null;
        Title = string.Empty;
        DisplayTitle = string.Empty;
        Description = string.Empty;
        CoverUri = null;
        HeatCountText = string.Empty;
        PublishRelativeTime = string.Empty;
        TotalDurationText = string.Empty;
        IsAiGenerated = false;
        AuthorName = string.Empty;
        AuthorAvatarUri = null;
        IsFollowingAuthor = false;
        Credits = [];
        Tags = null;
        PlayCount = 0;
        CommentCount = 0;
        LikeCount = 0;
        FavoriteCount = 0;
    }
}
