using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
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
/// 榜单页面视图模型（一级分类 → 二级榜单 → 三级互斥筛选）.
/// </summary>
internal sealed partial class RankPageViewModel(
    IRankService rankService,
    ILogger<RankPageViewModel> logger,
    INavigationService navigationService,
    DispatcherQueue dispatcherQueue,
    ISettingsService settingsService
) : LayoutPageViewModelBase(settingsService)
{
    private static readonly IReadOnlyList<(
        string Title,
        ShortDramaLeaderboardType Type
    )> _allBoards =
    [
        (Resources.BoardRecommend, ShortDramaLeaderboardType.Recommend),
        (Resources.BoardHotPlay, ShortDramaLeaderboardType.HotPlay),
        (Resources.BoardPrestige, ShortDramaLeaderboardType.Prestige),
        (Resources.BoardReservation, ShortDramaLeaderboardType.Reservation),
        (Resources.BoardNewRelease, ShortDramaLeaderboardType.NewRelease),
        (Resources.BoardHotSearch, ShortDramaLeaderboardType.HotSearch),
        (Resources.BoardChaseUpdate, ShortDramaLeaderboardType.ChaseUpdate),
        (Resources.BoardMustWatch, ShortDramaLeaderboardType.MustWatch),
        (Resources.BoardMostFavorited, ShortDramaLeaderboardType.MostFavorited),
    ];

    private static readonly IReadOnlyList<(
        string Title,
        ShortDramaLeaderboardType Type
    )> _liveOrAiBoards =
    [
        (Resources.BoardRecommend, ShortDramaLeaderboardType.Recommend),
        (Resources.BoardHotPlay, ShortDramaLeaderboardType.HotPlay),
        (Resources.BoardPrestige, ShortDramaLeaderboardType.Prestige),
        (Resources.BoardNewRelease, ShortDramaLeaderboardType.NewRelease),
        (Resources.BoardReservation, ShortDramaLeaderboardType.Reservation),
        (Resources.BoardHotSearch, ShortDramaLeaderboardType.HotSearch),
        (Resources.BoardMustWatch, ShortDramaLeaderboardType.MustWatch),
        (Resources.BoardMostFavorited, ShortDramaLeaderboardType.MostFavorited),
    ];

    private static readonly IReadOnlyList<(
        string Title,
        ShortDramaLeaderboardType Type
    )> _motionComicBoards =
    [
        (Resources.BoardRecommend, ShortDramaLeaderboardType.Recommend),
        (Resources.BoardHotPlay, ShortDramaLeaderboardType.HotPlay),
        (Resources.BoardPrestige, ShortDramaLeaderboardType.Prestige),
        (Resources.BoardNewRelease, ShortDramaLeaderboardType.NewRelease),
        (Resources.BoardReservation, ShortDramaLeaderboardType.Reservation),
        (Resources.BoardHotSearch, ShortDramaLeaderboardType.HotSearch),
    ];

    private static readonly IReadOnlyList<(
        string Title,
        ShortDramaLeaderboardType Type
    )> _seriesAlbumBoards =
    [
        (Resources.BoardRecommend, ShortDramaLeaderboardType.Recommend),
        (Resources.BoardNewSeason, ShortDramaLeaderboardType.NewSeason),
    ];

    private readonly IRankService _rankService = rankService;
    private readonly ILogger<RankPageViewModel> _logger = logger;
    private readonly INavigationService _navigationService = navigationService;
    private readonly DispatcherQueue _dispatcherQueue = dispatcherQueue;
    private readonly Dictionary<string, List<RankDramaItemViewModel>> _videoCache = [];
    private readonly Dictionary<string, List<ActorItemViewModel>> _actorCache = [];

    private int _leaderboardOffset;
    private string? _leaderboardSessionId;
    private bool _hasMoreLeaderboard = true;

    private int _actorOffset;
    private string? _actorSessionId;
    private bool _hasMoreActor = true;

    private long _currentRequestId;
    private long _filterRequestId;
    private CancellationTokenSource? _cancellationTokenSource;
    private CancellationTokenSource? _filterCancellationTokenSource;
    private RankSectionItemViewModel? _aiDramaSection;
    private bool _isSettingsSubscribed;

    [ObservableProperty]
    public partial bool IsPartitionLoading { get; set; }

    [ObservableProperty]
    public partial bool IsVideoLoading { get; set; }

    [ObservableProperty]
    public partial RankSectionItemViewModel? SelectedSection { get; set; }

    [ObservableProperty]
    public partial bool IsLeaderboardSection { get; set; }

    /// <summary>
    /// 当前是否处于演员榜.
    /// </summary>
    [ObservableProperty]
    public partial bool IsActorLeaderboard { get; set; }

    /// <summary>
    /// 当前选中的二级排行榜类型.
    /// </summary>
    [ObservableProperty]
    public partial ShortDramaLeaderboardType CurrentLeaderboardType { get; set; } =
        ShortDramaLeaderboardType.Recommend;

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
    /// 当前分类与榜单组合是否存在可用筛选分组.
    /// </summary>
    [ObservableProperty]
    public partial bool HasFilters { get; set; }

    [ObservableProperty]
    public partial string? BoardTitle { get; set; }

    /// <summary>
    /// 区块加载完成.
    /// </summary>
    public event EventHandler? SectionInitialized;

    /// <summary>
    /// 视频/榜单列表已完成更新.
    /// </summary>
    public event EventHandler? VideoListUpdated;

    /// <summary>
    /// 左侧分区列表（一级分类与演员榜）.
    /// </summary>
    public ObservableCollection<RankSectionItemViewModel> Sections { get; } = [];

    /// <summary>
    /// 当前分类与榜单对应的三级互斥筛选分组.
    /// </summary>
    public ObservableCollection<RankFilterGroupViewModel> FilterGroups { get; } = [];

    /// <summary>
    /// 短剧视频榜单列表 (供短剧榜单 Repeater 使用).
    /// </summary>
    public ObservableCollection<RankDramaItemViewModel> Videos { get; } = [];

    /// <summary>
    /// 演员榜单列表 (供演员榜单 Repeater 使用).
    /// </summary>
    public ObservableCollection<ActorItemViewModel> Actors { get; } = [];

    /// <summary>
    /// 获取指定一级分类支持的二级榜单列表.
    /// </summary>
    public static IReadOnlyList<(
        string Title,
        ShortDramaLeaderboardType Type
    )> GetBoardsForCategory(ShortDramaLeaderboardCategory category) =>
        category switch
        {
            ShortDramaLeaderboardCategory.All => _allBoards,
            ShortDramaLeaderboardCategory.LiveDrama => _liveOrAiBoards,
            ShortDramaLeaderboardCategory.MotionComic => _motionComicBoards,
            ShortDramaLeaderboardCategory.AiDrama => _liveOrAiBoards,
            ShortDramaLeaderboardCategory.SeriesAlbum => _seriesAlbumBoards,
            _ => _allBoards,
        };

    /// <inheritdoc/>
    protected override string GetPageKey() => nameof(RankPage);

    public void Initialize()
    {
        if (!_isSettingsSubscribed)
        {
            _settings.PropertyChanged += OnSettingsPropertyChanged;
            _isSettingsSubscribed = true;
        }

        if (Sections.Count > 0)
        {
            SyncAiDramaSectionVisibility();
            return;
        }

        Sections.Add(
            new RankSectionItemViewModel(
                Symbol.RibbonStar,
                Resources.RankCategoryAll,
                RankSectionType.All,
                category: ShortDramaLeaderboardCategory.All,
                pageViewModel: this
            )
        );

        Sections.Add(
            new RankSectionItemViewModel(
                Symbol.MoviesAndTv,
                Resources.RankCategoryLiveDrama,
                RankSectionType.LiveDrama,
                category: ShortDramaLeaderboardCategory.LiveDrama,
                pageViewModel: this
            )
        );

        Sections.Add(
            new RankSectionItemViewModel(
                Symbol.BookOpen,
                Resources.RankCategoryMotionComic,
                RankSectionType.MotionComic,
                category: ShortDramaLeaderboardCategory.MotionComic,
                pageViewModel: this
            )
        );

        _aiDramaSection = new RankSectionItemViewModel(
            Symbol.Sparkle,
            Resources.RankCategoryAiDrama,
            RankSectionType.AiDrama,
            category: ShortDramaLeaderboardCategory.AiDrama,
            pageViewModel: this
        );

        if (!_settings.HideAiGeneratedContent)
        {
            Sections.Add(_aiDramaSection);
        }

        Sections.Add(
            new RankSectionItemViewModel(
                Symbol.Video,
                Resources.RankCategorySeriesAlbum,
                RankSectionType.SeriesAlbum,
                category: ShortDramaLeaderboardCategory.SeriesAlbum,
                pageViewModel: this
            )
        );

        Sections.Add(
            new RankSectionItemViewModel(
                Symbol.PeopleStar,
                Resources.LeaderboardActor,
                RankSectionType.LeaderboardActor,
                isActorLeaderboard: true,
                pageViewModel: this
            )
        );

        string lastSelectedSectionId = _settings.RankPageLastSelectedSectionId;
        RankSectionItemViewModel? targetSection = null;
        if (
            !string.IsNullOrEmpty(lastSelectedSectionId)
            && Enum.TryParse(lastSelectedSectionId, out RankSectionType sectionType)
        )
        {
            targetSection = Sections.FirstOrDefault(p => p.Type == sectionType);
        }

        _ = SelectSectionAsync(targetSection ?? Sections.First());
        SectionInitialized?.Invoke(this, EventArgs.Empty);
    }

    private void OnSettingsPropertyChanged(
        object? sender,
        System.ComponentModel.PropertyChangedEventArgs e
    )
    {
        if (e.PropertyName != nameof(_settings.HideAiGeneratedContent))
        {
            return;
        }

        if (_dispatcherQueue.HasThreadAccess)
        {
            SyncAiDramaSectionVisibility();
        }
        else
        {
            _dispatcherQueue.TryEnqueue(SyncAiDramaSectionVisibility);
        }
    }

    private void SyncAiDramaSectionVisibility()
    {
        if (Sections.Count == 0 || _aiDramaSection is null)
        {
            return;
        }

        bool hideAi = _settings.HideAiGeneratedContent;
        int existingIndex = Sections.IndexOf(_aiDramaSection);

        if (hideAi && existingIndex >= 0)
        {
            bool wasSelected = SelectedSection?.Type == RankSectionType.AiDrama;
            Sections.RemoveAt(existingIndex);

            if (wasSelected && Sections.Count > 0)
            {
                _ = SelectSectionAsync(Sections[0]);
            }

            SectionInitialized?.Invoke(this, EventArgs.Empty);
        }
        else if (!hideAi && existingIndex < 0)
        {
            int insertIndex = 0;
            for (int i = 0; i < Sections.Count; i++)
            {
                if (Sections[i].Type == RankSectionType.MotionComic)
                {
                    insertIndex = i + 1;
                    break;
                }
            }

            Sections.Insert(insertIndex, _aiDramaSection);
            SectionInitialized?.Invoke(this, EventArgs.Empty);
        }
    }

    public async Task SelectSectionAsync(RankSectionItemViewModel? vm)
    {
        if (vm is null || vm == SelectedSection)
        {
            return;
        }

        CancelPendingLoad();
        ResetFilterState();

        try
        {
            Videos.Clear();
            Actors.Clear();

            SelectedSection = vm;
            _settings.RankPageLastSelectedSectionId = vm.Type.ToString();
            IsLeaderboardSection = vm.Category.HasValue;
            IsActorLeaderboard = vm.IsActorLeaderboard;

            if (vm.Category is { } category)
            {
                IReadOnlyList<(string Title, ShortDramaLeaderboardType Type)> supportedBoards =
                    GetBoardsForCategory(category);
                if (supportedBoards.All(b => b.Type != CurrentLeaderboardType))
                {
                    CurrentLeaderboardType = supportedBoards[0].Type;
                }

                _ = LoadFiltersAsync(category, CurrentLeaderboardType);
            }
            else
            {
                ClearFilterGroups();
            }

            await LoadCurrentCacheOrFetchAsync(vm);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"切换榜单分区时出错. Section: {vm.Type}");
        }
    }

    public async Task ChangeLeaderboardTypeAsync(string boardTypeName)
    {
        if (!Enum.TryParse(boardTypeName, out ShortDramaLeaderboardType boardType))
        {
            return;
        }

        if (SelectedSection?.Category is not { } category)
        {
            return;
        }

        if (GetBoardsForCategory(category).All(b => b.Type != boardType))
        {
            return;
        }

        if (CurrentLeaderboardType == boardType)
        {
            return;
        }

        CancelPendingLoad();
        ResetFilterState();
        Videos.Clear();
        CurrentLeaderboardType = boardType;

        _ = LoadFiltersAsync(category, boardType);
        await LoadCurrentCacheOrFetchAsync(SelectedSection);
    }

    public async Task SelectFilterOptionAsync(RankFilterOptionViewModel? option)
    {
        if (SelectedSection?.Category is not { } category)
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
        Videos.Clear();

        CurrentFilterItemId = normalizedId;
        HasActiveFilter = normalizedId is not null;
        CurrentFilterButtonText =
            normalizedId is not null && option is not null ? option.Name : Resources.Filter;
        UpdateFilterSelectionStates();

        await LoadCurrentCacheOrFetchAsync(SelectedSection);
    }

    [RelayCommand]
    private Task ResetFilterAsync() => SelectFilterOptionAsync(null);

    public async Task LoadVideosAsync()
    {
        if (IsVideoLoading)
        {
            return;
        }

        IsVideoLoading = true;
        long requestId = ++_currentRequestId;
        _cancellationTokenSource?.Cancel();
        _cancellationTokenSource?.Dispose();
        _cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        CancellationToken ct = _cancellationTokenSource.Token;

        try
        {
            if (SelectedSection is { } section)
            {
                if (section.Category is { } category)
                {
                    await LoadDramaLeaderboardAsync(
                        category,
                        CurrentLeaderboardType,
                        CurrentFilterItemId,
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
                    IsVideoLoading = false;
                }
                else
                {
                    _dispatcherQueue.TryEnqueue(() =>
                    {
                        if (requestId == _currentRequestId)
                        {
                            IsVideoLoading = false;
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

        Videos.Clear();
        Actors.Clear();
        if (SelectedSection is not null)
        {
            string cacheKey = GetCacheKey(
                SelectedSection,
                CurrentLeaderboardType,
                CurrentFilterItemId
            );
            _videoCache.Remove(cacheKey);
            _actorCache.Remove(cacheKey);
            ResetPagination(SelectedSection);
        }

        await LoadVideosAsync();
    }

    private async Task LoadCurrentCacheOrFetchAsync(RankSectionItemViewModel vm)
    {
        string cacheKey = GetCacheKey(vm, CurrentLeaderboardType, CurrentFilterItemId);
        if (vm.IsActorLeaderboard)
        {
            if (
                _actorCache.TryGetValue(cacheKey, out List<ActorItemViewModel>? cacheActors)
                && cacheActors.Count > 0
            )
            {
                foreach (ActorItemViewModel actor in cacheActors)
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
        else
        {
            if (
                _videoCache.TryGetValue(cacheKey, out List<RankDramaItemViewModel>? cacheVideos)
                && cacheVideos.Count > 0
            )
            {
                foreach (RankDramaItemViewModel video in cacheVideos)
                {
                    Videos.Add(video);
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

    private async Task LoadFiltersAsync(
        ShortDramaLeaderboardCategory category,
        ShortDramaLeaderboardType type
    )
    {
        long filterRequestId = ++_filterRequestId;
        _filterCancellationTokenSource?.Cancel();
        _filterCancellationTokenSource?.Dispose();
        _filterCancellationTokenSource = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        CancellationToken ct = _filterCancellationTokenSource.Token;

        try
        {
            IReadOnlyList<ShortDramaFilterGroup> groups =
                await _rankService.GetShortDramaLeaderboardFiltersAsync(category, type, ct);

            if (filterRequestId != _filterRequestId || ct.IsCancellationRequested)
            {
                return;
            }

            _dispatcherQueue.TryEnqueue(() =>
            {
                if (filterRequestId != _filterRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                FilterGroups.Clear();
                foreach (ShortDramaFilterGroup group in groups)
                {
                    if (group.Items.Count == 0)
                    {
                        continue;
                    }

                    List<RankFilterOptionViewModel> options =
                    [
                        .. group.Items.Select(item => new RankFilterOptionViewModel(
                            item.Name,
                            item.Value
                        )),
                    ];
                    FilterGroups.Add(new RankFilterGroupViewModel(group.Name, options));
                }

                HasFilters = FilterGroups.Count > 0;
                UpdateFilterSelectionStates();
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.ZLogError(
                ex,
                $"尝试加载短剧排行榜筛选分组时出错. Category: {category}, Type: {type}"
            );
            _dispatcherQueue.TryEnqueue(() =>
            {
                if (filterRequestId == _filterRequestId)
                {
                    ClearFilterGroups();
                }
            });
        }
    }

    private void ResetFilterState()
    {
        _filterRequestId++;
        _filterCancellationTokenSource?.Cancel();
        _filterCancellationTokenSource?.Dispose();
        _filterCancellationTokenSource = null;

        CurrentFilterItemId = null;
        HasActiveFilter = false;
        CurrentFilterButtonText = Resources.Filter;
        ClearFilterGroups();
    }

    private void ClearFilterGroups()
    {
        FilterGroups.Clear();
        HasFilters = false;
    }

    private void UpdateFilterSelectionStates()
    {
        foreach (RankFilterGroupViewModel group in FilterGroups)
        {
            foreach (RankFilterOptionViewModel option in group.Items)
            {
                option.IsSelected = CurrentFilterItemId is null
                    ? string.IsNullOrWhiteSpace(option.Value)
                    : string.Equals(option.Value, CurrentFilterItemId, StringComparison.Ordinal);
            }
        }
    }

    private void CancelPendingLoad()
    {
        _currentRequestId++;
        _cancellationTokenSource?.Cancel();
        _cancellationTokenSource?.Dispose();
        _cancellationTokenSource = null;
        IsVideoLoading = false;
    }

    private void ResetPagination(RankSectionItemViewModel section)
    {
        if (section.Category.HasValue)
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
        RankSectionItemViewModel section,
        ShortDramaLeaderboardType type,
        string? filterItemId
    )
    {
        if (section.IsActorLeaderboard)
        {
            return "Actor";
        }

        if (section.Category is { } category)
        {
            string filterKey = string.IsNullOrWhiteSpace(filterItemId) ? "all" : filterItemId;
            return $"Leaderboard_{category}_{type}_{filterKey}";
        }

        return section.Type.ToString();
    }

    private async Task LoadDramaLeaderboardAsync(
        ShortDramaLeaderboardCategory category,
        ShortDramaLeaderboardType type,
        string? filterItemId,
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
            ShortDramaLeaderboardPage page = await _rankService.GetShortDramaLeaderboardAsync(
                category: category,
                type: type,
                filterItemId: filterItemId,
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
                            || Videos.Any(v => v.Drama?.Id == item.Id)
                        )
                        {
                            continue;
                        }

                        RankDramaItemViewModel vm = new(item, Videos.Count + 1);
                        Videos.Add(vm);
                        addedCount++;
                    }

                    if (SelectedSection is not null)
                    {
                        _videoCache[
                            GetCacheKey(
                                SelectedSection,
                                CurrentLeaderboardType,
                                CurrentFilterItemId
                            )
                        ] = [.. Videos];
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
                $"尝试加载红果短剧排行榜时出错. Category: {category}, Type: {type}, FilterItemId: {filterItemId}"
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
            ActorLeaderboardPage page = await _rankService.GetActorLeaderboardAsync(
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
                            || Actors.Any(v => v.ActorId == actorKey)
                        )
                        {
                            continue;
                        }

                        ActorItemViewModel vm = new(item)
                        {
                            Rank = item.Position > 0 ? item.Position : Actors.Count + 1,
                        };
                        Actors.Add(vm);
                        addedCount++;
                    }

                    if (SelectedSection is not null)
                    {
                        _actorCache[
                            GetCacheKey(
                                SelectedSection,
                                CurrentLeaderboardType,
                                CurrentFilterItemId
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
