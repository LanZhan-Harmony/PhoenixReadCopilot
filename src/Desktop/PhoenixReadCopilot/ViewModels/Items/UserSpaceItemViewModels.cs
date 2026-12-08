using CommunityToolkit.Mvvm.Input;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Helpers;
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
    public string BadgeText =>
        Data.VideoCount > 0
            ? FormatHelper.FormatPlural(
                Data.VideoCount,
                Resources.EpisodeCountCompactSingularFormat,
                Resources.EpisodeCountCompactFormat
            )
            : Resources.VideoAlbum;
    public string SecondaryText =>
        episodeNumber is > 0
            ? HistoryProgressFormatter.FormatEpisode(episodeNumber.Value, Data.VideoCount)!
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
    LocalLibraryEntry? localEntry = null,
    Func<UserShortVideoItemViewModel, IReadOnlyList<ShortVideo>>? getPlaylistVideos = null
) : UserSpaceManageableItemViewModel
{
    public ShortVideo Data { get; } = video;
    public LocalLibraryEntry? LocalEntry { get; } = localEntry;
    public bool IsLocal => LocalEntry is not null;
    public string Id => !string.IsNullOrEmpty(Data.VideoId) ? Data.VideoId : Data.Id;
    public string Title => Data.Title;
    public Uri? CoverUri { get; } = UriHelper.TryCreateAbsolute(video.CoverUrl);
    public string DurationText =>
        Data.Duration > TimeSpan.Zero ? Data.Duration.ToString(@"mm\:ss") : Resources.ShortVideo;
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
            PlayableMedia playable = getPlaylistVideos?.Invoke(this) is { Count: > 0 } playlist
                ? PlayableMedia.FromShortVideoPlaylist(Data, playlist, resumePositionMs)
                : PlayableMedia.FromShortVideo(Data, resumePositionMs);
            ItemServices.Navigation.NavigateToOver(typeof(VideoPlayerPage), playable);
        }
    }
}

/// <summary>
/// 用户空间：图文帖子卡片视图模型.
/// </summary>
internal sealed partial class UserPostItemViewModel(Post post, LocalLibraryEntry? localEntry = null)
    : UserSpaceManageableItemViewModel
{
    public Post Data { get; } = post;
    public LocalLibraryEntry? LocalEntry { get; } = localEntry;
    public bool IsLocal => LocalEntry is not null;
    public string Id => Data.Id;
    public string Title => !string.IsNullOrWhiteSpace(Data.Title) ? Data.Title : Data.PureText;
    public Uri? CoverUri { get; } =
        localEntry is not null
            ? UriHelper.TryCreateAbsolute(localEntry.CoverPath)
            : UriHelper.TryCreateAbsolute(post.Images.FirstOrDefault()?.Url);
    public string AuthorName => Data.Author.Name;
    public long LikeCount => Data.LikeCount;

    [RelayCommand]
    private void Open()
    {
        if (TryToggleSelection())
        {
            return;
        }

        if (LocalEntry is not null)
        {
            ItemServices.Navigation.NavigateToOver(typeof(ArticlePage), LocalEntry);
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
            ? HistoryProgressFormatter.FormatChapter(episodeNumber.Value, novel.SerialCount)!
            : (
                !string.IsNullOrWhiteSpace(novel.StatusText)
                    ? novel.StatusText
                    : (
                        novel.SerialCount > 0
                            ? FormatHelper.FormatPlural(
                                novel.SerialCount,
                                Resources.ChapterCountSingularFormat,
                                Resources.ChapterCountFormat
                            )
                            : Resources.Novel
                    )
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
            ? HistoryProgressFormatter.FormatChapter(episodeNumber.Value, comic.SerialCount)!
            : (
                !string.IsNullOrWhiteSpace(comic.StatusText)
                    ? comic.StatusText
                    : (
                        comic.SerialCount > 0
                            ? FormatHelper.FormatPlural(
                                comic.SerialCount,
                                Resources.ComicEpisodeCountSingularFormat,
                                Resources.ComicEpisodeCountFormat
                            )
                            : Resources.Comic
                    )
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
            ? HistoryProgressFormatter.FormatChapter(episodeNumber.Value, Data.SerialCount)!
            : (
                !string.IsNullOrWhiteSpace(Data.Category)
                    ? Data.Category
                    : (
                        Data.SerialCount > 0
                            ? FormatHelper.FormatPlural(
                                Data.SerialCount,
                                Resources.EpisodeCountCompactSingularFormat,
                                Resources.EpisodeCountCompactFormat
                            )
                            : Resources.Audiobook
                    )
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
    public static string? FormatEpisode(int episodeNumber, int totalCount) =>
        episodeNumber > 0
            ? (
                totalCount > 0
                    ? string.Format(
                        Resources.EpisodeProgressWithTotalFormat,
                        episodeNumber,
                        totalCount
                    )
                    : string.Format(Resources.EpisodeProgressFormat, episodeNumber)
            )
            : null;

    public static string? FormatChapter(int chapterNumber, int totalCount) =>
        chapterNumber > 0
            ? (
                totalCount > 0
                    ? string.Format(
                        Resources.ChapterProgressWithTotalFormat,
                        chapterNumber,
                        totalCount
                    )
                    : string.Format(Resources.ChapterProgressFormat, chapterNumber)
            )
            : null;
}
