using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Humanizer;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Windows;
using Resources = PhoenixReadCopilot.Strings.Resources;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 小说目录章节条目视图模型.
/// </summary>
internal sealed partial class NovelChapterItemViewModel(
    NovelChapter chapter,
    int index,
    Action<NovelChapterItemViewModel> onSelect
) : ViewModelBase
{
    public NovelChapter Chapter { get; } = chapter;
    public int ChapterIndex { get; } = index;
    public string Id => Chapter.Id;
    public string DisplayTitle { get; } =
        NovelContentParser.FormatChapterDisplayTitle(chapter.ChapterNumber, chapter.Title);
    public string VolumeName => Chapter.VolumeName;
    public string WordCountText { get; } =
        chapter.WordCount > 0
            ? FormatHelper.FormatPlural(
                chapter.WordCount,
                Resources.WordCountCompactSingularFormat,
                Resources.WordCountCompactFormat
            )
            : string.Empty;

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    [RelayCommand]
    private void Select() => onSelect(this);
}

/// <summary>
/// 小说本地书签条目视图模型.
/// </summary>
internal sealed partial class NovelBookmarkItemViewModel(
    NovelBookmark bookmark,
    Action<NovelBookmarkItemViewModel> onSelect,
    Action<NovelBookmarkItemViewModel> onDelete
) : ViewModelBase
{
    public NovelBookmark Bookmark { get; } = bookmark;
    public string Id => Bookmark.Id;
    public string ChapterTitle => Bookmark.ChapterTitle;
    public string PreviewText => Bookmark.PreviewText;
    public string CreatedAtText { get; } =
        bookmark.CreatedAtUnixMilliseconds > 0
            ? DateTimeOffset.FromUnixTimeMilliseconds(bookmark.CreatedAtUnixMilliseconds).Humanize()
            : string.Empty;

    [RelayCommand]
    private void Select() => onSelect(this);

    [RelayCommand]
    private void Delete() => onDelete(this);
}

/// <summary>
/// 小说相关作品（同作者/都在读）卡片视图模型.
/// </summary>
internal sealed partial class NovelRelatedItemViewModel(Novel novel, Action<Novel> onOpen)
    : ViewModelBase
{
    public Novel Data { get; } = novel;
    public bool IsComic => false;
    public string Id => Data.Id;
    public string Title => !string.IsNullOrWhiteSpace(Data.Title) ? Data.Title : Data.ShortTitle;
    public string AuthorName => Data.Author.Name;
    public string Tag { get; } =
        !string.IsNullOrWhiteSpace(novel.Category)
            ? novel.Category
            : (novel.Tags.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? string.Empty);
    public Uri? CoverUri { get; } = UriHelper.TryCreateAbsolute(novel.CoverUrl);
    public double Score => Data.Score;
    public string BadgeText { get; } =
        HistoryProgressFormatter.FormatBookCountBadge(
            novel.ChapterCount,
            novel.StatusText,
            isComic: false,
            fallback: Resources.Novel
        );

    [RelayCommand]
    private void Open() => onOpen(Data);

    [RelayCommand]
    private void ReadIncognito()
    {
        if (!string.IsNullOrWhiteSpace(Data.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(Pages.Overlay.NovelPage),
                NovelNavigationArgs.FromNovel(Data, isIncognito: true)
            );
        }
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (!string.IsNullOrWhiteSpace(Data.Id))
        {
            StandaloneWindow.OpenNovel(NovelNavigationArgs.FromNovel(Data));
        }
    }

    [RelayCommand]
    private Task AddToViewLaterAsync() =>
        ItemServices.AddToViewLaterAsync(
            new BookHistoryItem(Data),
            ViewLaterType.Book,
            Ioc.Default.GetRequiredService<ILogger<NovelRelatedItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Id, Title, CoverUri, PinType.Book);
}

/// <summary>
/// 小说改编短剧卡片视图模型.
/// </summary>
internal sealed partial class NovelAdaptationDramaItemViewModel : ViewModelBase
{
    private readonly Action<Drama> _onOpen;

    public Drama Drama { get; }
    public string Id => Drama.Id;
    public string Title => Drama.Title;
    public Uri? CoverUri { get; }
    public string? Tag => Drama.Category;
    public double Score => Drama.Score;
    public int EpisodeCount => Drama.EpisodeCount;
    public string BadgeText { get; }
    public long PlayCount => Drama.PlayCount;
    public bool IsUpcoming => Drama.Status == ReleaseStatus.Upcoming;
    public bool HasTrailers => Drama.TrailerVideoIds is { Count: > 0 };

    public NovelAdaptationDramaItemViewModel(Drama drama, Action<Drama> onOpen)
    {
        Drama = drama;
        _onOpen = onOpen;
        CoverUri = UriHelper.TryCreateAbsolute(drama.CoverUrl);
        BadgeText =
            EpisodeCount > 0
                ? FormatHelper.FormatPlural(
                    EpisodeCount,
                    Resources.EpisodeCountSingularFormat,
                    Resources.EpisodeCountFormat
                )
                : Resources.NovelDramaAdaptation;
    }

    [RelayCommand]
    private void Open() => _onOpen(Drama);

    [RelayCommand]
    private void PlayTrailers()
    {
        if (!HasTrailers)
        {
            return;
        }

        PlayableMedia playable = PlayableMedia.FromTrailers(Drama);
        if (ItemServices.Settings.DefaultPlayerDisplayMode == PlayerDisplayMode.NewWindow)
        {
            new PlayerWindow().OpenPlayable(playable);
            return;
        }

        ItemServices.Navigation.NavigateToOver(typeof(VideoPlayerPage), playable);
    }

    [RelayCommand]
    private void PlayIncognito()
    {
        if (string.IsNullOrEmpty(Drama.Id))
        {
            return;
        }

        PlayableMedia playable = PlayableMedia.FromDrama(Drama) with { IsIncognito = true };
        if (ItemServices.Settings.DefaultPlayerDisplayMode == PlayerDisplayMode.NewWindow)
        {
            new PlayerWindow().OpenPlayable(playable);
            return;
        }

        ItemServices.Navigation.NavigateToOver(typeof(VideoPlayerPage), playable);
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (!string.IsNullOrEmpty(Drama.Id))
        {
            new PlayerWindow().OpenPlayable(PlayableMedia.FromDrama(Drama));
        }
    }

    [RelayCommand]
    private Task AddToViewLaterAsync() =>
        ItemServices.AddToViewLaterAsync(
            Drama,
            ViewLaterType.Drama,
            Ioc.Default.GetRequiredService<ILogger<NovelAdaptationDramaItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Id, Title, CoverUri, PinType.Drama);
}

/// <summary>
/// 小说改编有声听书卡片视图模型.
/// </summary>
internal sealed partial class NovelAdaptationAudiobookItemViewModel : ViewModelBase
{
    private readonly Action<Audiobook> _onOpen;

    public Audiobook Audiobook { get; }
    public string Id => Audiobook.Id;
    public string Title => Audiobook.Title;
    public string AuthorName => Audiobook.Author.Name;
    public double Score => Audiobook.Score;
    public Uri? CoverUri { get; }
    public string BadgeText { get; }

    public NovelAdaptationAudiobookItemViewModel(Audiobook audiobook, Action<Audiobook> onOpen)
    {
        Audiobook = audiobook;
        _onOpen = onOpen;
        CoverUri = UriHelper.TryCreateAbsolute(audiobook.CoverUrl);
        BadgeText = HistoryProgressFormatter.FormatBookCountBadge(
            audiobook.ChapterCount,
            audiobook.StatusText,
            isComic: false,
            fallback: Resources.Audiobook
        );
    }

    [RelayCommand]
    private void Open() => _onOpen(Audiobook);

    [RelayCommand]
    private void ListenIncognito()
    {
        if (!string.IsNullOrWhiteSpace(Audiobook.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(AudiobookPage),
                AudiobookNavigationArgs.FromAudiobook(Audiobook, isIncognito: true)
            );
        }
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (!string.IsNullOrWhiteSpace(Audiobook.Id))
        {
            StandaloneWindow.OpenAudiobook(AudiobookNavigationArgs.FromAudiobook(Audiobook));
        }
    }

    [RelayCommand]
    private Task AddToViewLaterAsync() =>
        ItemServices.AddToViewLaterAsync(
            Audiobook,
            ViewLaterType.Audiobook,
            Ioc.Default.GetRequiredService<ILogger<NovelAdaptationAudiobookItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Id, Title, CoverUri, PinType.Audiobook);
}
