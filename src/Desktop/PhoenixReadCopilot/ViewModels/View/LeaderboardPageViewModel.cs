using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Services;
using PhoenixReadCopilot.Pages;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 榜单页面视图模型（动态一级分类 → 二级榜单 → 三级互斥筛选 / 历史期数）.
/// </summary>
internal sealed partial class LeaderboardPageViewModel(
    ILeaderboardService leaderboardService,
    ILogger<LeaderboardPageViewModel> logger,
    INavigationService navigationService,
    DispatcherQueue dispatcherQueue,
    ISettingsService settingsService
) : LayoutPageViewModelBase(settingsService)
{
    private const string ActorSectionId = "actor_leaderboard";
    private const string DefaultHistoryPeriodValue = "date_all";

    private readonly ILeaderboardService _leaderboardService = leaderboardService;
    private readonly ILogger<LeaderboardPageViewModel> _logger = logger;
    private readonly INavigationService _navigationService = navigationService;
    private readonly DispatcherQueue _dispatcherQueue = dispatcherQueue;
    private readonly Dictionary<string, LeaderboardSectionItemViewModel> _categorySectionCache =
    [
        with(StringComparer.Ordinal),
    ];
    private readonly Dictionary<string, List<DramaLeaderboardItemViewModel>> _dramaCache = [];
    private readonly Dictionary<string, List<ActorLeaderboardItemViewModel>> _actorCache = [];

    private IReadOnlyList<ShortDramaLeaderboardCategory> _allCategories = [];
    private LeaderboardSectionItemViewModel? _actorSection;
    private bool _isCategoriesLoaded;
    private bool _isInitializing;
    private bool _isSettingsSubscribed;

    private int _leaderboardOffset;
    private string? _leaderboardSessionId;
    private bool _hasMoreLeaderboard = true;

    private int _actorOffset;
    private string? _actorSessionId;
    private bool _hasMoreActor = true;

    private long _currentRequestId;
    private CancellationTokenSource? _cancellationTokenSource;

    [ObservableProperty]
    public partial bool IsPartitionLoading { get; set; }

    [ObservableProperty]
    public partial bool IsItemsLoading { get; set; }

    [ObservableProperty]
    public partial LeaderboardSectionItemViewModel? SelectedSection { get; set; }

    [ObservableProperty]
    public partial bool IsLeaderboardSection { get; set; }

    /// <summary>
    /// 当前是否处于演员榜.
    /// </summary>
    [ObservableProperty]
    public partial bool IsActorLeaderboard { get; set; }

    /// <summary>
    /// 当前选中的二级榜单定义.
    /// </summary>
    [ObservableProperty]
    public partial ShortDramaLeaderboardBoard? CurrentBoard { get; set; }

    /// <summary>
    /// 当前选中的三级互斥筛选项 ID（null 表示总榜/未筛选）.
    /// </summary>
    [ObservableProperty]
    public partial string? CurrentFilterItemId { get; set; }

    /// <summary>
    /// 筛选按钮显示文字.
    /// </summary>
    [ObservableProperty]
    public partial string CurrentFilterButtonText { get; set; } = Resources.Filter;

    /// <summary>
    /// 当前是否已应用三级筛选.
    /// </summary>
    [ObservableProperty]
    public partial bool HasActiveFilter { get; set; }

    /// <summary>
    /// 当前榜单是否存在可用筛选分组.
    /// </summary>
    [ObservableProperty]
    public partial bool HasFilters { get; set; }

    /// <summary>
    /// 当前选中的历史期数 ID（null 表示默认最新期/总榜）.
    /// </summary>
    [ObservableProperty]
    public partial string? CurrentHistoryPeriodId { get; set; }

    /// <summary>
    /// 历史期数按钮显示文字.
    /// </summary>
    [ObservableProperty]
    public partial string CurrentHistoryButtonText { get; set; } = Resources.RankHistoryPeriod;

    /// <summary>
    /// 当前是否已选中特定历史期数.
    /// </summary>
    [ObservableProperty]
    public partial bool HasActiveHistoryFilter { get; set; }

    /// <summary>
    /// 当前榜单是否存在可用历史期数分组.
    /// </summary>
    [ObservableProperty]
    public partial bool HasHistoryFilters { get; set; }

    [ObservableProperty]
    public partial string? BoardTitle { get; set; }

    /// <summary>
    /// 区块加载或变更完成.
    /// </summary>
    public event EventHandler? SectionInitialized;

    /// <summary>
    /// 视频/榜单列表已完成更新.
    /// </summary>
    public event EventHandler? VideoListUpdated;

    /// <summary>
    /// 左侧分区列表（动态一级分类与演员榜）.
    /// </summary>
    public ObservableCollection<LeaderboardSectionItemViewModel> Sections { get; } = [];

    /// <summary>
    /// 当前榜单对应的三级互斥筛选分组.
    /// </summary>
    public ObservableCollection<LeaderboardFilterGroupViewModel> FilterGroups { get; } = [];

    /// <summary>
    /// 当前榜单对应的历史期数筛选分组.
    /// </summary>
    public ObservableCollection<LeaderboardFilterGroupViewModel> HistoryFilterGroups { get; } = [];

    /// <summary>
    /// 短剧视频榜单列表 (供短剧榜单 Repeater 使用).
    /// </summary>
    public ObservableCollection<DramaLeaderboardItemViewModel> Dramas { get; } = [];

    /// <summary>
    /// 演员榜单列表 (供演员榜单 Repeater 使用).
    /// </summary>
    public ObservableCollection<ActorLeaderboardItemViewModel> Actors { get; } = [];

    /// <inheritdoc/>
    protected override string GetPageKey() => nameof(LeaderboardPage);

    /// <summary>
    /// 异步初始化榜单动态分类并加载默认榜单.
    /// </summary>
    public async Task InitializeAsync()
    {
        if (!_isSettingsSubscribed)
        {
            _settings.PropertyChanged += OnSettingsPropertyChanged;
            _isSettingsSubscribed = true;
        }

        _actorSection ??= new LeaderboardSectionItemViewModel(
            Resources.LeaderboardActor,
            ActorSectionId,
            isActorLeaderboard: true,
            pageViewModel: this
        );

        if (_isCategoriesLoaded)
        {
            RebuildSections(preserveSelection: true);
            return;
        }

        if (_isInitializing)
        {
            return;
        }

        _isInitializing = true;
        IsPartitionLoading = true;
        try
        {
            IReadOnlyList<ShortDramaLeaderboardCategory> categories =
                await _leaderboardService.GetShortDramaLeaderboardCategoriesAsync();
            _allCategories = categories;
            _isCategoriesLoaded = categories.Count > 0;
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"初始化短剧排行榜动态分类失败，将仅展示演员榜.");
        }
        finally
        {
            IsPartitionLoading = false;
            _isInitializing = false;
        }

        RebuildSections(preserveSelection: SelectedSection is not null);
        if (SelectedSection is null && Sections.Count > 0)
        {
            await SelectSectionAsync(Sections[0]);
            SectionInitialized?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(_settings.HideAiGeneratedContent))
        {
            return;
        }

        if (_dispatcherQueue.HasThreadAccess)
        {
            OnHideAiGeneratedContentChanged();
        }
        else
        {
            _dispatcherQueue.TryEnqueue(OnHideAiGeneratedContentChanged);
        }
    }

    private void OnHideAiGeneratedContentChanged()
    {
        _dramaCache.Clear();
        bool switchedSection = RebuildSections(preserveSelection: true);
        if (
            !switchedSection
            && SelectedSection?.Category is { } category
            && !string.Equals(
                category.Id,
                LeaderboardService.AiDramaCategoryId,
                StringComparison.Ordinal
            )
        )
        {
            _ = RefreshVideoAsync();
        }
    }

    private bool RebuildSections(bool preserveSelection)
    {
        if (_actorSection is null)
        {
            return false;
        }

        bool hideAi = _settings.HideAiGeneratedContent;
        List<LeaderboardSectionItemViewModel> desired = [];
        foreach (ShortDramaLeaderboardCategory category in _allCategories)
        {
            if (
                hideAi
                && string.Equals(
                    category.Id,
                    LeaderboardService.AiDramaCategoryId,
                    StringComparison.Ordinal
                )
            )
            {
                continue;
            }

            if (
                !_categorySectionCache.TryGetValue(
                    category.Id,
                    out LeaderboardSectionItemViewModel? vm
                )
            )
            {
                vm = new LeaderboardSectionItemViewModel(
                    category.Name,
                    category.Id,
                    category: category,
                    pageViewModel: this
                );
                _categorySectionCache[category.Id] = vm;
            }

            desired.Add(vm);
        }

        desired.Add(_actorSection);

        bool changed =
            Sections.Count != desired.Count
            || desired.Where((item, index) => !Equals(Sections[index], item)).Any();

        if (changed)
        {
            Sections.Clear();
            foreach (LeaderboardSectionItemViewModel item in desired)
            {
                Sections.Add(item);
            }
        }

        bool switchedSection = false;
        if (
            preserveSelection
            && SelectedSection is not null
            && !Sections.Contains(SelectedSection)
            && Sections.Count > 0
        )
        {
            switchedSection = true;
            _ = SelectSectionAsync(Sections[0]);
        }

        if (changed)
        {
            SectionInitialized?.Invoke(this, EventArgs.Empty);
        }

        return switchedSection;
    }

    public async Task SelectSectionAsync(LeaderboardSectionItemViewModel? vm)
    {
        if (vm is null || vm == SelectedSection)
        {
            return;
        }

        CancelPendingLoad();

        try
        {
            Dramas.Clear();
            Actors.Clear();

            SelectedSection = vm;
            IsLeaderboardSection = vm.Category is not null;
            IsActorLeaderboard = vm.IsActorLeaderboard;

            if (vm.Category is { } category)
            {
                ShortDramaLeaderboardBoard? nextBoard = category.Boards.FirstOrDefault();
                CurrentBoard = nextBoard;
                ApplyBoardFilters(nextBoard);
            }
            else
            {
                CurrentBoard = null;
                ApplyBoardFilters(null);
            }

            await LoadCurrentCacheOrFetchAsync(vm);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"切换榜单分区时出错. Section: {vm.Id}");
        }
    }

    public async Task ChangeBoardAsync(string boardId)
    {
        if (SelectedSection?.Category is not { } category)
        {
            return;
        }

        ShortDramaLeaderboardBoard? board = category.Boards.FirstOrDefault(b =>
            string.Equals(b.Id, boardId, StringComparison.Ordinal)
        );
        if (board is null || string.Equals(CurrentBoard?.Id, board.Id, StringComparison.Ordinal))
        {
            return;
        }

        CancelPendingLoad();
        Dramas.Clear();
        CurrentBoard = board;
        ApplyBoardFilters(board);

        await LoadCurrentCacheOrFetchAsync(SelectedSection);
    }

    public async Task SelectFilterOptionAsync(LeaderboardFilterItemViewModel? option)
    {
        if (SelectedSection?.Category is null || CurrentBoard is null)
        {
            return;
        }

        string? normalizedId =
            option is null || string.IsNullOrWhiteSpace(option.Value) ? null : option.Value.Trim();

        if (string.Equals(CurrentFilterItemId, normalizedId, StringComparison.Ordinal))
        {
            return;
        }

        CancelPendingLoad();
        Dramas.Clear();

        CurrentFilterItemId = normalizedId;
        HasActiveFilter = normalizedId is not null;
        CurrentFilterButtonText =
            normalizedId is not null && option is not null ? option.Name : Resources.Filter;
        UpdateSelectionStates(FilterGroups, CurrentFilterItemId, isHistory: false);

        await LoadCurrentCacheOrFetchAsync(SelectedSection);
    }

    public async Task SelectHistoryOptionAsync(LeaderboardFilterItemViewModel? option)
    {
        if (SelectedSection?.Category is null || CurrentBoard is null)
        {
            return;
        }

        string? normalizedId =
            option is null || IsDefaultHistoryValue(option.Value) ? null : option.Value.Trim();

        if (string.Equals(CurrentHistoryPeriodId, normalizedId, StringComparison.Ordinal))
        {
            return;
        }

        CancelPendingLoad();
        Dramas.Clear();

        CurrentHistoryPeriodId = normalizedId;
        HasActiveHistoryFilter = normalizedId is not null;
        CurrentHistoryButtonText =
            normalizedId is not null && option is not null
                ? option.Name
                : Resources.RankHistoryPeriod;
        UpdateSelectionStates(HistoryFilterGroups, CurrentHistoryPeriodId, isHistory: true);

        await LoadCurrentCacheOrFetchAsync(SelectedSection);
    }

    [RelayCommand]
    private Task ResetFilterAsync() => SelectFilterOptionAsync(null);

    [RelayCommand]
    private Task ResetHistoryAsync() => SelectHistoryOptionAsync(null);

    public async Task LoadVideosAsync()
    {
        if (IsItemsLoading)
        {
            return;
        }

        IsItemsLoading = true;
        long requestId = ++_currentRequestId;
        _cancellationTokenSource?.Cancel();
        _cancellationTokenSource?.Dispose();
        _cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        CancellationToken ct = _cancellationTokenSource.Token;

        try
        {
            if (SelectedSection is { } section)
            {
                if (section.Category is { } category && CurrentBoard is { } board)
                {
                    await LoadDramaLeaderboardAsync(
                        category.Id,
                        board.Id,
                        CurrentFilterItemId,
                        CurrentHistoryPeriodId,
                        requestId,
                        ct
                    );
                }
                else if (section.IsActorLeaderboard)
                {
                    await LoadActorLeaderboardAsync(requestId, ct);
                }
            }
        }
        finally
        {
            if (requestId == _currentRequestId)
            {
                if (_dispatcherQueue.HasThreadAccess)
                {
                    IsItemsLoading = false;
                }
                else
                {
                    _dispatcherQueue.TryEnqueue(() =>
                    {
                        if (requestId == _currentRequestId)
                        {
                            IsItemsLoading = false;
                        }
                    });
                }
            }
        }
    }

    [RelayCommand]
    private async Task RefreshVideoAsync()
    {
        CancelPendingLoad();

        Dramas.Clear();
        Actors.Clear();
        if (SelectedSection is not null)
        {
            string cacheKey = GetCacheKey(
                SelectedSection,
                CurrentBoard,
                CurrentFilterItemId,
                CurrentHistoryPeriodId
            );
            _dramaCache.Remove(cacheKey);
            _actorCache.Remove(cacheKey);
            ResetPagination(SelectedSection);
        }

        await LoadVideosAsync();
    }

    private async Task LoadCurrentCacheOrFetchAsync(LeaderboardSectionItemViewModel vm)
    {
        string cacheKey = GetCacheKey(
            vm,
            CurrentBoard,
            CurrentFilterItemId,
            CurrentHistoryPeriodId
        );
        if (vm.IsActorLeaderboard)
        {
            if (
                _actorCache.TryGetValue(
                    cacheKey,
                    out List<ActorLeaderboardItemViewModel>? cacheActors
                )
                && cacheActors.Count > 0
            )
            {
                foreach (ActorLeaderboardItemViewModel actor in cacheActors)
                {
                    Actors.Add(actor);
                }

                VideoListUpdated?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                ResetPagination(vm);
                await LoadVideosAsync();
            }
        }
        else if (CurrentBoard is not null)
        {
            if (
                _dramaCache.TryGetValue(
                    cacheKey,
                    out List<DramaLeaderboardItemViewModel>? cachedDramas
                )
                && cachedDramas.Count > 0
            )
            {
                foreach (DramaLeaderboardItemViewModel video in cachedDramas)
                {
                    Dramas.Add(video);
                }

                VideoListUpdated?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                ResetPagination(vm);
                await LoadVideosAsync();
            }
        }
    }

    private void ApplyBoardFilters(ShortDramaLeaderboardBoard? board)
    {
        CurrentFilterItemId = null;
        HasActiveFilter = false;
        CurrentFilterButtonText = Resources.Filter;
        PopulateFilterGroups(FilterGroups, board?.Filters);
        HasFilters = FilterGroups.Count > 0;
        UpdateSelectionStates(FilterGroups, null, isHistory: false);

        CurrentHistoryPeriodId = null;
        HasActiveHistoryFilter = false;
        CurrentHistoryButtonText = Resources.RankHistoryPeriod;
        PopulateFilterGroups(HistoryFilterGroups, board?.HistoryFilters);
        HasHistoryFilters = HistoryFilterGroups.Count > 0;
        UpdateSelectionStates(HistoryFilterGroups, null, isHistory: true);
    }

    private static void PopulateFilterGroups(
        ObservableCollection<LeaderboardFilterGroupViewModel> target,
        IReadOnlyList<ShortDramaFilterGroup>? source
    )
    {
        target.Clear();
        if (source is not { Count: > 0 })
        {
            return;
        }

        foreach (ShortDramaFilterGroup group in source)
        {
            if (group.Items.Count == 0)
            {
                continue;
            }

            List<LeaderboardFilterItemViewModel> options =
            [
                .. group.Items.Select(item => new LeaderboardFilterItemViewModel(
                    item.Name,
                    item.Value
                )),
            ];
            target.Add(new LeaderboardFilterGroupViewModel(group.Name, options));
        }
    }

    private static bool IsDefaultHistoryValue(string? value) =>
        string.IsNullOrWhiteSpace(value)
        || string.Equals(value.Trim(), DefaultHistoryPeriodValue, StringComparison.Ordinal);

    private static void UpdateSelectionStates(
        ObservableCollection<LeaderboardFilterGroupViewModel> groups,
        string? activeId,
        bool isHistory
    )
    {
        foreach (LeaderboardFilterGroupViewModel group in groups)
        {
            foreach (LeaderboardFilterItemViewModel option in group.Items)
            {
                option.IsSelected = activeId is null
                    ? isHistory
                        ? IsDefaultHistoryValue(option.Value)
                        : string.IsNullOrWhiteSpace(option.Value)
                    : string.Equals(option.Value, activeId, StringComparison.Ordinal);
            }
        }
    }

    private void CancelPendingLoad()
    {
        _currentRequestId++;
        _cancellationTokenSource?.Cancel();
        _cancellationTokenSource?.Dispose();
        _cancellationTokenSource = null;
        IsItemsLoading = false;
    }

    private void ResetPagination(LeaderboardSectionItemViewModel section)
    {
        if (section.Category is not null)
        {
            _leaderboardOffset = 0;
            _leaderboardSessionId = null;
            _hasMoreLeaderboard = true;
        }
        else if (section.IsActorLeaderboard)
        {
            _actorOffset = 0;
            _actorSessionId = null;
            _hasMoreActor = true;
        }
    }

    private static string GetCacheKey(
        LeaderboardSectionItemViewModel section,
        ShortDramaLeaderboardBoard? board,
        string? filterItemId,
        string? historyPeriodId
    )
    {
        if (section.IsActorLeaderboard)
        {
            return "Actor";
        }

        string categoryKey = section.Category?.Id ?? section.Id;
        string boardKey = board?.Id ?? string.Empty;
        string filterKey = string.IsNullOrWhiteSpace(filterItemId) ? "all" : filterItemId;
        string historyKey = string.IsNullOrWhiteSpace(historyPeriodId) ? "latest" : historyPeriodId;
        return $"Leaderboard_{categoryKey}_{boardKey}_{filterKey}_{historyKey}";
    }

    private async Task LoadDramaLeaderboardAsync(
        string categoryId,
        string boardId,
        string? filterItemId,
        string? historyPeriodId,
        long requestId,
        CancellationToken ct
    )
    {
        if (!_hasMoreLeaderboard && _leaderboardOffset > 0)
        {
            return;
        }

        try
        {
            ShortDramaLeaderboardPage page =
                await _leaderboardService.GetShortDramaLeaderboardAsync(
                    categoryId: categoryId,
                    boardId: boardId,
                    filterItemId: filterItemId,
                    historyPeriodId: historyPeriodId,
                    offset: _leaderboardOffset,
                    sessionId: _leaderboardSessionId,
                    cancellationToken: ct
                );

            if (requestId != _currentRequestId || ct.IsCancellationRequested)
            {
                return;
            }

            _leaderboardOffset = page.NextOffset;
            _leaderboardSessionId = page.SessionId;
            _hasMoreLeaderboard = page.HasMore;

            BoardTitle = page.BoardTitle;
            if (page.Items is { Count: > 0 })
            {
                _dispatcherQueue.TryEnqueue(() =>
                {
                    if (requestId != _currentRequestId || ct.IsCancellationRequested)
                    {
                        return;
                    }

                    int addedCount = 0;
                    foreach (Drama item in page.Items)
                    {
                        if (
                            string.IsNullOrWhiteSpace(item.Id)
                            || Dramas.Any(v => v.Drama?.Id == item.Id)
                        )
                        {
                            continue;
                        }

                        DramaLeaderboardItemViewModel vm = new(item, Dramas.Count + 1);
                        Dramas.Add(vm);
                        addedCount++;
                    }

                    if (SelectedSection is not null)
                    {
                        _dramaCache[
                            GetCacheKey(
                                SelectedSection,
                                CurrentBoard,
                                CurrentFilterItemId,
                                CurrentHistoryPeriodId
                            )
                        ] = [.. Dramas];
                    }

                    if (addedCount > 0)
                    {
                        VideoListUpdated?.Invoke(this, EventArgs.Empty);
                    }
                });
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.ZLogError(
                ex,
                $"尝试加载红果短剧排行榜时出错. CategoryId: {categoryId}, BoardId: {boardId}, FilterItemId: {filterItemId}, HistoryPeriodId: {historyPeriodId}"
            );
        }
    }

    private async Task LoadActorLeaderboardAsync(long requestId, CancellationToken ct)
    {
        if (!_hasMoreActor && _actorOffset > 0)
        {
            return;
        }

        try
        {
            ActorLeaderboardPage page = await _leaderboardService.GetActorLeaderboardAsync(
                offset: _actorOffset,
                sessionId: _actorSessionId,
                cancellationToken: ct
            );

            if (requestId != _currentRequestId || ct.IsCancellationRequested)
            {
                return;
            }

            _actorOffset = page.NextOffset;
            _actorSessionId = page.SessionId;
            _hasMoreActor = page.HasMore;

            if (page.Items is { Count: > 0 })
            {
                _dispatcherQueue.TryEnqueue(() =>
                {
                    if (requestId != _currentRequestId || ct.IsCancellationRequested)
                    {
                        return;
                    }

                    int addedCount = 0;
                    foreach (ActorLeaderboardItem item in page.Items)
                    {
                        string actorKey = !string.IsNullOrEmpty(item.ActorId)
                            ? item.ActorId
                            : item.UserId;
                        if (
                            string.IsNullOrWhiteSpace(actorKey)
                            || Actors.Any(v => v.DeduplicationKey == actorKey)
                        )
                        {
                            continue;
                        }

                        ActorLeaderboardItemViewModel vm = new(item)
                        {
                            Position = item.Position > 0 ? item.Position : Actors.Count + 1,
                        };
                        Actors.Add(vm);
                        addedCount++;
                    }

                    if (SelectedSection is not null)
                    {
                        _actorCache[
                            GetCacheKey(
                                SelectedSection,
                                CurrentBoard,
                                CurrentFilterItemId,
                                CurrentHistoryPeriodId
                            )
                        ] = [.. Actors];
                    }

                    if (addedCount > 0)
                    {
                        VideoListUpdated?.Invoke(this, EventArgs.Empty);
                    }
                });
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"尝试加载红果演员排行榜时出错.");
        }
    }
}
