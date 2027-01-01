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
            ? string.Format(Resources.NovelWordCountFormat, chapter.WordCount)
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
/// 小说改编作品（短剧/有声听书）卡片视图模型.
/// </summary>
internal sealed partial class NovelAdaptationItemViewModel : ViewModelBase
{
    private readonly Action<NovelAdaptationItemViewModel> _onOpen;

    public Drama? Drama { get; }
    public Audiobook? Audiobook { get; }
    public bool IsDrama => Drama is not null;
    public string IncognitoMenuText =>
        IsDrama ? Resources.PlayIncognito : Resources.ListenIncognito;
    public string Title { get; }
    public string Subtitle { get; }
    public Uri? CoverUri { get; }
    public double Score { get; }
    public string BadgeText { get; }

    public NovelAdaptationItemViewModel(
        NovelAdaptationItem item,
        Action<NovelAdaptationItemViewModel> onOpen
    )
    {
        _onOpen = onOpen;
        if (item.Value is Drama drama)
        {
            Drama = drama;
            Title = drama.Title;
            Subtitle = drama.Category;
            Score = drama.Score;
            CoverUri = UriHelper.TryCreateAbsolute(drama.CoverUrl);
            BadgeText = Resources.NovelDramaAdaptation;
        }
        else if (item.Value is Audiobook audiobook)
        {
            Audiobook = audiobook;
            Title = audiobook.Title;
            Subtitle = audiobook.Author.Name;
            Score = audiobook.Score;
            CoverUri = UriHelper.TryCreateAbsolute(audiobook.CoverUrl);
            BadgeText = Resources.NovelAudiobookAdaptation;
        }
        else
        {
            Title = string.Empty;
            Subtitle = string.Empty;
            BadgeText = string.Empty;
        }
    }

    [RelayCommand]
    private void Open() => _onOpen(this);

    [RelayCommand]
    private void OpenIncognito()
    {
        if (Drama is { Id.Length: > 0 } drama)
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(VideoPlayerPage),
                PlayableMedia.FromDrama(drama) with
                {
                    IsIncognito = true,
                }
            );
            return;
        }

        if (Audiobook is { Id.Length: > 0 } audiobook)
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(AudiobookPage),
                AudiobookNavigationArgs.FromAudiobook(audiobook, isIncognito: true)
            );
        }
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (Drama is { Id.Length: > 0 } drama)
        {
            new PlayerWindow().OpenPlayable(PlayableMedia.FromDrama(drama));
            return;
        }

        if (Audiobook is { Id.Length: > 0 } audiobook)
        {
            StandaloneWindow.OpenAudiobook(AudiobookNavigationArgs.FromAudiobook(audiobook));
        }
    }
}
