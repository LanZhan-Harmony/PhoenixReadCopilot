using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Pages;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 漫画发现页视图模型（左侧“榜单” + 动态热门推荐分类，榜单含推荐榜/男生榜/女生榜）.
/// </summary>
internal sealed partial class ComicDiscoverPageViewModel : LayoutPageViewModelBase
{
    private const string LeaderboardSectionId = "comic_leaderboard";

    private sealed class CategoryCacheState
    {
        public List<ComicDiscoverItemViewModel> Items { get; } = [];
        public HashSet<string> SeenIds { get; } = [with(StringComparer.Ordinal)];
        public string? Cursor { get; set; }
        public bool HasMore { get; set; } = true;
    }

    private readonly IDiscoverService _discoverService;
    private readonly ILeaderboardService _leaderboardService;
    private readonly ILogger<ComicDiscoverPageViewModel> _logger;
    private readonly DispatcherQueue _dispatcherQueue;

    private readonly ComicDiscoverSectionItemViewModel _leaderboardSection;
    private readonly Dictionary<
        ComicLeaderboardType,
        List<ComicDiscoverItemViewModel>
    > _leaderboardCache = [];
    private readonly Dictionary<string, CategoryCacheState> _categoryCache =
    [
        with(StringComparer.Ordinal),
    ];

    private bool _isCategoriesLoaded;
    private bool _isInitializing;
    private long _currentRequestId;
    private CancellationTokenSource? _cancellationTokenSource;

    /// <summary>
    /// 左侧分区是否正在加载.
    /// </summary>
    [ObservableProperty]
    public partial bool IsPartitionLoading { get; set; }

    /// <summary>
    /// 内容列表是否正在加载.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCurrentEmpty))]
    public partial bool IsLoading { get; set; }

    /// <summary>
    /// 当前选中的左侧分区.
    /// </summary>
    [ObservableProperty]
    public partial ComicDiscoverSectionItemViewModel? SelectedSection { get; set; }

    /// <summary>
    /// 当前是否处于榜单分区.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMoreCategoryItems))]
    public partial bool IsLeaderboardSection { get; set; } = true;

    /// <summary>
    /// 当前选中的漫画排行榜类型.
    /// </summary>
    [ObservableProperty]
    public partial ComicLeaderboardType CurrentLeaderboardType { get; set; } =
        ComicLeaderboardType.Recommend;

    /// <summary>
    /// 当前热门推荐分类是否还有更多数据可加载.
    /// </summary>
    public bool HasMoreCategoryItems =>
        !IsLeaderboardSection
        && SelectedSection?.Category is { } category
        && GetOrCreateCategoryCache(category.Id).HasMore;

    /// <summary>
    /// 当前列表是否为空且不在加载中.
    /// </summary>
    public bool IsCurrentEmpty => !IsLoading && Comics.Count == 0;

    /// <summary>
    /// 分区列表已初始化或变更.
    /// </summary>
    public event EventHandler? SectionInitialized;

    /// <summary>
    /// 列表内容已更新.
    /// </summary>
    public event EventHandler? DataUpdated;

    /// <summary>
    /// 列表已整体切换或刷新（需要滚动回顶部）.
    /// </summary>
    public event EventHandler? ListReset;

    /// <summary>
    /// 左侧分区列表（榜单 + 动态热门推荐分类）.
    /// </summary>
    public ObservableCollection<ComicDiscoverSectionItemViewModel> Sections { get; } = [];

    /// <summary>
    /// 当前展示的漫画卡片列表.
    /// </summary>
    public ObservableCollection<ComicDiscoverItemViewModel> Comics { get; } = [];

    public ComicDiscoverPageViewModel(
        IDiscoverService discoverService,
        ILeaderboardService leaderboardService,
        ILogger<ComicDiscoverPageViewModel> logger,
        DispatcherQueue dispatcherQueue,
        ISettingsService settingsService
    )
        : base(settingsService)
    {
        _discoverService = discoverService;
        _leaderboardService = leaderboardService;
        _logger = logger;
        _dispatcherQueue = dispatcherQueue;

        _leaderboardSection = new ComicDiscoverSectionItemViewModel(
            LeaderboardSectionId,
            Resources.Rank,
            isLeaderboard: true,
            pageViewModel: this
        );
        Sections.Add(_leaderboardSection);
        SelectedSection = _leaderboardSection;
    }

    /// <inheritdoc/>
    protected override string GetPageKey() => nameof(ComicDiscoverPage);

    /// <summary>
    /// 并行加载推荐榜 Top 30 与热门推荐动态分类列表.
    /// </summary>
    public async Task InitializeAsync()
    {
        List<Task> tasks = [];
        if (
            IsLeaderboardSection
            && !_leaderboardCache.ContainsKey(CurrentLeaderboardType)
            && Comics.Count == 0
        )
        {
            tasks.Add(LoadLeaderboardAsync(CurrentLeaderboardType));
        }

        if (!_isCategoriesLoaded && !_isInitializing)
        {
            tasks.Add(LoadCategoriesAsync());
        }

        if (tasks.Count > 0)
        {
            await Task.WhenAll(tasks);
        }
    }

    private async Task LoadCategoriesAsync()
    {
        _isInitializing = true;
        IsPartitionLoading = true;
        try
        {
            IReadOnlyList<ComicHotCategory> categories =
                await _discoverService.GetComicDiscoverCategoriesAsync();

            _dispatcherQueue.TryEnqueue(() =>
            {
                if (_isCategoriesLoaded)
                {
                    return;
                }

                foreach (ComicHotCategory category in categories)
                {
                    Sections.Add(
                        new ComicDiscoverSectionItemViewModel(
                            category.Id,
                            category.Name,
                            category: category,
                            pageViewModel: this
                        )
                    );
                }

                _isCategoriesLoaded = categories.Count > 0;
                SectionInitialized?.Invoke(this, EventArgs.Empty);
            });
        }
        catch (OperationCanceledException)
        {
            // 请求取消忽略
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"获取漫画热门推荐分类失败.");
        }
        finally
        {
            _dispatcherQueue.TryEnqueue(() =>
            {
                IsPartitionLoading = false;
                _isInitializing = false;
            });
        }
    }

    /// <summary>
    /// 切换左侧分区（榜单或热门推荐分类）.
    /// </summary>
    public async Task SelectSectionAsync(ComicDiscoverSectionItemViewModel? section)
    {
        if (section is null || section == SelectedSection)
        {
            return;
        }

        CancelPendingLoad();
        Comics.Clear();
        OnPropertyChanged(nameof(IsCurrentEmpty));

        SelectedSection = section;
        IsLeaderboardSection = section.IsLeaderboard;
        OnPropertyChanged(nameof(HasMoreCategoryItems));

        if (section.IsLeaderboard)
        {
            if (
                _leaderboardCache.TryGetValue(
                    CurrentLeaderboardType,
                    out List<ComicDiscoverItemViewModel>? cached
                )
            )
            {
                foreach (ComicDiscoverItemViewModel item in cached)
                {
                    Comics.Add(item);
                }

                OnPropertyChanged(nameof(IsCurrentEmpty));
                ListReset?.Invoke(this, EventArgs.Empty);
                DataUpdated?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                await LoadLeaderboardAsync(CurrentLeaderboardType);
            }

            return;
        }

        if (section.Category is { } category)
        {
            CategoryCacheState state = GetOrCreateCategoryCache(category.Id);
            if (state.Items.Count > 0)
            {
                foreach (ComicDiscoverItemViewModel item in state.Items)
                {
                    Comics.Add(item);
                }

                OnPropertyChanged(nameof(IsCurrentEmpty));
                OnPropertyChanged(nameof(HasMoreCategoryItems));
                ListReset?.Invoke(this, EventArgs.Empty);
                DataUpdated?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                await LoadCategoryPageAsync(category.Id);
            }
        }
    }

    /// <summary>
    /// 切换漫画排行榜类型（推荐榜 / 男生榜 / 女生榜）.
    /// </summary>
    public async Task ChangeLeaderboardTypeAsync(ComicLeaderboardType type)
    {
        if (!IsLeaderboardSection || CurrentLeaderboardType == type)
        {
            return;
        }

        CancelPendingLoad();
        Comics.Clear();
        OnPropertyChanged(nameof(IsCurrentEmpty));

        CurrentLeaderboardType = type;

        if (_leaderboardCache.TryGetValue(type, out List<ComicDiscoverItemViewModel>? cached))
        {
            foreach (ComicDiscoverItemViewModel item in cached)
            {
                Comics.Add(item);
            }

            OnPropertyChanged(nameof(IsCurrentEmpty));
            ListReset?.Invoke(this, EventArgs.Empty);
            DataUpdated?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            await LoadLeaderboardAsync(type);
        }
    }

    /// <summary>
    /// 热门推荐分类触底加载下一页.
    /// </summary>
    public Task LoadMoreAsync()
    {
        if (
            IsLeaderboardSection
            || IsLoading
            || SelectedSection?.Category is not { } category
            || !GetOrCreateCategoryCache(category.Id).HasMore
        )
        {
            return Task.CompletedTask;
        }

        return LoadCategoryPageAsync(category.Id);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        CancelPendingLoad();
        Comics.Clear();
        OnPropertyChanged(nameof(IsCurrentEmpty));
        ListReset?.Invoke(this, EventArgs.Empty);

        if (IsLeaderboardSection)
        {
            _leaderboardCache.Remove(CurrentLeaderboardType);
            await LoadLeaderboardAsync(CurrentLeaderboardType);
            return;
        }

        if (SelectedSection?.Category is { } category)
        {
            CategoryCacheState state = GetOrCreateCategoryCache(category.Id);
            state.Items.Clear();
            state.SeenIds.Clear();
            state.Cursor = null;
            state.HasMore = true;
            OnPropertyChanged(nameof(HasMoreCategoryItems));
            await LoadCategoryPageAsync(category.Id);
        }
    }

    private async Task LoadLeaderboardAsync(ComicLeaderboardType type)
    {
        IsLoading = true;
        long requestId = ++_currentRequestId;
        _cancellationTokenSource?.Cancel();
        _cancellationTokenSource?.Dispose();
        _cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        CancellationToken ct = _cancellationTokenSource.Token;

        try
        {
            IReadOnlyList<Comic> items = await _leaderboardService.GetComicLeaderboardAsync(
                type,
                cancellationToken: ct
            );

            if (requestId != _currentRequestId || ct.IsCancellationRequested)
            {
                return;
            }

            List<ComicDiscoverItemViewModel> mapped = [];
            HashSet<string> seenIds = [with(StringComparer.Ordinal)];
            int rank = 0;
            foreach (Comic comic in items)
            {
                if (!string.IsNullOrWhiteSpace(comic.Id) && seenIds.Add(comic.Id))
                {
                    rank++;
                    mapped.Add(new ComicDiscoverItemViewModel(comic, rank));
                }
            }

            _leaderboardCache[type] = mapped;

            _dispatcherQueue.TryEnqueue(() =>
            {
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                Comics.Clear();
                foreach (ComicDiscoverItemViewModel item in mapped)
                {
                    Comics.Add(item);
                }

                OnPropertyChanged(nameof(IsCurrentEmpty));
                ListReset?.Invoke(this, EventArgs.Empty);
                DataUpdated?.Invoke(this, EventArgs.Empty);
            });
        }
        catch (OperationCanceledException)
        {
            // 请求取消忽略
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"加载漫画排行榜失败: type={type}");
        }
        finally
        {
            if (requestId == _currentRequestId)
            {
                _dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
                {
                    if (requestId == _currentRequestId)
                    {
                        IsLoading = false;
                        OnPropertyChanged(nameof(IsCurrentEmpty));
                    }
                });
            }
        }
    }

    private async Task LoadCategoryPageAsync(string categoryId)
    {
        CategoryCacheState state = GetOrCreateCategoryCache(categoryId);
        if (IsLoading || !state.HasMore)
        {
            return;
        }

        IsLoading = true;
        long requestId = ++_currentRequestId;
        _cancellationTokenSource?.Cancel();
        _cancellationTokenSource?.Dispose();
        _cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        CancellationToken ct = _cancellationTokenSource.Token;

        try
        {
            string? requestCursor = state.Cursor;
            DiscoverPage<Comic> page = await _discoverService.GetComicDiscoverPageAsync(
                categoryId: categoryId,
                cursor: requestCursor,
                cancellationToken: ct
            );

            if (requestId != _currentRequestId || ct.IsCancellationRequested)
            {
                return;
            }

            _dispatcherQueue.TryEnqueue(() =>
            {
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                int addedCount = 0;
                foreach (Comic comic in page.Items)
                {
                    if (!string.IsNullOrWhiteSpace(comic.Id) && state.SeenIds.Add(comic.Id))
                    {
                        ComicDiscoverItemViewModel vm = new(comic);
                        state.Items.Add(vm);
                        Comics.Add(vm);
                        addedCount++;
                    }
                }

                bool hasValidCursor =
                    !string.IsNullOrWhiteSpace(page.Cursor)
                    && !string.Equals(page.Cursor, requestCursor, StringComparison.Ordinal);
                state.Cursor = hasValidCursor ? page.Cursor : state.Cursor;
                state.HasMore = page.HasMore && hasValidCursor;
                OnPropertyChanged(nameof(HasMoreCategoryItems));
                OnPropertyChanged(nameof(IsCurrentEmpty));

                if (addedCount > 0)
                {
                    DataUpdated?.Invoke(this, EventArgs.Empty);
                }
            });
        }
        catch (OperationCanceledException)
        {
            // 请求取消忽略
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"加载漫画热门推荐失败: categoryId={categoryId}");
        }
        finally
        {
            if (requestId == _currentRequestId)
            {
                _dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
                {
                    if (requestId == _currentRequestId)
                    {
                        IsLoading = false;
                        OnPropertyChanged(nameof(IsCurrentEmpty));
                    }
                });
            }
        }
    }

    private CategoryCacheState GetOrCreateCategoryCache(string categoryId)
    {
        if (!_categoryCache.TryGetValue(categoryId, out CategoryCacheState? state))
        {
            state = new CategoryCacheState();
            _categoryCache[categoryId] = state;
        }

        return state;
    }

    private void CancelPendingLoad()
    {
        _currentRequestId++;
        _cancellationTokenSource?.Cancel();
        _cancellationTokenSource?.Dispose();
        _cancellationTokenSource = null;
        IsLoading = false;
    }
}
