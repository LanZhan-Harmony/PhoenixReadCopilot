using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Humanizer;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Windows;
using Resources = PhoenixReadCopilot.Strings.Resources;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 漫画目录话次条目视图模型.
/// </summary>
internal sealed partial class ComicChapterItemViewModel(
    ComicChapter chapter,
    int index,
    Action<ComicChapterItemViewModel> onSelect
) : ViewModelBase
{
    public ComicChapter Chapter { get; } = chapter;
    public int ChapterIndex { get; } = index;
    public string Id => Chapter.Id;
    public string DisplayTitle { get; } =
        NovelContentParser.FormatChapterDisplayTitle(chapter.ChapterNumber, chapter.Title);
    public string VolumeName => Chapter.VolumeName;

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    [ObservableProperty]
    public partial Uri? ThumbnailUri { get; set; }

    [ObservableProperty]
    public partial bool ShowThumbnail { get; set; } = true;

    [RelayCommand]
    private void Select() => onSelect(this);
}

/// <summary>
/// 漫画本地书签条目视图模型.
/// </summary>
internal sealed partial class ComicBookmarkItemViewModel(
    ComicBookmark bookmark,
    Action<ComicBookmarkItemViewModel> onSelect,
    Action<ComicBookmarkItemViewModel> onDelete
) : ViewModelBase
{
    public ComicBookmark Bookmark { get; } = bookmark;
    public string Id => Bookmark.Id;
    public string ChapterTitle => Bookmark.ChapterTitle;
    public string PageText { get; } =
        bookmark.ImageCount > 0
            ? string.Format(
                Resources.ComicPageIndexFormat,
                bookmark.ImageIndex + 1,
                bookmark.ImageCount
            )
            : string.Empty;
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
/// 漫画推荐卡片视图模型.
/// </summary>
internal sealed partial class ComicRelatedItemViewModel(Comic comic, Action<Comic> onOpen)
    : ViewModelBase
{
    public Comic Data { get; } = comic;
    public bool IsComic => true;
    public string Id => Data.Id;
    public string Title => !string.IsNullOrWhiteSpace(Data.Title) ? Data.Title : Data.ShortTitle;
    public string AuthorName => Data.Author.Name;
    public string Tag { get; } =
        !string.IsNullOrWhiteSpace(comic.Category)
            ? comic.Category
            : (comic.Tags.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? string.Empty);
    public Uri? CoverUri { get; } = UriHelper.TryCreateAbsolute(comic.CoverUrl);
    public double Score => Data.Score;
    public string BadgeText { get; } =
        HistoryProgressFormatter.FormatBookCountBadge(
            comic.ChapterCount,
            comic.StatusText,
            isComic: true,
            fallback: Resources.Comic
        );

    [RelayCommand]
    private void Open() => onOpen(Data);

    [RelayCommand]
    private void ReadIncognito()
    {
        if (!string.IsNullOrWhiteSpace(Data.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(ComicPage),
                ComicNavigationArgs.FromComic(Data, isIncognito: true)
            );
        }
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (!string.IsNullOrWhiteSpace(Data.Id))
        {
            StandaloneWindow.OpenComic(ComicNavigationArgs.FromComic(Data));
        }
    }

    [RelayCommand]
    private Task AddToViewLaterAsync() =>
        ItemServices.AddToViewLaterAsync(
            new BookHistoryItem(Data),
            ViewLaterType.Book,
            Ioc.Default.GetRequiredService<ILogger<ComicRelatedItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Id, Title, CoverUri, PinType.Book);
}
