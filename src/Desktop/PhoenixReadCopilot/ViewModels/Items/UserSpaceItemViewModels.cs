using CommunityToolkit.Mvvm.Input;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Strings;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 用户空间：视频合集卡片视图模型.
/// </summary>
internal sealed partial class UserVideoAlbumItemViewModel(
    VideoAlbum album,
    string? resumeVideoId = null,
    long? resumePositionMs = null,
    int? episodeNumber = null,
    LocalLibraryEntry? localEntry = null
) : UserSpaceManageableItemViewModel
{
    public VideoAlbum Data { get; } = album;
    public LocalLibraryEntry? LocalEntry { get; } = localEntry;
    public bool IsLocal => LocalEntry is not null;
    public string Id => Data.Id;
    public string Title => Data.Title;
    public Uri? CoverUri { get; } = UriHelper.TryCreateAbsolute(album.CoverUrl);
    public string BadgeText => Data.VideoCount > 0 ? string.Format(Resources.EpisodeCountCompactFormat, Data.VideoCount) : Resources.VideoAlbum;
    public string SecondaryText =>
        episodeNumber is > 0
            ? HistoryProgressFormatter.Format(episodeNumber.Value, Data.VideoCount, Resources.EpisodeCount)!
            : (
                !string.IsNullOrWhiteSpace(Data.Description)
                    ? Data.Description
                    : Resources.VideoAlbum
            );

    [RelayCommand]
    private void Play()
    {
        if (TryToggleSelection())
        {
            return;
        }

        if (LocalEntry is not null)
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(VideoPlayerPage),
                PlayableMedia.FromLocalEntry(LocalEntry, resumeVideoId, resumePositionMs)
            );
            return;
        }

        if (!string.IsNullOrEmpty(Data.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(VideoPlayerPage),
                PlayableMedia.FromVideoAlbum(Data, resumeVideoId, resumePositionMs)
            );
        }
    }
}

/// <summary>
/// 用户空间：独立短视频卡片视图模型.
/// </summary>
internal sealed partial class UserShortVideoItemViewModel(
    ShortVideo video,
    long? resumePositionMs = null,
    LocalLibraryEntry? localEntry = null
) : UserSpaceManageableItemViewModel
{
    public ShortVideo Data { get; } = video;
    public LocalLibraryEntry? LocalEntry { get; } = localEntry;
    public bool IsLocal => LocalEntry is not null;
    public string Id => !string.IsNullOrEmpty(Data.VideoId) ? Data.VideoId : Data.Id;
    public string Title => Data.Title;
    public Uri? CoverUri { get; } = UriHelper.TryCreateAbsolute(video.CoverUrl);
    public string DurationText =>
        Data.DurationSeconds > 0
            ? TimeSpan.FromSeconds(Data.DurationSeconds).ToString(@"mm\:ss")
            : Resources.ShortVideo;
    public string AuthorName => Data.Author.Name;
    public long LikeCount => Data.LikeCount;

    [RelayCommand]
    private void Play()
    {
        if (TryToggleSelection())
        {
            return;
        }

        if (LocalEntry is not null)
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(VideoPlayerPage),
                PlayableMedia.FromLocalEntry(LocalEntry, null, resumePositionMs)
            );
            return;
        }

        if (!string.IsNullOrEmpty(Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(VideoPlayerPage),
                PlayableMedia.FromShortVideo(Data, resumePositionMs)
            );
        }
    }
}

/// <summary>
/// 用户空间：图文帖子卡片视图模型.
/// </summary>
internal sealed partial class UserPostItemViewModel(Post post) : UserSpaceManageableItemViewModel
{
    public Post Data { get; } = post;
    public string Id => Data.Id;
    public string Title => !string.IsNullOrWhiteSpace(Data.Title) ? Data.Title : Data.PureText;
    public Uri? CoverUri { get; } = UriHelper.TryCreateAbsolute(post.Images.FirstOrDefault()?.Url);
    public string AuthorName => Data.Author.Name;
    public long LikeCount => Data.LikeCount;

    [RelayCommand]
    private void Open()
    {
        if (TryToggleSelection())
        {
            return;
        }

        if (!string.IsNullOrEmpty(Data.Id))
        {
            ItemServices.Navigation.NavigateToOver(typeof(ArticlePage), Data);
        }
    }
}

/// <summary>
/// 用户空间：书籍（小说或漫画）展示卡片视图模型.
/// </summary>
internal sealed partial class UserBookItemViewModel : UserSpaceManageableItemViewModel
{
    public string Id { get; }
    public bool IsComic { get; }
    public string Title { get; }
    public Uri? CoverUri { get; }
    public string Author { get; }
    public string BadgeText { get; }
    public string StatusText { get; }

    public UserBookItemViewModel(Novel novel, int? episodeNumber = null)
    {
        Id = novel.Id;
        IsComic = false;
        Title = !string.IsNullOrWhiteSpace(novel.Title) ? novel.Title : novel.ShortTitle;
        CoverUri = UriHelper.TryCreateAbsolute(novel.CoverUrl);
        Author = novel.Author;
        BadgeText = Resources.Novel;
        StatusText = episodeNumber is > 0
            ? HistoryProgressFormatter.Format(episodeNumber.Value, novel.SerialCount, Resources.ChapterUnit)!
            : (
                !string.IsNullOrWhiteSpace(novel.StatusText)
                    ? novel.StatusText
                    : (novel.SerialCount > 0 ? string.Format(Resources.ChapterCountFormat, novel.SerialCount) : Resources.Novel)
            );
    }

    public UserBookItemViewModel(Comic comic, int? episodeNumber = null)
    {
        Id = comic.Id;
        IsComic = true;
        Title = !string.IsNullOrWhiteSpace(comic.Title) ? comic.Title : comic.ShortTitle;
        CoverUri = UriHelper.TryCreateAbsolute(comic.CoverUrl);
        Author = comic.Author;
        BadgeText = Resources.Comic;
        StatusText = episodeNumber is > 0
            ? HistoryProgressFormatter.Format(episodeNumber.Value, comic.SerialCount, Resources.ChapterUnit)!
            : (
                !string.IsNullOrWhiteSpace(comic.StatusText)
                    ? comic.StatusText
                    : (comic.SerialCount > 0 ? string.Format(Resources.ComicEpisodeCountFormat, comic.SerialCount) : Resources.Comic)
            );
    }

    [RelayCommand]
    private void Open()
    {
        if (TryToggleSelection())
        {
            return;
        }

        ItemServices.Notification.ShowInAppNotification(
            Resources.UnsupportedContentTip,
            NotificationType.Information
        );
    }
}

/// <summary>
/// 用户空间：有声听书展示卡片视图模型.
/// </summary>
internal sealed partial class UserAudiobookItemViewModel(
    Audiobook audiobook,
    int? episodeNumber = null
) : UserSpaceManageableItemViewModel
{
    public Audiobook Data { get; } = audiobook;
    public string Id => Data.Id;
    public string Title => Data.Title;
    public Uri? CoverUri { get; } = UriHelper.TryCreateAbsolute(audiobook.CoverUrl);
    public string Author => Data.Author;
    public string CategoryOrCount =>
        episodeNumber is > 0
            ? HistoryProgressFormatter.Format(episodeNumber.Value, Data.SerialCount, Resources.ChapterUnit)!
            : (
                !string.IsNullOrWhiteSpace(Data.Category)
                    ? Data.Category
                    : (Data.SerialCount > 0 ? string.Format(Resources.EpisodeCountCompactFormat, Data.SerialCount) : Resources.Audiobook)
            );

    [RelayCommand]
    private void Open()
    {
        if (TryToggleSelection())
        {
            return;
        }

        ItemServices.Notification.ShowInAppNotification(
            Resources.UnsupportedContentTip,
            NotificationType.Information
        );
    }
}

internal static class HistoryProgressFormatter
{
    public static string? Format(int episodeNumber, int totalCount, string unit) =>
        episodeNumber > 0
            ? (
                totalCount > 0
                    ? $"{episodeNumber}{unit}/{totalCount}{unit}"
                    : $"{episodeNumber}{unit}"
            )
            : null;
}
