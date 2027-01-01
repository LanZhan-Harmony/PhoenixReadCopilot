using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 小说右栏分区契约.
/// </summary>
internal interface INovelSectionViewModel
{
    NovelSectionType SectionType { get; }
    string Title { get; }
}

/// <summary>
/// 小说目录分区视图模型.
/// </summary>
internal sealed partial class NovelCatalogSectionViewModel(Action<int> onSelectChapterIndex)
    : ViewModelBase,
        INovelSectionViewModel
{
    private readonly List<NovelChapterItemViewModel> _allItems = [];
    private string _currentChapterId = string.Empty;

    public NovelSectionType SectionType => NovelSectionType.Catalog;
    public string Title => Resources.NovelCatalog;

    public ObservableCollection<NovelChapterItemViewModel> Items { get; } = [];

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

    public event EventHandler<NovelChapterItemViewModel>? LocateRequested;

    public void SetChapters(IReadOnlyList<NovelChapter> chapters, string currentChapterId)
    {
        _allItems.Clear();
        for (int i = 0; i < chapters.Count; i++)
        {
            NovelChapter ch = chapters[i];
            _allItems.Add(
                new NovelChapterItemViewModel(ch, i, item =>
                    onSelectChapterIndex(item.ChapterIndex)
                )
                {
                    IsCurrent = string.Equals(ch.Id, currentChapterId, StringComparison.Ordinal),
                }
            );
        }

        _currentChapterId = currentChapterId;
        RebuildItems();
    }

    public void UpdateCurrentChapter(string chapterId)
    {
        _currentChapterId = chapterId;
        foreach (NovelChapterItemViewModel item in _allItems)
        {
            item.IsCurrent = string.Equals(item.Id, chapterId, StringComparison.Ordinal);
        }
    }

    partial void OnIsDescendingChanged(bool value) => RebuildItems();

    [RelayCommand]
    private void LocateCurrent()
    {
        NovelChapterItemViewModel? target = Items.FirstOrDefault(x =>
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
        IEnumerable<NovelChapterItemViewModel> ordered = IsDescending
            ? _allItems.AsEnumerable().Reverse()
            : _allItems;
        foreach (NovelChapterItemViewModel item in ordered)
        {
            Items.Add(item);
        }

        IsEmpty = Items.Count == 0;
    }
}

/// <summary>
/// 小说详情分区视图模型（对齐 VideoInfoSection / VideoStatControl 布局）.
/// </summary>
internal sealed partial class NovelInfoSectionViewModel(
    Func<Task> onToggleFavoriteAsync,
    Func<Task> onSwitchToOnlineAsync
) : ViewModelBase, INovelSectionViewModel
{
    public NovelSectionType SectionType => NovelSectionType.Detail;
    public string Title => Resources.NovelDetail;

    public ObservableCollection<string> Tags { get; } = [];

    [ObservableProperty]
    public partial string BookTitle { get; set; } = string.Empty;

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
    public partial long WordCount { get; set; }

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

    public NovelDetails? DownloadDetails { get; set; }
    public NovelChapter? CurrentDownloadChapter { get; set; }

    public void ApplyNovel(Novel novel)
    {
        BookTitle = !string.IsNullOrWhiteSpace(novel.Title) ? novel.Title : novel.ShortTitle;
        AuthorName = novel.Author.Name;
        AuthorDescription = novel.Author.Description;
        HasAuthor = !string.IsNullOrWhiteSpace(AuthorName);
        CopyrightOwner = novel.CopyrightOwner?.Trim() ?? string.Empty;
        HasCopyrightOwner = !string.IsNullOrWhiteSpace(CopyrightOwner);
        CreatedAtUnixSeconds = novel.CreatedAtUnixSeconds;
        UpdatedAtUnixSeconds = novel.UpdatedAtUnixSeconds;
        Description = !string.IsNullOrWhiteSpace(novel.Description)
            ? novel.Description.Trim()
            : Resources.NovelNoDescription;
        CoverUri = Uri.TryCreate(novel.CoverUrl, UriKind.Absolute, out Uri? uri) ? uri : null;
        Score = novel.Score;
        ActiveReaderCount = novel.ActiveReaderCount;
        TotalReadCount = novel.TotalReadCount;
        FavoriteCount = novel.FavoriteCount;
        WordCount = novel.WordCount;
        ChapterCount = novel.ChapterCount;
        StatusText = novel.StatusText;

        Tags.Clear();
        HashSet<string> seen = [with(StringComparer.OrdinalIgnoreCase)];
        if (!string.IsNullOrWhiteSpace(novel.Category) && seen.Add(novel.Category.Trim()))
        {
            Tags.Add(novel.Category.Trim());
        }

        foreach (string tag in novel.Tags)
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
        BookTitle = string.Empty;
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
        WordCount = 0;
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
/// 小说本地书签分区视图模型.
/// </summary>
internal sealed partial class NovelBookmarkSectionViewModel(
    Action<NovelBookmark> onJump,
    Func<NovelBookmark, Task> onDeleteAsync
) : ViewModelBase, INovelSectionViewModel
{
    public NovelSectionType SectionType => NovelSectionType.Bookmark;
    public string Title => Resources.NovelBookmark;

    public ObservableCollection<NovelBookmarkItemViewModel> Items { get; } = [];

    [ObservableProperty]
    public partial bool IsEmpty { get; set; } = true;

    public void SetBookmarks(IReadOnlyList<NovelBookmark> bookmarks)
    {
        Items.Clear();
        foreach (NovelBookmark bookmark in bookmarks)
        {
            Items.Add(
                new NovelBookmarkItemViewModel(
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
/// 小说同作者/同出品方/都在读推荐列表分区视图模型（懒加载 + 可选分页）.
/// </summary>
internal sealed partial class NovelListSectionViewModel(
    NovelSectionType sectionType,
    string title,
    string emptyText,
    Func<string, int, CancellationToken, Task<NovelPage>> fetcher,
    Action<Novel> onOpenNovel,
    DispatcherQueue dispatcherQueue,
    ILogger logger
) : ViewModelBase, INovelSectionViewModel
{
    private string _novelId = string.Empty;
    private bool _hasLoaded;
    private int _nextOffset;
    private readonly HashSet<string> _loadedIds = [with(StringComparer.Ordinal)];
    private CancellationTokenSource? _cts;

    public NovelSectionType SectionType { get; } = sectionType;
    public string Title { get; } = title;
    public string EmptyText { get; } = emptyText;

    public ObservableCollection<NovelRelatedItemViewModel> Items { get; } = [];

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingMore { get; set; }

    [ObservableProperty]
    public partial bool HasMore { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    public void Reset(string novelId)
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        _novelId = novelId;
        _hasLoaded = false;
        _nextOffset = 0;
        _loadedIds.Clear();
        HasMore = false;
        IsLoading = false;
        IsLoadingMore = false;
        IsEmpty = false;
        Items.Clear();
    }

    public Task EnsureLoadedAsync() =>
        _hasLoaded || IsLoading || string.IsNullOrWhiteSpace(_novelId)
            ? Task.CompletedTask
            : LoadPageAsync(isLoadMore: false);

    public Task LoadMoreAsync() =>
        !_hasLoaded || !HasMore || IsLoading || IsLoadingMore || string.IsNullOrWhiteSpace(_novelId)
            ? Task.CompletedTask
            : LoadPageAsync(isLoadMore: true);

    private async Task LoadPageAsync(bool isLoadMore)
    {
        string targetId = _novelId;
        int requestOffset = isLoadMore ? _nextOffset : 0;

        _cts?.Cancel();
        _cts?.Dispose();
        _cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        CancellationToken ct = _cts.Token;

        if (isLoadMore)
        {
            IsLoadingMore = true;
        }
        else
        {
            IsLoading = true;
            IsEmpty = false;
        }

        try
        {
            NovelPage page = await fetcher(targetId, requestOffset, ct);
            if (ct.IsCancellationRequested || targetId != _novelId)
            {
                return;
            }

            _hasLoaded = true;
            _nextOffset =
                page.NextOffset > requestOffset
                    ? page.NextOffset
                    : requestOffset + page.Items.Count;
            HasMore = page.HasMore && page.Items.Count > 0;

            dispatcherQueue.TryEnqueue(() =>
            {
                if (targetId != _novelId)
                {
                    return;
                }

                if (!isLoadMore)
                {
                    Items.Clear();
                    _loadedIds.Clear();
                }

                foreach (Novel n in page.Items)
                {
                    if (!string.IsNullOrWhiteSpace(n.Id) && _loadedIds.Add(n.Id))
                    {
                        Items.Add(new NovelRelatedItemViewModel(n, onOpenNovel));
                    }
                }

                IsEmpty = Items.Count == 0;
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            logger.ZLogWarning(ex, $"加载小说分区失败: section={SectionType}, novelId={targetId}");
            dispatcherQueue.TryEnqueue(() =>
            {
                if (targetId == _novelId && !isLoadMore)
                {
                    IsEmpty = Items.Count == 0;
                }
            });
        }
        finally
        {
            dispatcherQueue.TryEnqueue(() =>
            {
                if (targetId == _novelId)
                {
                    IsLoading = false;
                    IsLoadingMore = false;
                }
            });
        }
    }
}

/// <summary>
/// 小说改编作品分区视图模型（懒加载，支持短剧与有声听书混排）.
/// </summary>
internal sealed partial class NovelAdaptationSectionViewModel(
    INovelService novelService,
    Action<NovelAdaptationItem> onOpenAdaptation,
    DispatcherQueue dispatcherQueue,
    ILogger logger
) : ViewModelBase, INovelSectionViewModel
{
    private string _novelId = string.Empty;
    private bool _hasLoaded;
    private CancellationTokenSource? _cts;

    public NovelSectionType SectionType => NovelSectionType.Adaptation;
    public string Title => Resources.NovelAdaptation;

    public ObservableCollection<object> Items { get; } = [];

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    public void Reset(string novelId)
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        _novelId = novelId;
        _hasLoaded = false;
        IsLoading = false;
        IsEmpty = false;
        Items.Clear();
    }

    public async Task EnsureLoadedAsync()
    {
        if (_hasLoaded || IsLoading || string.IsNullOrWhiteSpace(_novelId))
        {
            return;
        }

        string targetId = _novelId;
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        CancellationToken ct = _cts.Token;

        IsLoading = true;
        IsEmpty = false;
        try
        {
            IReadOnlyList<NovelAdaptationItem> list = await novelService.GetAdaptationsAsync(
                targetId,
                ct
            );
            if (ct.IsCancellationRequested || targetId != _novelId)
            {
                return;
            }

            _hasLoaded = true;
            dispatcherQueue.TryEnqueue(() =>
            {
                if (targetId != _novelId)
                {
                    return;
                }

                Items.Clear();
                HashSet<string> seenKeys = [with(StringComparer.OrdinalIgnoreCase)];
                foreach (NovelAdaptationItem item in list)
                {
                    switch (item.Value)
                    {
                        case Drama drama
                            when !string.IsNullOrWhiteSpace(drama.Id)
                                && seenKeys.Add("d:" + drama.Id):
                            Items.Add(
                                new NovelAdaptationDramaItemViewModel(drama, d =>
                                    onOpenAdaptation(d)
                                )
                            );
                            break;
                        case Audiobook audiobook
                            when !string.IsNullOrWhiteSpace(audiobook.Id)
                                && seenKeys.Add("a:" + audiobook.Id):
                            Items.Add(
                                new NovelAdaptationAudiobookItemViewModel(audiobook, a =>
                                    onOpenAdaptation(a)
                                )
                            );
                            break;
                    }
                }

                IsEmpty = Items.Count == 0;
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            logger.ZLogWarning(ex, $"加载小说改编作品失败: novelId={targetId}");
            dispatcherQueue.TryEnqueue(() =>
            {
                if (targetId == _novelId)
                {
                    IsEmpty = Items.Count == 0;
                }
            });
        }
        finally
        {
            dispatcherQueue.TryEnqueue(() =>
            {
                if (targetId == _novelId)
                {
                    IsLoading = false;
                }
            });
        }
    }
}
