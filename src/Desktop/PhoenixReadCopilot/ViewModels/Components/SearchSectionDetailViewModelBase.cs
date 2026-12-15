using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Contracts.ViewModels;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Search;
using PhoenixReadCopilot.ViewModels.Items;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.Components;

/// <summary>
/// 搜索分区详情基类（封装游标分页、并发防重入、刷新与空状态控制）.
/// </summary>
internal abstract partial class SearchSectionDetailViewModelBase<TItem>(
    ISearchService searchService,
    DispatcherQueue dispatcherQueue,
    ILogger logger
) : ViewModelBase, ISearchSectionDetailViewModel
{
    protected readonly ISearchService SearchService = searchService;
    protected readonly DispatcherQueue DispatcherQueue = dispatcherQueue;
    protected readonly ILogger Logger = logger;

    private string _keyword = string.Empty;
    private int _offset;
    private string? _searchId;
    private string? _passback;
    private bool _hasMore = true;

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    public ObservableCollection<TItem> Items { get; } = [];
    public ObservableCollection<object> ItemsSource { get; } = [];

    public event EventHandler? ListUpdated;

    public abstract SearchSectionType SectionType { get; }

    public virtual void Initialize(string keyword, SearchPartition partition)
    {
        Clear();
        _keyword = keyword;
        _hasMore = true;
    }

    public virtual void Clear()
    {
        _keyword = string.Empty;
        _offset = 0;
        _searchId = null;
        _passback = null;
        _hasMore = true;
        IsEmpty = false;
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, ClearItems);
    }

    public Task TryFirstLoadAsync() => Items.Count > 0 ? Task.CompletedTask : LoadItemsAsync();

    [RelayCommand]
    protected async Task RefreshAsync()
    {
        string kw = _keyword;
        _offset = 0;
        _searchId = null;
        _passback = null;
        _hasMore = true;
        IsEmpty = false;
        ClearItems();
        _keyword = kw;
        await LoadItemsAsync();
    }

    public async Task LoadItemsAsync()
    {
        if (!_hasMore || IsEmpty || IsLoading || string.IsNullOrWhiteSpace(_keyword))
        {
            return;
        }

        try
        {
            IsLoading = true;
            (
                IReadOnlyList<TItem> newItems,
                int nextOffset,
                bool hasMore,
                string searchId,
                string passback
            ) = await FetchPageAsync(_keyword, _offset, _searchId, _passback);

            _offset = nextOffset;
            _hasMore = hasMore;
            _searchId = searchId;
            _passback = passback;

            HashSet<string> existingKeys = [with(StringComparer.OrdinalIgnoreCase)];
            foreach (TItem existing in Items)
            {
                string key = GetItemKey(existing);
                if (!string.IsNullOrEmpty(key))
                {
                    existingKeys.Add(key);
                }
            }

            foreach (TItem item in newItems)
            {
                string key = GetItemKey(item);
                if (string.IsNullOrEmpty(key) || existingKeys.Add(key))
                {
                    AddItem(item);
                }
            }

            ListUpdated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            Logger.ZLogError(ex, $"加载搜索结果失败 ({SectionType}).");
            _hasMore = false;
        }
        finally
        {
            IsEmpty = Items.Count == 0;
            IsLoading = false;
        }
    }

    private void ClearItems()
    {
        Items.Clear();
        ItemsSource.Clear();
    }

    private void AddItem(TItem item)
    {
        Items.Add(item);
        if (item is not null)
        {
            ItemsSource.Add(item);
        }
    }

    protected abstract string GetItemKey(TItem item);

    protected abstract Task<(
        IReadOnlyList<TItem> Items,
        int NextOffset,
        bool HasMore,
        string SearchId,
        string Passback
    )> FetchPageAsync(string keyword, int offset, string? searchId, string? passback);
}

/// <summary>
/// 视频（VideoAlbum 合集 + ShortVideo 短视频）搜索分区视图模型.
/// </summary>
internal sealed partial class ShortVideoSearchSectionDetailViewModel(
    ISearchService searchService,
    DispatcherQueue dispatcherQueue,
    ILogger<ShortVideoSearchSectionDetailViewModel> logger
)
    : SearchSectionDetailViewModelBase<SearchVideoItemViewModel>(
        searchService,
        dispatcherQueue,
        logger
    )
{
    public override SearchSectionType SectionType => SearchSectionType.Video;

    protected override string GetItemKey(SearchVideoItemViewModel item) =>
        $"{(item.IsAlbum ? "album" : "video")}:{item.Id}";

    protected override async Task<(
        IReadOnlyList<SearchVideoItemViewModel> Items,
        int NextOffset,
        bool HasMore,
        string SearchId,
        string Passback
    )> FetchPageAsync(string keyword, int offset, string? searchId, string? passback)
    {
        SearchPage<VideoSearchItem> page = await SearchService.SearchVideosAsync(
            keyword,
            offset,
            20,
            searchId,
            passback
        );
        return (
            [.. page.Items.Select(x => new SearchVideoItemViewModel(x, BuildShortVideoPlaylist))],
            page.NextOffset,
            page.HasMore,
            page.SearchId,
            page.Passback
        );
    }

    private IReadOnlyList<ShortVideo> BuildShortVideoPlaylist(SearchVideoItemViewModel current)
    {
        if (current.ShortVideo is null)
        {
            return [];
        }

        int index = Items.IndexOf(current);
        if (index < 0)
        {
            return [current.ShortVideo];
        }

        List<ShortVideo> playlist = [current.ShortVideo];
        for (int i = index + 1; i < Items.Count; i++)
        {
            if (Items[i] is { IsAlbum: false, ShortVideo: { } sv })
            {
                playlist.Add(sv);
            }
        }

        return playlist;
    }
}

/// <summary>
/// 图文讨论搜索分区视图模型.
/// </summary>
internal sealed partial class DiscussionSearchSectionDetailViewModel(
    ISearchService searchService,
    DispatcherQueue dispatcherQueue,
    ILogger<DiscussionSearchSectionDetailViewModel> logger
)
    : SearchSectionDetailViewModelBase<SearchDiscussionItemViewModel>(
        searchService,
        dispatcherQueue,
        logger
    )
{
    public override SearchSectionType SectionType => SearchSectionType.Discussion;

    protected override string GetItemKey(SearchDiscussionItemViewModel item) => item.Id;

    protected override async Task<(
        IReadOnlyList<SearchDiscussionItemViewModel> Items,
        int NextOffset,
        bool HasMore,
        string SearchId,
        string Passback
    )> FetchPageAsync(string keyword, int offset, string? searchId, string? passback)
    {
        SearchPage<Post> page = await SearchService.SearchDiscussionsAsync(
            keyword,
            offset,
            20,
            searchId,
            passback
        );
        return (
            [.. page.Items.Select(x => new SearchDiscussionItemViewModel(x))],
            page.NextOffset,
            page.HasMore,
            page.SearchId,
            page.Passback
        );
    }
}

/// <summary>
/// 书籍（小说与漫画）搜索分区视图模型.
/// </summary>
internal sealed partial class BookSearchSectionDetailViewModel(
    ISearchService searchService,
    DispatcherQueue dispatcherQueue,
    ILogger<BookSearchSectionDetailViewModel> logger
)
    : SearchSectionDetailViewModelBase<SearchBookItemViewModel>(
        searchService,
        dispatcherQueue,
        logger
    )
{
    public override SearchSectionType SectionType => SearchSectionType.Book;

    protected override string GetItemKey(SearchBookItemViewModel item) =>
        $"{(item.IsComic ? "comic" : "novel")}:{item.Id}";

    protected override async Task<(
        IReadOnlyList<SearchBookItemViewModel> Items,
        int NextOffset,
        bool HasMore,
        string SearchId,
        string Passback
    )> FetchPageAsync(string keyword, int offset, string? searchId, string? passback)
    {
        SearchPage<BookSearchItem> page = await SearchService.SearchBooksAsync(
            keyword,
            offset,
            20,
            searchId,
            passback
        );
        List<SearchBookItemViewModel> items = [];
        foreach (BookSearchItem entry in page.Items)
        {
            if (entry.Value is Novel novel)
            {
                items.Add(new SearchBookItemViewModel(novel));
            }
            else if (entry.Value is Comic comic)
            {
                items.Add(new SearchBookItemViewModel(comic));
            }
        }

        return (items, page.NextOffset, page.HasMore, page.SearchId, page.Passback);
    }
}

/// <summary>
/// 有声听书搜索分区视图模型.
/// </summary>
internal sealed partial class AudiobookSearchSectionDetailViewModel(
    ISearchService searchService,
    DispatcherQueue dispatcherQueue,
    ILogger<AudiobookSearchSectionDetailViewModel> logger
)
    : SearchSectionDetailViewModelBase<SearchAudiobookItemViewModel>(
        searchService,
        dispatcherQueue,
        logger
    )
{
    public override SearchSectionType SectionType => SearchSectionType.Audiobook;

    protected override string GetItemKey(SearchAudiobookItemViewModel item) => item.Id;

    protected override async Task<(
        IReadOnlyList<SearchAudiobookItemViewModel> Items,
        int NextOffset,
        bool HasMore,
        string SearchId,
        string Passback
    )> FetchPageAsync(string keyword, int offset, string? searchId, string? passback)
    {
        SearchPage<Audiobook> page = await SearchService.SearchAudiobooksAsync(
            keyword,
            offset,
            20,
            searchId,
            passback
        );
        return (
            [.. page.Items.Select(x => new SearchAudiobookItemViewModel(x))],
            page.NextOffset,
            page.HasMore,
            page.SearchId,
            page.Passback
        );
    }
}
