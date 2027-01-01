using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 漫画右栏分区契约.
/// </summary>
internal interface IComicSectionViewModel
{
    ComicSectionType SectionType { get; }
    string Title { get; }
}

/// <summary>
/// 漫画目录分区视图模型（默认展示每话缩略图）.
/// </summary>
internal sealed partial class ComicCatalogSectionViewModel(Action<int> onSelectChapterIndex)
    : ViewModelBase,
        IComicSectionViewModel
{
    private readonly List<ComicChapterItemViewModel> _allItems = [];
    private string _currentChapterId = string.Empty;
    private bool _showThumbnails = true;

    public ComicSectionType SectionType => ComicSectionType.Catalog;
    public string Title => Resources.ComicCatalog;

    public ObservableCollection<ComicChapterItemViewModel> Items { get; } = [];

    public List<string> SortOptions { get; } =
    [Resources.NovelAscendingOrder, Resources.NovelReverseOrder];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedSortIndex))]
    public partial bool IsDescending { get; set; }

    public int SelectedSortIndex
    {
        get => IsDescending ? 1 : 0;
        set
        {
            if (value is not (0 or 1))
            {
                return;
            }

            IsDescending = value == 1;
        }
    }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; } = true;

    public event EventHandler<ComicChapterItemViewModel>? LocateRequested;

    public void SetChapters(
        IReadOnlyList<ComicChapter> chapters,
        string currentChapterId,
        bool showThumbnails
    )
    {
        _showThumbnails = showThumbnails;
        _allItems.Clear();
        for (int i = 0; i < chapters.Count; i++)
        {
            ComicChapter ch = chapters[i];
            _allItems.Add(
                new ComicChapterItemViewModel(ch, i, item =>
                    onSelectChapterIndex(item.ChapterIndex)
                )
                {
                    IsCurrent = string.Equals(ch.Id, currentChapterId, StringComparison.Ordinal),
                    ShowThumbnail = showThumbnails,
                }
            );
        }

        _currentChapterId = currentChapterId;
        RebuildItems();
    }

    public void ApplyThumbnails(IReadOnlyDictionary<string, string> thumbnailMap)
    {
        foreach (ComicChapterItemViewModel item in _allItems)
        {
            if (thumbnailMap.TryGetValue(item.Id, out string? url))
            {
                item.ThumbnailUri = UriHelper.TryCreateAbsolute(url);
            }
        }
    }

    public void SetShowThumbnails(bool showThumbnails)
    {
        _showThumbnails = showThumbnails;
        foreach (ComicChapterItemViewModel item in _allItems)
        {
            item.ShowThumbnail = showThumbnails;
        }
    }

    public void UpdateCurrentChapter(string chapterId)
    {
        _currentChapterId = chapterId;
        foreach (ComicChapterItemViewModel item in _allItems)
        {
            item.IsCurrent = string.Equals(item.Id, chapterId, StringComparison.Ordinal);
        }
    }

    partial void OnIsDescendingChanged(bool value) => RebuildItems();

    [RelayCommand]
    private void LocateCurrent()
    {
        ComicChapterItemViewModel? target = Items.FirstOrDefault(x =>
            string.Equals(x.Id, _currentChapterId, StringComparison.Ordinal)
        );
        if (target is not null)
        {
            LocateRequested?.Invoke(this, target);
        }
    }

    private void RebuildItems()
    {
        Items.Clear();
        IEnumerable<ComicChapterItemViewModel> ordered = IsDescending
            ? _allItems.AsEnumerable().Reverse()
            : _allItems;
        foreach (ComicChapterItemViewModel item in ordered)
        {
            item.ShowThumbnail = _showThumbnails;
            Items.Add(item);
        }

        IsEmpty = Items.Count == 0;
    }
}

/// <summary>
/// 漫画详情分区视图模型（对齐 NovelInfoSection 布局）.
/// </summary>
internal sealed partial class ComicInfoSectionViewModel(
    Func<Task> onToggleFavoriteAsync,
    Func<Task> onSwitchToOnlineAsync
) : ViewModelBase, IComicSectionViewModel
{
    public ComicSectionType SectionType => ComicSectionType.Detail;
    public string Title => Resources.ComicDetail;

    public ObservableCollection<string> Tags { get; } = [];

    [ObservableProperty]
    public partial string ComicTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AuthorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AuthorDescription { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CopyrightOwner { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasCopyrightOwner { get; set; }

    [ObservableProperty]
    public partial long CreatedAtUnixSeconds { get; set; }

    [ObservableProperty]
    public partial long UpdatedAtUnixSeconds { get; set; }

    [ObservableProperty]
    public partial string Description { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Uri? CoverUri { get; set; }

    [ObservableProperty]
    public partial double Score { get; set; }

    [ObservableProperty]
    public partial long ActiveReaderCount { get; set; }

    [ObservableProperty]
    public partial long TotalReadCount { get; set; }

    [ObservableProperty]
    public partial long FavoriteCount { get; set; }

    [ObservableProperty]
    public partial int ChapterCount { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsFavorited { get; set; }

    [ObservableProperty]
    public partial bool IsFavoriteBusy { get; set; }

    [ObservableProperty]
    public partial bool IsLocalMode { get; set; }

    [ObservableProperty]
    public partial bool CanSwitchToOnlineReading { get; set; }

    [ObservableProperty]
    public partial bool IsCheckingOnlineReading { get; set; }

    [ObservableProperty]
    public partial bool HasAuthor { get; set; }

    public ComicDetails? DownloadDetails { get; set; }
    public ComicChapter? CurrentDownloadChapter { get; set; }

    public void ApplyComic(Comic comic)
    {
        ComicTitle = !string.IsNullOrWhiteSpace(comic.Title) ? comic.Title : comic.ShortTitle;
        AuthorName = comic.Author.Name;
        AuthorDescription = comic.Author.Description;
        HasAuthor = !string.IsNullOrWhiteSpace(AuthorName);
        CopyrightOwner = comic.CopyrightOwner?.Trim() ?? string.Empty;
        HasCopyrightOwner = !string.IsNullOrWhiteSpace(CopyrightOwner);
        CreatedAtUnixSeconds = comic.CreatedAtUnixSeconds;
        UpdatedAtUnixSeconds = comic.UpdatedAtUnixSeconds;
        Description = !string.IsNullOrWhiteSpace(comic.Description)
            ? comic.Description.Trim()
            : Resources.ComicNoDescription;
        CoverUri = UriHelper.TryCreateAbsolute(comic.CoverUrl);
        Score = comic.Score;
        ActiveReaderCount = comic.ActiveReaderCount;
        TotalReadCount = comic.TotalReadCount;
        FavoriteCount = comic.FavoriteCount;
        ChapterCount = comic.ChapterCount;
        StatusText = comic.StatusText;

        Tags.Clear();
        HashSet<string> seen = [with(StringComparer.OrdinalIgnoreCase)];
        if (!string.IsNullOrWhiteSpace(comic.Category) && seen.Add(comic.Category.Trim()))
        {
            Tags.Add(comic.Category.Trim());
        }

        foreach (string tag in comic.Tags)
        {
            string trimmed = tag?.Trim() ?? string.Empty;
            if (trimmed.Length > 0 && seen.Add(trimmed))
            {
                Tags.Add(trimmed);
            }
        }
    }

    public void Reset()
    {
        ComicTitle = string.Empty;
        AuthorName = string.Empty;
        AuthorDescription = string.Empty;
        HasAuthor = false;
        CopyrightOwner = string.Empty;
        HasCopyrightOwner = false;
        CreatedAtUnixSeconds = 0;
        UpdatedAtUnixSeconds = 0;
        Description = string.Empty;
        CoverUri = null;
        Score = 0;
        ActiveReaderCount = 0;
        TotalReadCount = 0;
        FavoriteCount = 0;
        ChapterCount = 0;
        StatusText = string.Empty;
        Tags.Clear();
        IsFavorited = false;
        IsFavoriteBusy = false;
        IsLocalMode = false;
        CanSwitchToOnlineReading = false;
        IsCheckingOnlineReading = false;
        DownloadDetails = null;
        CurrentDownloadChapter = null;
    }

    [RelayCommand]
    private async Task ToggleFavoriteAsync()
    {
        if (IsFavoriteBusy)
        {
            return;
        }

        IsFavoriteBusy = true;
        try
        {
            await onToggleFavoriteAsync();
        }
        finally
        {
            IsFavoriteBusy = false;
        }
    }

    [RelayCommand]
    private async Task SwitchToOnlineReadingAsync()
    {
        if (!IsLocalMode || IsCheckingOnlineReading)
        {
            return;
        }

        IsCheckingOnlineReading = true;
        try
        {
            await onSwitchToOnlineAsync();
        }
        finally
        {
            IsCheckingOnlineReading = false;
        }
    }
}

/// <summary>
/// 漫画本地书签分区视图模型.
/// </summary>
internal sealed partial class ComicBookmarkSectionViewModel(
    Action<ComicBookmark> onJump,
    Func<ComicBookmark, Task> onDeleteAsync
) : ViewModelBase, IComicSectionViewModel
{
    public ComicSectionType SectionType => ComicSectionType.Bookmark;
    public string Title => Resources.ComicBookmark;

    public ObservableCollection<ComicBookmarkItemViewModel> Items { get; } = [];

    [ObservableProperty]
    public partial bool IsEmpty { get; set; } = true;

    public void SetBookmarks(IReadOnlyList<ComicBookmark> bookmarks)
    {
        Items.Clear();
        foreach (ComicBookmark bookmark in bookmarks)
        {
            Items.Add(
                new ComicBookmarkItemViewModel(
                    bookmark,
                    vm => onJump(vm.Bookmark),
                    vm => _ = onDeleteAsync(vm.Bookmark)
                )
            );
        }

        IsEmpty = Items.Count == 0;
    }
}

/// <summary>
/// 漫画推荐列表分区视图模型.
/// </summary>
internal sealed partial class ComicRecommendedSectionViewModel(Action<Comic> onOpenComic)
    : ViewModelBase,
        IComicSectionViewModel
{
    public ComicSectionType SectionType => ComicSectionType.Recommended;
    public string Title => Resources.ComicRecommended;

    public ObservableCollection<ComicRelatedItemViewModel> Items { get; } = [];

    [ObservableProperty]
    public partial bool IsEmpty { get; set; } = true;

    public void SetComics(IReadOnlyList<Comic> comics)
    {
        Items.Clear();
        foreach (Comic comic in comics)
        {
            if (!string.IsNullOrWhiteSpace(comic.Id))
            {
                Items.Add(new ComicRelatedItemViewModel(comic, onOpenComic));
            }
        }

        IsEmpty = Items.Count == 0;
    }

    public void Clear()
    {
        Items.Clear();
        IsEmpty = true;
    }
}

/// <summary>
/// 漫画相关原著小说列表分区视图模型（点击直接打开 NovelPage）.
/// </summary>
internal sealed partial class ComicRelatedNovelSectionViewModel(Action<Novel> onOpenNovel)
    : ViewModelBase,
        IComicSectionViewModel
{
    public ComicSectionType SectionType => ComicSectionType.RelatedNovel;
    public string Title => Resources.ComicRelatedNovel;

    public ObservableCollection<NovelRelatedItemViewModel> Items { get; } = [];

    [ObservableProperty]
    public partial bool IsEmpty { get; set; } = true;

    public void SetNovels(IReadOnlyList<Novel> novels)
    {
        Items.Clear();
        foreach (Novel novel in novels)
        {
            if (!string.IsNullOrWhiteSpace(novel.Id))
            {
                Items.Add(new NovelRelatedItemViewModel(novel, onOpenNovel));
            }
        }

        IsEmpty = Items.Count == 0;
    }

    public void Clear()
    {
        Items.Clear();
        IsEmpty = true;
    }
}
