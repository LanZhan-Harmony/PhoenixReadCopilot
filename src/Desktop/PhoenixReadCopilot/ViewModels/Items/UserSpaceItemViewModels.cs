using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Humanizer;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Windows;
using Resources = PhoenixReadCopilot.Strings.Resources;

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
        episodeNumber is > 0
            ? HistoryProgressFormatter.FormatEpisode(
                episodeNumber.Value,
                Data.VideoCount,
                Data.Status
            )!
            : (
                LocalEntry is not null
                    ? FormatHelper.FormatPlural(
                        LocalEntry.AvailableItems.Count,
                        Resources.DownloadedEpisodeCountSingularFormat,
                        Resources.DownloadedEpisodeCountFormat
                    )
                    : (
                        Data.VideoCount > 0
                            ? FormatHelper.FormatPlural(
                                Data.VideoCount,
                                Resources.EpisodeCountCompactSingularFormat,
                                Resources.EpisodeCountCompactFormat
                            )
                            : Resources.VideoAlbum
                    )
            );
    public string AuthorName => Data.Author.Name;
    public string AuthorAvatarUrl => Data.Author.AvatarUrl;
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

    [RelayCommand]
    private void PlayIncognito()
    {
        PlayableMedia? playable = LocalEntry is not null
            ? PlayableMedia.FromLocalEntry(LocalEntry, resumeVideoId, resumePositionMs)
            : (
                !string.IsNullOrEmpty(Data.Id)
                    ? PlayableMedia.FromVideoAlbum(Data, resumeVideoId, resumePositionMs)
                    : null
            );
        if (playable is not null)
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(VideoPlayerPage),
                playable with
                {
                    IsIncognito = true,
                }
            );
        }
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        PlayableMedia? playable = LocalEntry is not null
            ? PlayableMedia.FromLocalEntry(LocalEntry, resumeVideoId, resumePositionMs)
            : (
                !string.IsNullOrEmpty(Data.Id)
                    ? PlayableMedia.FromVideoAlbum(Data, resumeVideoId, resumePositionMs)
                    : null
            );
        if (playable is not null)
        {
            new PlayerWindow().OpenPlayable(playable);
        }
    }

    [RelayCommand]
    private Task AddToViewLaterAsync() =>
        ItemServices.AddToViewLaterAsync(
            Data,
            ViewLaterType.VideoAlbum,
            Ioc.Default.GetRequiredService<ILogger<UserVideoAlbumItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Id, Title, CoverUri, PinType.VideoAlbum);
}

/// <summary>
/// 用户空间：独立短视频卡片视图模型.
/// </summary>
internal sealed partial class UserShortVideoItemViewModel(
    ShortVideo video,
    long? resumePositionMs = null,
    LocalLibraryEntry? localEntry = null,
    Func<UserShortVideoItemViewModel, IReadOnlyList<ShortVideo>>? getPlaylistVideos = null,
    string? badgeText = null
) : UserSpaceManageableItemViewModel
{
    public ShortVideo Data { get; } = video;
    public LocalLibraryEntry? LocalEntry { get; } = localEntry;
    public bool IsLocal => LocalEntry is not null;
    public string Id => Data.Id;
    public string Title => Data.Title;
    public Uri? CoverUri { get; } = UriHelper.TryCreateAbsolute(video.CoverUrl);
    public string BadgeText { get; } =
        badgeText
        ?? HistoryProgressFormatter.FormatShortVideoDuration(resumePositionMs, video.Duration);
    public string AuthorName => Data.Author.Name;
    public string AuthorAvatarUrl => Data.Author.AvatarUrl;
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

    [RelayCommand]
    private void PlayIncognito()
    {
        PlayableMedia? playable = LocalEntry is not null
            ? PlayableMedia.FromLocalEntry(LocalEntry, null, resumePositionMs)
            : (
                !string.IsNullOrEmpty(Id)
                    ? (
                        getPlaylistVideos?.Invoke(this) is { Count: > 0 } playlist
                            ? PlayableMedia.FromShortVideoPlaylist(Data, playlist, resumePositionMs)
                            : PlayableMedia.FromShortVideo(Data, resumePositionMs)
                    )
                    : null
            );
        if (playable is not null)
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(VideoPlayerPage),
                playable with
                {
                    IsIncognito = true,
                }
            );
        }
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        PlayableMedia? playable = LocalEntry is not null
            ? PlayableMedia.FromLocalEntry(LocalEntry, null, resumePositionMs)
            : (
                !string.IsNullOrEmpty(Id)
                    ? (
                        getPlaylistVideos?.Invoke(this) is { Count: > 0 } playlist
                            ? PlayableMedia.FromShortVideoPlaylist(Data, playlist, resumePositionMs)
                            : PlayableMedia.FromShortVideo(Data, resumePositionMs)
                    )
                    : null
            );
        if (playable is not null)
        {
            new PlayerWindow().OpenPlayable(playable);
        }
    }

    [RelayCommand]
    private Task AddToViewLaterAsync() =>
        ItemServices.AddToViewLaterAsync(
            Data,
            ViewLaterType.ShortVideo,
            Ioc.Default.GetRequiredService<ILogger<UserShortVideoItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Id, Title, CoverUri, PinType.ShortVideo);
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
    public string Title => !string.IsNullOrWhiteSpace(Data.Title) ? Data.Title : Data.Text;
    public Uri? CoverUri { get; } =
        localEntry is not null
            ? UriHelper.TryCreateAbsolute(localEntry.CoverPath)
            : UriHelper.TryCreateAbsolute(post.Images.FirstOrDefault()?.Url);
    public string AuthorName => Data.Author.Name;
    public string AuthorAvatarUrl => Data.Author.AvatarUrl;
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
            ItemServices.Navigation.NavigateToOver(typeof(PostPage), LocalEntry);
            return;
        }

        if (!string.IsNullOrEmpty(Data.Id))
        {
            ItemServices.Navigation.NavigateToOver(typeof(PostPage), Data);
        }
    }

    [RelayCommand]
    private void ViewIncognito()
    {
        if (LocalEntry is not null)
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(PostPage),
                new PostNavigationArgs(
                    LocalEntry.Metadata.MediaId,
                    Title,
                    LocalEntry: LocalEntry,
                    IsIncognito: true
                )
            );
            return;
        }

        if (!string.IsNullOrEmpty(Data.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(PostPage),
                PostNavigationArgs.FromPost(Data, isIncognito: true)
            );
        }
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (LocalEntry is not null)
        {
            StandaloneWindow.OpenPost(
                new PostNavigationArgs(LocalEntry.Metadata.MediaId, Title, LocalEntry: LocalEntry)
            );
            return;
        }

        if (!string.IsNullOrEmpty(Data.Id))
        {
            StandaloneWindow.OpenPost(PostNavigationArgs.FromPost(Data));
        }
    }

    [RelayCommand]
    private Task AddToViewLaterAsync() =>
        ItemServices.AddToViewLaterAsync(
            Data,
            ViewLaterType.Post,
            Ioc.Default.GetRequiredService<ILogger<UserPostItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Id, Title, CoverUri, PinType.Post);
}

/// <summary>
/// 用户空间：书籍（小说或漫画）展示卡片视图模型.
/// </summary>
internal sealed partial class UserBookItemViewModel : UserSpaceManageableItemViewModel
{
    private readonly int? _chapterNumber;
    private readonly LocalLibraryEntry? _localEntry;

    public BookHistoryItem Data { get; }
    public string Id { get; }
    public bool IsComic { get; }
    public string Title { get; }
    public Uri? CoverUri { get; }
    public string AuthorName { get; }
    public bool IsLocal => _localEntry is not null;
    public LocalLibraryEntry? LocalEntry => _localEntry;
    public string BadgeText { get; }
    public string Tag { get; }
    public double Score { get; }

    public UserBookItemViewModel(
        Novel novel,
        int? chapterNumber = null,
        bool hideScore = false,
        LocalLibraryEntry? localEntry = null
    )
    {
        _chapterNumber = chapterNumber;
        _localEntry = localEntry;
        Data = new BookHistoryItem(novel);
        Id = novel.Id;
        IsComic = false;
        Title = !string.IsNullOrWhiteSpace(novel.Title) ? novel.Title : novel.ShortTitle;
        CoverUri = UriHelper.TryCreateAbsolute(novel.CoverUrl);
        AuthorName = novel.Author.Name;
        Score = hideScore ? 0 : novel.Score;
        Tag = novel.Tags.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? string.Empty;
        BadgeText = localEntry is not null
            ? FormatHelper.FormatPlural(
                localEntry.AvailableItems.Count,
                Resources.NovelDownloadedChapterCountSingularFormat,
                Resources.NovelDownloadedChapterCountFormat
            )
            : (
                chapterNumber is > 0
                    ? HistoryProgressFormatter.FormatChapter(
                        chapterNumber.Value,
                        novel.ChapterCount,
                        novel.Status,
                        isComic: false
                    )!
                    : HistoryProgressFormatter.FormatBookStatusBadge(
                        novel.ChapterCount,
                        novel.StatusText,
                        isComic: false,
                        fallback: Resources.Novel
                    )
            );
    }

    public UserBookItemViewModel(
        Comic comic,
        int? chapterNumber = null,
        bool hideScore = false,
        LocalLibraryEntry? localEntry = null
    )
    {
        _chapterNumber = chapterNumber;
        _localEntry = localEntry;
        Data = new BookHistoryItem(comic);
        Id = comic.Id;
        IsComic = true;
        Title = !string.IsNullOrWhiteSpace(comic.Title) ? comic.Title : comic.ShortTitle;
        CoverUri = UriHelper.TryCreateAbsolute(comic.CoverUrl);
        AuthorName = comic.Author.Name;
        Score = hideScore ? 0 : comic.Score;
        Tag = comic.Tags.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? string.Empty;
        BadgeText = localEntry is not null
            ? FormatHelper.FormatPlural(
                localEntry.AvailableItems.Count,
                Resources.ComicDownloadedChapterCountSingularFormat,
                Resources.ComicDownloadedChapterCountFormat
            )
            : (
                chapterNumber is > 0
                    ? HistoryProgressFormatter.FormatChapter(
                        chapterNumber.Value,
                        comic.ChapterCount,
                        comic.Status,
                        isComic: true
                    )!
                    : HistoryProgressFormatter.FormatBookStatusBadge(
                        comic.ChapterCount,
                        comic.StatusText,
                        isComic: true,
                        fallback: Resources.Comic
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

        if (Data.Value is Novel novel && !string.IsNullOrWhiteSpace(novel.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(Pages.Overlay.NovelPage),
                NovelNavigationArgs.FromNovel(
                    novel,
                    initialChapterNumber: _chapterNumber,
                    localEntry: _localEntry,
                    preferSavedProgress: true
                )
            );
            return;
        }

        if (Data.Value is Comic comic && !string.IsNullOrWhiteSpace(comic.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(ComicPage),
                ComicNavigationArgs.FromComic(
                    comic,
                    initialChapterNumber: _chapterNumber,
                    localEntry: _localEntry,
                    preferSavedProgress: true
                )
            );
        }
    }

    [RelayCommand]
    private void ReadIncognito()
    {
        if (Data.Value is Novel novel && !string.IsNullOrWhiteSpace(novel.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(Pages.Overlay.NovelPage),
                NovelNavigationArgs.FromNovel(
                    novel,
                    initialChapterNumber: _chapterNumber,
                    isIncognito: true,
                    localEntry: _localEntry,
                    preferSavedProgress: true
                )
            );
            return;
        }

        if (Data.Value is Comic comic && !string.IsNullOrWhiteSpace(comic.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(ComicPage),
                ComicNavigationArgs.FromComic(
                    comic,
                    initialChapterNumber: _chapterNumber,
                    isIncognito: true,
                    localEntry: _localEntry,
                    preferSavedProgress: true
                )
            );
        }
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (Data.Value is Novel novel && !string.IsNullOrWhiteSpace(novel.Id))
        {
            StandaloneWindow.OpenNovel(
                NovelNavigationArgs.FromNovel(
                    novel,
                    initialChapterNumber: _chapterNumber,
                    localEntry: _localEntry,
                    preferSavedProgress: true
                )
            );
            return;
        }

        if (Data.Value is Comic comic && !string.IsNullOrWhiteSpace(comic.Id))
        {
            StandaloneWindow.OpenComic(
                ComicNavigationArgs.FromComic(
                    comic,
                    initialChapterNumber: _chapterNumber,
                    localEntry: _localEntry,
                    preferSavedProgress: true
                )
            );
        }
    }

    [RelayCommand]
    private Task AddToViewLaterAsync() =>
        ItemServices.AddToViewLaterAsync(
            Data,
            ViewLaterType.Book,
            Ioc.Default.GetRequiredService<ILogger<UserBookItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Id, Title, CoverUri, PinType.Book);
}

/// <summary>
/// 用户空间：有声听书展示卡片视图模型.
/// </summary>
internal sealed partial class UserAudiobookItemViewModel(
    Audiobook audiobook,
    int? chapterNumber = null,
    bool hideScore = false,
    LocalLibraryEntry? localEntry = null
) : UserSpaceManageableItemViewModel
{
    public Audiobook Data { get; } = audiobook;
    public LocalLibraryEntry? LocalEntry { get; } = localEntry;
    public string Id => Data.Id;
    public string Title => Data.Title;
    public Uri? CoverUri { get; } = UriHelper.TryCreateAbsolute(audiobook.CoverUrl);
    public string AuthorName => Data.Author.Name;
    public bool IsLocal => LocalEntry is not null;
    public double Score => hideScore ? 0 : Data.Score;
    public string Tag =>
        !string.IsNullOrWhiteSpace(Data.Category)
            ? Data.Category
            : (Data.Tags.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? string.Empty);
    public string BadgeText { get; } =
        chapterNumber is > 0
            ? HistoryProgressFormatter.FormatChapter(
                chapterNumber.Value,
                audiobook.ChapterCount,
                audiobook.Status,
                isComic: false
            )!
            : (
                localEntry is not null
                    ? FormatHelper.FormatPlural(
                        localEntry.AvailableItems.Count,
                        Resources.NovelDownloadedChapterCountSingularFormat,
                        Resources.NovelDownloadedChapterCountFormat
                    )
                    : HistoryProgressFormatter.FormatBookStatusBadge(
                        audiobook.ChapterCount,
                        audiobook.StatusText,
                        isComic: false,
                        fallback: Resources.Audiobook
                    )
            );

    [RelayCommand]
    private void Open()
    {
        if (TryToggleSelection())
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Data.Id))
        {
            return;
        }

        ItemServices.Navigation.NavigateToOver(
            typeof(AudiobookPage),
            AudiobookNavigationArgs.FromAudiobook(
                Data,
                initialChapterNumber: chapterNumber,
                localEntry: LocalEntry,
                preferSavedProgress: true
            )
        );
    }

    [RelayCommand]
    private void ListenIncognito()
    {
        if (string.IsNullOrWhiteSpace(Data.Id))
        {
            return;
        }

        ItemServices.Navigation.NavigateToOver(
            typeof(AudiobookPage),
            AudiobookNavigationArgs.FromAudiobook(
                Data,
                initialChapterNumber: chapterNumber,
                isIncognito: true,
                localEntry: LocalEntry,
                preferSavedProgress: true
            )
        );
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (string.IsNullOrWhiteSpace(Data.Id))
        {
            return;
        }

        StandaloneWindow.OpenAudiobook(
            AudiobookNavigationArgs.FromAudiobook(
                Data,
                initialChapterNumber: chapterNumber,
                localEntry: LocalEntry,
                preferSavedProgress: true
            )
        );
    }

    [RelayCommand]
    private Task AddToViewLaterAsync() =>
        ItemServices.AddToViewLaterAsync(
            Data,
            ViewLaterType.Audiobook,
            Ioc.Default.GetRequiredService<ILogger<UserAudiobookItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Id, Title, CoverUri, PinType.Audiobook);
}

internal static class HistoryProgressFormatter
{
    public static string? FormatLastWatched(long updatedAtUnixMilliseconds) =>
        updatedAtUnixMilliseconds > 0
            ? DateTimeOffset.FromUnixTimeMilliseconds(updatedAtUnixMilliseconds).Humanize()
            : null;

    public static string? FormatEpisode(
        int episodeNumber,
        int totalCount,
        ReleaseStatus releaseStatus = ReleaseStatus.Unknown
    )
    {
        if (episodeNumber <= 0)
        {
            return null;
        }

        if (totalCount <= 0)
        {
            return string.Format(Resources.EpisodeProgressFormat, episodeNumber);
        }

        string fmt =
            releaseStatus == ReleaseStatus.Ongoing
                ? Resources.EpisodeProgressOngoingWithTotalFormat
                : Resources.EpisodeProgressWithTotalFormat;
        return string.Format(fmt, episodeNumber, totalCount);
    }

    public static string? FormatChapter(
        int chapterNumber,
        int totalCount,
        ReleaseStatus status = ReleaseStatus.Unknown,
        bool isComic = false
    )
    {
        if (chapterNumber <= 0)
        {
            return null;
        }

        if (totalCount <= 0)
        {
            return string.Format(
                isComic ? Resources.ComicProgressFormat : Resources.ChapterProgressFormat,
                chapterNumber
            );
        }

        string fmt = isComic
            ? (
                status == ReleaseStatus.Ongoing
                    ? Resources.ComicProgressOngoingWithTotalFormat
                    : Resources.ComicProgressWithTotalFormat
            )
            : (
                status == ReleaseStatus.Ongoing
                    ? Resources.ChapterProgressOngoingWithTotalFormat
                    : Resources.ChapterProgressWithTotalFormat
            );
        return string.Format(fmt, chapterNumber, totalCount);
    }

    public static string FormatShortVideoDuration(long? resumePositionMs, TimeSpan totalDuration)
    {
        if (resumePositionMs is > 0)
        {
            string posText = FormatHelper.FormatDuration(
                TimeSpan.FromMilliseconds(resumePositionMs.Value)
            );
            return totalDuration > TimeSpan.Zero
                ? $"{posText}/{FormatHelper.FormatDuration(totalDuration)}"
                : posText;
        }

        return totalDuration > TimeSpan.Zero
            ? FormatHelper.FormatDuration(totalDuration)
            : string.Empty;
    }

    public static string FormatBookStatusBadge(
        int chapterCount,
        string? statusText,
        bool isComic,
        string fallback
    )
    {
        string? countText =
            chapterCount > 0
                ? FormatHelper.FormatPlural(
                    chapterCount,
                    isComic
                        ? Resources.ComicChapterCountCompactSingularFormat
                        : Resources.ChapterCountSingularFormat,
                    isComic
                        ? Resources.ComicChapterCountCompactFormat
                        : Resources.ChapterCountFormat
                )
                : null;
        bool hasStatus = !string.IsNullOrWhiteSpace(statusText);

        if (!string.IsNullOrEmpty(countText) && hasStatus)
        {
            return $"{countText} • {statusText}";
        }

        if (!string.IsNullOrEmpty(countText))
        {
            return countText;
        }

        return hasStatus ? statusText! : fallback;
    }

    public static string FormatBookCountBadge(
        int chapterCount,
        string? statusText,
        bool isComic,
        string fallback
    )
    {
        if (chapterCount > 0)
        {
            return FormatHelper.FormatPlural(
                chapterCount,
                isComic
                    ? Resources.ComicChapterCountCompactSingularFormat
                    : Resources.ChapterCountSingularFormat,
                isComic ? Resources.ComicChapterCountCompactFormat : Resources.ChapterCountFormat
            );
        }

        return !string.IsNullOrWhiteSpace(statusText) ? statusText : fallback;
    }
}
