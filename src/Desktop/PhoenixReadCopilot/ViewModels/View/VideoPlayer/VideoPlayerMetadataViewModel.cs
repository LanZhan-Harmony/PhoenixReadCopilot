using CommunityToolkit.Mvvm.ComponentModel;
using Humanizer;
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
    public string DramaId { get; private set; } = string.Empty;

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
    public string DramaTitle =>
        DramaDetails?.Drama?.Title
        ?? AlbumDetails?.Album?.Title
        ?? CurrentShortVideo?.Title
        ?? Title;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOnlineMode))]
    [NotifyPropertyChangedFor(nameof(HasAuthor))]
    public partial bool IsLocalMode { get; set; }

    public bool IsOnlineMode => !IsLocalMode;

    [ObservableProperty]
    public partial Uri? CoverUri { get; set; }

    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Description { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PublishRelativeTime { get; set; } = string.Empty;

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
    public partial List<DramaCreditItemViewModel>? Credits { get; set; }

    public bool HasCredits => Credits is { Count: > 0 };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAuthor))]
    public partial string AuthorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Uri? AuthorAvatar { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AuthorFollowText))]
    public partial bool IsAuthorFollowed { get; set; }

    public bool HasAuthor => !IsLocalMode && !string.IsNullOrEmpty(AuthorName);

    public string AuthorFollowText =>
        IsAuthorFollowed ? Strings.Resources.Following : Strings.Resources.Follow;

    /// <summary>
    /// 初始化媒体上下文.
    /// </summary>
    public void BeginMediaContext(PlayableMedia playable)
    {
        CurrentMediaType = playable.Type;
        DramaId = playable.MediaId;
        LocalEntry = playable.LocalEntry;
        IsLocalMode = playable.LocalEntry is not null;
    }

    /// <summary>
    /// 应用传入的初始播放数据.
    /// </summary>
    public void ApplyInitialPlayableData(PlayableMedia playable)
    {
        if (playable.Drama is Drama drama)
        {
            ApplyDramaView(drama);
            return;
        }

        if (playable.VideoAlbum is VideoAlbum album)
        {
            ApplyVideoAlbumView(album);
            return;
        }

        if (playable.ShortVideo is ShortVideo sv)
        {
            CurrentShortVideo = sv;
            ApplyShortVideoView(sv);
            return;
        }

        Title = playable.Title;
        CoverUri = playable.CoverUri;
    }

    /// <summary>
    /// 应用短剧视图数据.
    /// </summary>
    public void ApplyDramaView(Drama drama)
    {
        DramaId = drama.Id;
        Title = drama.Title;
        Description = drama.Description;
        CoverUri = UriHelper.TryCreateAbsolute(drama.CoverUrl);
        PlayCount = drama.PlayCount;
        // 短剧整体无 LikeCount，单集赞数在分集加载/切换时从 Episode.LikeCount 填入
        FavoriteCount = drama.FavoriteCount;
        HeatCountText = FormatHelper.FormatCount(drama.Heat);

        PublishRelativeTime = DateTimeOffset
            .FromUnixTimeSeconds(drama.CreatedAtUnixSeconds)
            .ToLocalTime()
            .Humanize();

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
        DramaId = album.Id;
        Title = album.Title;
        Description = album.Description;
        CoverUri = UriHelper.TryCreateAbsolute(album.CoverUrl);
        HeatCountText = FormatHelper.FormatCount(album.Heat);
        PublishRelativeTime = DateTimeOffset
            .FromUnixTimeSeconds(album.CreatedAtUnixSeconds)
            .ToLocalTime()
            .Humanize();
    }

    /// <summary>
    /// 应用短视频视图数据.
    /// </summary>
    public void ApplyShortVideoView(ShortVideo video)
    {
        Title = video.Title;
        Description = video.Description;
        CoverUri = UriHelper.TryCreateAbsolute(video.CoverUrl);
        HeatCountText = string.Empty;
        PublishRelativeTime = DateTimeOffset
            .FromUnixTimeSeconds(video.CreatedAtUnixSeconds)
            .ToLocalTime()
            .Humanize();
        if (video.Author is { Name.Length: > 0 } author)
        {
            SetAuthorInfo(author);
        }

        // 合集和短视频不显示演职人员，仅展示作者栏
        Credits = null;
        ApplyShortVideoStats(video);
    }

    /// <summary>
    /// 应用短剧单集统计数据.
    /// </summary>
    public void ApplyDramaEpisodeStats(Episode episode)
    {
        LikeCount = episode.LikeCount;
        if (episode.CommentCount > 0)
        {
            CommentCount = episode.CommentCount;
        }
    }

    /// <summary>
    /// 应用短视频统计数据.
    /// </summary>
    public void ApplyShortVideoStats(ShortVideo video)
    {
        LikeCount = video.LikeCount;
        CommentCount = video.CommentCount;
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
        AuthorAvatar = UriHelper.TryCreateAbsolute(author.AvatarUrl);
        IsAuthorFollowed =
            !string.IsNullOrEmpty(author.Id) && _followService.IsFollowing(author.Id);
    }

    /// <summary>
    /// 更新短视频演职人员列表.
    /// </summary>
    public void ApplyCredits(IEnumerable<DramaCredit>? credits)
    {
        if (credits is null)
        {
            return;
        }

        List<DramaCreditItemViewModel> items =
        [
            .. credits.Select(c => new DramaCreditItemViewModel(c, _notificationService)),
        ];
        if (items.Count > 0)
        {
            Credits = items;
        }
    }

    /// <summary>
    /// 应用本地媒体元数据.
    /// </summary>
    public void ApplyLocalMetadata(LocalMediaMetadata meta)
    {
        Title = meta.Title;
        Description = meta.Description;
        AuthorName = meta.Author;
    }

    /// <summary>
    /// 重置全部元数据状态.
    /// </summary>
    public void Reset()
    {
        DramaId = string.Empty;
        CurrentVideoId = string.Empty;
        LocalEntry = null;
        IsLocalMode = false;
        DramaDetails = null;
        AlbumDetails = null;
        CurrentShortVideo = null;
        AlbumAuthor = null;
        Title = string.Empty;
        Description = string.Empty;
        CoverUri = null;
        HeatCountText = string.Empty;
        PublishRelativeTime = string.Empty;
        AuthorName = string.Empty;
        AuthorAvatar = null;
        IsAuthorFollowed = false;
        Credits = null;
        Tags = null;
        PlayCount = 0;
        CommentCount = 0;
        LikeCount = 0;
        FavoriteCount = 0;
    }
}
