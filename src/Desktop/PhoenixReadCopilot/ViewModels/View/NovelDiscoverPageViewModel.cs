using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Pages;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;
using ZLogger;
using Symbol = FluentIcons.Common.Symbol;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 小说发现页视图模型（左侧推荐 + 动态排行榜分类，支持二级榜单、男女频切换与换一换）.
/// </summary>
internal sealed partial class NovelDiscoverPageViewModel : LayoutPageViewModelBase
{
    private const string RecommendSectionId = "novel_recommend";

    private sealed record CachedLeaderboardState(
        List<NovelDiscoverItemViewModel> Items,
        bool CanRefresh,
        bool SupportsAudienceFilter,
        string SessionId
    );

    private readonly BookDiscoverChannel _channel;
    private readonly IDiscoverService _discoverService;
    private readonly ILeaderboardService _leaderboardService;
    private readonly ILogger<NovelDiscoverPageViewModel> _logger;
    private readonly DispatcherQueue _dispatcherQueue;

    private readonly NovelDiscoverSectionItemViewModel _recommendSection;
    private readonly Dictionary<string, CachedLeaderboardState> _leaderboardCache =
    [
        with(StringComparer.Ordinal),
    ];
    private readonly List<NovelDiscoverItemViewModel> _recommendCache = [];
    private readonly HashSet<string> _seenRecommendIds = [with(StringComparer.Ordinal)];

    private bool _isCategoriesLoaded;
    private bool _isInitializing;
    private string? _discoverCursor;
    private bool _hasMoreDiscover = true;
    private string? _leaderboardSessionId;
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
    public partial NovelDiscoverSectionItemViewModel? SelectedSection { get; set; }

    /// <summary>
    /// 当前是否处于排行榜分区.
    /// </summary>
    [ObservableProperty]
    public partial bool IsLeaderboardSection { get; set; }

    /// <summary>
    /// 当前选中的二级榜单.
    /// </summary>
    [ObservableProperty]
    public partial NovelLeaderboardBoard? CurrentBoard { get; set; }

    /// <summary>
    /// 当前榜单是否支持男生/女生切换.
    /// </summary>
    [ObservableProperty]
    public partial bool SupportsAudienceFilter { get; set; }

    /// <summary>
    /// 当前选中的男女频受众（支持切换时仅 Male / Female，默认重置为 null）.
    /// </summary>
    [ObservableProperty]
    public partial AudienceChannel? CurrentAudience { get; set; }

    /// <summary>
    /// 当前榜单是否支持“换一换”.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActionButtonText), nameof(ActionButtonSymbol))]
    public partial bool CanChangeBatch { get; set; }

    /// <summary>
    /// 顶栏右侧按钮文本（换一换 / 刷新）.
    /// </summary>
    public string ActionButtonText => CanChangeBatch ? Resources.ChangeBatch : Resources.Refresh;

    /// <summary>
    /// 顶栏右侧按钮图标.
    /// </summary>
    public Symbol ActionButtonSymbol => CanChangeBatch ? Symbol.ArrowSync : Symbol.ArrowClockwise;

    /// <summary>
    /// 推荐分区是否还有更多数据.
    /// </summary>
    public bool HasMoreDiscover => !IsLeaderboardSection && _hasMoreDiscover;

    /// <summary>
    /// 当前列表是否为空且不在加载中.
    /// </summary>
    public bool IsCurrentEmpty => !IsLoading && Novels.Count == 0;

    /// <summary>
    /// 分区列表已初始化或变更.
    /// </summary>
    public event EventHandler? SectionInitialized;

    /// <summary>
    /// 列表内容已更新.
    /// </summary>
    public event EventHandler? DataUpdated;

    /// <summary>
    /// 列表已整体切换或换一批（需要滚动回顶部）.
    /// </summary>
    public event EventHandler? ListReset;

    /// <summary>
    /// 当前书籍发现频道.
    /// </summary>
    public BookDiscoverChannel Channel => _channel;

    /// <summary>
    /// 当前频道侧边栏标题.
    /// </summary>
    public string PageTitle =>
        _channel switch
        {
            BookDiscoverChannel.Classic => Resources.Classic,
            BookDiscoverChannel.Knowledge => Resources.Knowledge,
            _ => Resources.Novel,
        };

    /// <summary>
    /// 当前频道是否允许男女频筛选（仅小说支持）.
    /// </summary>
    private bool ChannelSupportsAudience => _channel == BookDiscoverChannel.Novel;

    /// <summary>
    /// 左侧分区列表（推荐 + 动态一级分类）.
    /// </summary>
    public ObservableCollection<NovelDiscoverSectionItemViewModel> Sections { get; } = [];

    /// <summary>
    /// 当前展示的小说卡片列表.
    /// </summary>
    public ObservableCollection<NovelDiscoverItemViewModel> Novels { get; } = [];

    /// <summary>
    /// 创建指定书籍发现频道的视图模型实例.
    /// </summary>
    public static NovelDiscoverPageViewModel Create(BookDiscoverChannel channel) =>
        new(
            Ioc.Default.GetRequiredService<IDiscoverService>(),
            Ioc.Default.GetRequiredService<ILeaderboardService>(),
            Ioc.Default.GetRequiredService<ILogger<NovelDiscoverPageViewModel>>(),
            Ioc.Default.GetRequiredService<DispatcherQueue>(),
            Ioc.Default.GetRequiredService<ISettingsService>(),
            channel
        );

    public NovelDiscoverPageViewModel(
        IDiscoverService discoverService,
        ILeaderboardService leaderboardService,
        ILogger<NovelDiscoverPageViewModel> logger,
        DispatcherQueue dispatcherQueue,
        ISettingsService settingsService,
        BookDiscoverChannel channel = BookDiscoverChannel.Novel
    )
        : base(settingsService)
    {
        _channel = channel;
        _discoverService = discoverService;
        _leaderboardService = leaderboardService;
        _logger = logger;
        _dispatcherQueue = dispatcherQueue;

        _recommendSection = new NovelDiscoverSectionItemViewModel(
            RecommendSectionId,
            Resources.Recommended,
            isRecommend: true,
            pageViewModel: this
        );
        Sections.Add(_recommendSection);
        SelectedSection = _recommendSection;
    }

    /// <inheritdoc/>
    protected override string GetPageKey() =>
        _channel switch
        {
            BookDiscoverChannel.Classic => nameof(ClassicDiscoverPage),
            BookDiscoverChannel.Knowledge => nameof(KnowledgeDiscoverPage),
            _ => nameof(NovelDiscoverPage),
        };

    /// <summary>
    /// 初始化推荐流并实时拉取小说排行榜分类.
    /// </summary>
    public async Task InitializeAsync()
    {
        List<Task> tasks = [];
        if (SelectedSection?.IsRecommend == true && _recommendCache.Count == 0 && _hasMoreDiscover)
        {
            tasks.Add(LoadRecommendAsync());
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
            IReadOnlyList<NovelLeaderboardCategory> categories = _channel switch
            {
                BookDiscoverChannel.Classic =>
                    await _leaderboardService.GetClassicLeaderboardCategoriesAsync(),
                BookDiscoverChannel.Knowledge =>
                    await _leaderboardService.GetKnowledgeLeaderboardCategoriesAsync(),
                _ => await _leaderboardService.GetNovelLeaderboardCategoriesAsync(),
            };

            _dispatcherQueue.TryEnqueue(() =>
            {
                if (_isCategoriesLoaded)
                {
                    return;
                }

                foreach (NovelLeaderboardCategory category in categories)
                {
                    Sections.Add(
                        new NovelDiscoverSectionItemViewModel(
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
            // 取消加载忽略
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"获取书籍排行榜分类失败: channel={_channel}");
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
    /// 切换左侧分区（推荐或排行榜一级分类，分类下直接选中首个二级榜单）.
    /// </summary>
    public async Task SelectSectionAsync(NovelDiscoverSectionItemViewModel? section)
    {
        if (section is null || section == SelectedSection)
        {
            return;
        }

        CancelPendingLoad();
        Novels.Clear();
        OnPropertyChanged(nameof(IsCurrentEmpty));

        SelectedSection = section;
        IsLeaderboardSection = section.Category is not null;
        SupportsAudienceFilter = false;
        CurrentAudience = null;
        CanChangeBatch = false;
        _leaderboardSessionId = null;

        if (section.IsRecommend)
        {
            CurrentBoard = null;
            OnPropertyChanged(nameof(HasMoreDiscover));
            if (_recommendCache.Count > 0)
            {
                foreach (NovelDiscoverItemViewModel item in _recommendCache)
                {
                    Novels.Add(item);
                }

                OnPropertyChanged(nameof(IsCurrentEmpty));
                ListReset?.Invoke(this, EventArgs.Empty);
                DataUpdated?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                await LoadRecommendAsync();
            }

            return;
        }

        OnPropertyChanged(nameof(HasMoreDiscover));
        NovelLeaderboardBoard? firstBoard = section.Category?.Boards.FirstOrDefault();
        CurrentBoard = firstBoard;
        if (firstBoard is not null && section.Category is not null)
        {
            await LoadLeaderboardCacheOrFetchAsync(section.Category.Id, firstBoard.Id, null);
        }
    }

    /// <summary>
    /// 切换当前分类下的二级榜单，并重置男女频筛选为 null.
    /// </summary>
    public async Task ChangeBoardAsync(string boardId)
    {
        if (SelectedSection?.Category is not { } category)
        {
            return;
        }

        NovelLeaderboardBoard? board = category.Boards.FirstOrDefault(b =>
            string.Equals(b.Id, boardId, StringComparison.Ordinal)
        );
        if (board is null || string.Equals(CurrentBoard?.Id, board.Id, StringComparison.Ordinal))
        {
            return;
        }

        CancelPendingLoad();
        Novels.Clear();
        OnPropertyChanged(nameof(IsCurrentEmpty));

        CurrentBoard = board;
        SupportsAudienceFilter = false;
        CurrentAudience = null;
        CanChangeBatch = false;
        _leaderboardSessionId = null;

        await LoadLeaderboardCacheOrFetchAsync(category.Id, board.Id, null);
    }

    /// <summary>
    /// 切换男生 / 女生榜单筛选.
    /// </summary>
    public async Task ChangeAudienceAsync(AudienceChannel audience)
    {
        if (
            !IsLeaderboardSection
            || !SupportsAudienceFilter
            || SelectedSection?.Category is not { } category
            || CurrentBoard is not { } board
            || CurrentAudience == audience
        )
        {
            return;
        }

        CancelPendingLoad();
        Novels.Clear();
        OnPropertyChanged(nameof(IsCurrentEmpty));

        CurrentAudience = audience;
        _leaderboardSessionId = null;

        await LoadLeaderboardCacheOrFetchAsync(category.Id, board.Id, audience);
    }

    /// <summary>
    /// 推荐分区触底继续加载.
    /// </summary>
    public Task LoadMoreAsync()
    {
        if (IsLeaderboardSection || IsLoading || !_hasMoreDiscover)
        {
            return Task.CompletedTask;
        }

        return LoadRecommendAsync();
    }

    [RelayCommand]
    private async Task RefreshActionAsync()
    {
        if (!IsLeaderboardSection)
        {
            CancelPendingLoad();
            Novels.Clear();
            _recommendCache.Clear();
            _seenRecommendIds.Clear();
            _discoverCursor = null;
            _hasMoreDiscover = true;
            OnPropertyChanged(nameof(HasMoreDiscover));
            OnPropertyChanged(nameof(IsCurrentEmpty));
            ListReset?.Invoke(this, EventArgs.Empty);
            await LoadRecommendAsync();
            return;
        }

        if (SelectedSection?.Category is not { } category || CurrentBoard is not { } board)
        {
            return;
        }

        string? refreshSessionId =
            CanChangeBatch && !string.IsNullOrWhiteSpace(_leaderboardSessionId)
                ? _leaderboardSessionId
                : null;
        AudienceChannel? requestAudience = SupportsAudienceFilter ? CurrentAudience : null;

        CancelPendingLoad();
        if (refreshSessionId is null)
        {
            _leaderboardCache.Remove(
                GetLeaderboardCacheKey(category.Id, board.Id, requestAudience)
            );
            if (requestAudience == AudienceChannel.Male)
            {
                _leaderboardCache.Remove(GetLeaderboardCacheKey(category.Id, board.Id, null));
            }
        }

        Novels.Clear();
        OnPropertyChanged(nameof(IsCurrentEmpty));
        ListReset?.Invoke(this, EventArgs.Empty);
        await FetchLeaderboardAsync(category.Id, board.Id, requestAudience, refreshSessionId);
    }

    private async Task LoadRecommendAsync()
    {
        if (IsLoading || !_hasMoreDiscover)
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
            string? requestCursor = _discoverCursor;
            DiscoverPage<Novel> page = _channel switch
            {
                BookDiscoverChannel.Classic => await _discoverService.GetClassicDiscoverPageAsync(
                    cursor: requestCursor,
                    cancellationToken: ct
                ),
                BookDiscoverChannel.Knowledge =>
                    await _discoverService.GetKnowledgeDiscoverPageAsync(
                        cursor: requestCursor,
                        cancellationToken: ct
                    ),
                _ => await _discoverService.GetNovelDiscoverPageAsync(
                    cursor: requestCursor,
                    cancellationToken: ct
                ),
            };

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
                foreach (Novel novel in page.Items)
                {
                    if (!string.IsNullOrWhiteSpace(novel.Id) && _seenRecommendIds.Add(novel.Id))
                    {
                        NovelDiscoverItemViewModel vm = new(novel);
                        _recommendCache.Add(vm);
                        Novels.Add(vm);
                        addedCount++;
                    }
                }

                bool hasValidCursor =
                    !string.IsNullOrWhiteSpace(page.Cursor)
                    && !string.Equals(page.Cursor, requestCursor, StringComparison.Ordinal);
                _discoverCursor = hasValidCursor ? page.Cursor : _discoverCursor;
                _hasMoreDiscover = page.HasMore && hasValidCursor;
                OnPropertyChanged(nameof(HasMoreDiscover));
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
            _logger.ZLogError(ex, $"加载书籍发现推荐失败: channel={_channel}");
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

    private Task LoadLeaderboardCacheOrFetchAsync(
        string categoryId,
        string boardId,
        AudienceChannel? audience
    )
    {
        string key = GetLeaderboardCacheKey(categoryId, boardId, audience);
        if (_leaderboardCache.TryGetValue(key, out CachedLeaderboardState? cached))
        {
            ApplyLeaderboardState(cached, requestedAudience: audience);
            ListReset?.Invoke(this, EventArgs.Empty);
            DataUpdated?.Invoke(this, EventArgs.Empty);
            return Task.CompletedTask;
        }

        return FetchLeaderboardAsync(categoryId, boardId, audience, sessionId: null);
    }

    private async Task FetchLeaderboardAsync(
        string categoryId,
        string boardId,
        AudienceChannel? audience,
        string? sessionId
    )
    {
        IsLoading = true;
        long requestId = ++_currentRequestId;
        _cancellationTokenSource?.Cancel();
        _cancellationTokenSource?.Dispose();
        _cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        CancellationToken ct = _cancellationTokenSource.Token;

        try
        {
            NovelLeaderboardPage page = _channel switch
            {
                BookDiscoverChannel.Classic => await _leaderboardService.GetClassicLeaderboardAsync(
                    categoryId: categoryId,
                    boardId: boardId,
                    sessionId: sessionId,
                    cancellationToken: ct
                ),
                BookDiscoverChannel.Knowledge =>
                    await _leaderboardService.GetKnowledgeLeaderboardAsync(
                        categoryId: categoryId,
                        boardId: boardId,
                        sessionId: sessionId,
                        cancellationToken: ct
                    ),
                _ => await _leaderboardService.GetNovelLeaderboardAsync(
                    categoryId: categoryId,
                    boardId: boardId,
                    audience: audience,
                    sessionId: sessionId,
                    cancellationToken: ct
                ),
            };

            if (requestId != _currentRequestId || ct.IsCancellationRequested)
            {
                return;
            }

            List<NovelDiscoverItemViewModel> items = [];
            HashSet<string> seenIds = [with(StringComparer.Ordinal)];
            int rank = 0;
            foreach (Novel novel in page.Items)
            {
                if (!string.IsNullOrWhiteSpace(novel.Id) && seenIds.Add(novel.Id))
                {
                    rank++;
                    items.Add(new NovelDiscoverItemViewModel(novel, rank));
                }
            }

            bool supportsAudience = ChannelSupportsAudience && page.SupportsAudienceFilter;
            CachedLeaderboardState state = new(
                items,
                page.CanRefresh,
                supportsAudience,
                page.SessionId
            );

            _leaderboardCache[GetLeaderboardCacheKey(categoryId, boardId, audience)] = state;
            if (audience is null && supportsAudience)
            {
                // 服务端对小说榜单传入 null 时默认返回男频（gender_list_type=1）
                _leaderboardCache[
                    GetLeaderboardCacheKey(categoryId, boardId, AudienceChannel.Male)
                ] = state;
            }

            _dispatcherQueue.TryEnqueue(() =>
            {
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                ApplyLeaderboardState(state, requestedAudience: audience);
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
            _logger.ZLogError(
                ex,
                $"加载书籍排行榜失败: channel={_channel}, categoryId={categoryId}, boardId={boardId}, audience={audience}"
            );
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

    private void ApplyLeaderboardState(
        CachedLeaderboardState state,
        AudienceChannel? requestedAudience
    )
    {
        Novels.Clear();
        foreach (NovelDiscoverItemViewModel item in state.Items)
        {
            Novels.Add(item);
        }

        CanChangeBatch = state.CanRefresh;
        SupportsAudienceFilter = state.SupportsAudienceFilter;
        CurrentAudience = state.SupportsAudienceFilter
            ? (requestedAudience ?? AudienceChannel.Male)
            : null;
        _leaderboardSessionId = state.SessionId;
        OnPropertyChanged(nameof(IsCurrentEmpty));
    }

    private static string GetLeaderboardCacheKey(
        string categoryId,
        string boardId,
        AudienceChannel? audience
    ) => $"{categoryId}_{boardId}_{(audience?.ToString() ?? "default")}";

    private void CancelPendingLoad()
    {
        _currentRequestId++;
        _cancellationTokenSource?.Cancel();
        _cancellationTokenSource?.Dispose();
        _cancellationTokenSource = null;
        IsLoading = false;
    }
}
