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

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 首页视图模型.
/// </summary>
internal sealed partial class HomePageViewModel : LayoutPageViewModelBase
{
    private const int CarouselLimit = 10;

    private readonly IRecommendService _recommendService;
    private readonly ISettingsService _settingsService;
    private readonly ILogger<HomePageViewModel> _logger;
    private readonly DispatcherQueue _dispatcherQueue;

    private readonly HomeSectionItemViewModel _recommendSection;
    private readonly HomeSectionItemViewModel _newArrivalSection;

    private string? _discoverCursor;
    private bool _hasMoreDiscover = true;
    private int _carouselSkippedCount;
    private readonly HashSet<string> _seenRecommendIds = [];

    private int _newArrivalOffset;
    private string? _newArrivalSessionId;
    private bool _hasMoreNewArrivals = true;
    private readonly HashSet<string> _seenNewArrivalIds = [];

    private bool _hasLoadedCarousel;
    private long _currentRequestId;
    private CancellationTokenSource? _videosCts;
    private CancellationTokenSource? _carouselCts;

    /// <summary>
    /// 是否正在加载短剧列表.
    /// </summary>
    [ObservableProperty]
    public partial bool IsDramaLoading { get; set; }

    /// <summary>
    /// 当前选中的首页分区.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRecommendSection), nameof(IsNewArrivalSection))]
    public partial HomeSectionItemViewModel? SelectedSection { get; set; }

    /// <summary>
    /// 当前是否选中推荐分区.
    /// </summary>
    public bool IsRecommendSection => SelectedSection?.SectionType != HomeSectionType.NewArrival;

    /// <summary>
    /// 当前是否选中上新分区.
    /// </summary>
    public bool IsNewArrivalSection => SelectedSection?.SectionType == HomeSectionType.NewArrival;

    /// <summary>
    /// 顶部轮播新剧列表（最多 10 条）.
    /// </summary>
    public ObservableCollection<DramaItemViewModel> CarouselDramas { get; } = [];

    /// <summary>
    /// 当前分区是否仍有更多数据可加载.
    /// </summary>
    public bool HasMoreCurrentDramas =>
        SelectedSection?.SectionType == HomeSectionType.NewArrival
            ? _hasMoreNewArrivals
            : _hasMoreDiscover;

    /// <summary>
    /// 当前分区是否已有数据.
    /// </summary>
    public bool HasCurrentDramas => CurrentDramas.Count > 0;

    /// <summary>
    /// 短剧列表已更新事件.
    /// </summary>
    public event EventHandler? VideoListUpdated;

    /// <summary>
    /// 推荐短剧列表.
    /// </summary>
    public ObservableCollection<DramaItemViewModel> RecommendedDramas { get; } = [];

    /// <summary>
    /// 上新短剧列表.
    /// </summary>
    public ObservableCollection<DramaItemViewModel> NewArrivalDramas { get; } = [];

    private ObservableCollection<DramaItemViewModel> CurrentDramas =>
        SelectedSection?.SectionType == HomeSectionType.NewArrival
            ? NewArrivalDramas
            : RecommendedDramas;

    public HomePageViewModel(
        IRecommendService recommendService,
        ILogger<HomePageViewModel> logger,
        DispatcherQueue dispatcherQueue,
        ISettingsService settingsService
    )
        : base(settingsService)
    {
        _recommendService = recommendService;
        _settingsService = settingsService;
        _logger = logger;
        _dispatcherQueue = dispatcherQueue;

        _recommendSection = new HomeSectionItemViewModel(
            HomeSectionType.Recommend,
            Resources.Recommended,
            this
        );
        _newArrivalSection = new HomeSectionItemViewModel(
            HomeSectionType.NewArrival,
            Resources.NewArrival,
            this
        );
        SelectedSection = _recommendSection;
    }

    /// <inheritdoc/>
    protected override string GetPageKey() => nameof(HomePage);

    /// <summary>
    /// 初始化首页轮播与当前选中分区数据.
    /// </summary>
    public async Task InitializeAsync()
    {
        List<Task> tasks = [];

        if (CurrentDramas.Count == 0 && HasMoreCurrentDramas)
        {
            tasks.Add(LoadVideosAsync());
        }

        if (
            !_hasLoadedCarousel
            && CarouselDramas.Count == 0
            && SelectedSection?.SectionType != HomeSectionType.Recommend
        )
        {
            tasks.Add(LoadCarouselAsync());
        }

        if (tasks.Count > 0)
        {
            await Task.WhenAll(tasks);
        }
    }

    /// <summary>
    /// 切换首页展示分区（推荐 / 上新）.
    /// </summary>
    public async Task SelectSectionAsync(HomeSectionType sectionType)
    {
        if (SelectedSection?.SectionType == sectionType)
        {
            return;
        }

        _videosCts?.Cancel();
        _videosCts?.Dispose();
        _videosCts = null;
        ++_currentRequestId;
        IsDramaLoading = false;

        SelectedSection =
            sectionType == HomeSectionType.NewArrival ? _newArrivalSection : _recommendSection;

        List<Task> tasks = [];
        if (CurrentDramas.Count == 0 && HasMoreCurrentDramas)
        {
            tasks.Add(LoadVideosAsync());
        }
        else
        {
            VideoListUpdated?.Invoke(this, EventArgs.Empty);
        }

        if (
            !_hasLoadedCarousel
            && (sectionType != HomeSectionType.Recommend || CurrentDramas.Count > 0)
        )
        {
            tasks.Add(LoadCarouselAsync());
        }

        if (tasks.Count > 0)
        {
            await Task.WhenAll(tasks);
        }
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        _videosCts?.Cancel();
        _videosCts?.Dispose();
        _videosCts = null;
        ++_currentRequestId;
        IsDramaLoading = false;

        if (SelectedSection?.SectionType == HomeSectionType.NewArrival)
        {
            NewArrivalDramas.Clear();
            _newArrivalOffset = 0;
            _newArrivalSessionId = null;
            _seenNewArrivalIds.Clear();
            _hasMoreNewArrivals = true;
        }
        else
        {
            RecommendedDramas.Clear();
            _discoverCursor = null;
            _carouselSkippedCount = 0;
            _seenRecommendIds.Clear();
            _hasMoreDiscover = true;
        }
        _hasLoadedCarousel = false;

        List<Task> tasks = [LoadVideosAsync()];
        if (SelectedSection?.SectionType == HomeSectionType.NewArrival)
        {
            tasks.Add(LoadCarouselAsync());
        }

        await Task.WhenAll(tasks);
    }

    /// <summary>
    /// 加载当前分区的下一页短剧数据.
    /// </summary>
    public async Task LoadVideosAsync()
    {
        if (IsDramaLoading || !HasMoreCurrentDramas)
        {
            return;
        }

        IsDramaLoading = true;
        long requestId = ++_currentRequestId;
        _videosCts?.Cancel();
        _videosCts?.Dispose();
        _videosCts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        CancellationToken ct = _videosCts.Token;
        HomeSectionType targetSection = SelectedSection?.SectionType ?? HomeSectionType.Recommend;

        try
        {
            if (targetSection == HomeSectionType.NewArrival)
            {
                await LoadNewArrivalDramasAsync(requestId, ct);
            }
            else
            {
                await LoadDiscoverVideosAsync(requestId, ct);
            }
        }
        finally
        {
            if (requestId == _currentRequestId)
            {
                _dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
                {
                    if (requestId == _currentRequestId)
                    {
                        IsDramaLoading = false;
                    }
                });
            }
        }
    }

    private async Task<(
        List<Drama> Dramas,
        string Cursor,
        bool HasMore
    )> FetchDiscoverDramaPageAsync(string? cursor, CancellationToken ct)
    {
        if (_settingsService.Settings.HideAiGeneratedContent)
        {
            DiscoverPage<Drama> page = await _recommendService.GetLiveDramaDiscoverPageAsync(
                cursor: cursor,
                cancellationToken: ct
            );
            List<Drama> liveDramas = [.. page.Items.Where(d => !string.IsNullOrWhiteSpace(d.Id))];
            return (liveDramas, page.Cursor, page.HasMore);
        }

        DiscoverPage<ComprehensiveDiscoverItem> comprehensivePage =
            await _recommendService.GetComprehensiveDiscoverPageAsync(
                cursor: cursor,
                cancellationToken: ct
            );
        List<Drama> dramas = [];
        foreach (ComprehensiveDiscoverItem item in comprehensivePage.Items)
        {
            if (item.Value is Drama drama && !string.IsNullOrWhiteSpace(drama.Id))
            {
                dramas.Add(drama);
            }
        }

        return (dramas, comprehensivePage.Cursor, comprehensivePage.HasMore);
    }

    private async Task LoadCarouselAsync()
    {
        _carouselCts?.Cancel();
        _carouselCts?.Dispose();
        _carouselCts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        CancellationToken ct = _carouselCts.Token;

        try
        {
            List<Drama> collected = [];
            HashSet<string> seenIds = [with(StringComparer.Ordinal)];
            string? cursor = null;
            bool hasMore = true;
            int safetyPages = 0;

            while (collected.Count < CarouselLimit && hasMore && safetyPages < 6)
            {
                safetyPages++;
                (List<Drama> pageDramas, string nextCursor, bool pageHasMore) =
                    await FetchDiscoverDramaPageAsync(cursor, ct);

                if (ct.IsCancellationRequested)
                {
                    return;
                }

                foreach (Drama drama in pageDramas)
                {
                    if (seenIds.Add(drama.Id))
                    {
                        collected.Add(drama);
                    }
                }

                cursor = nextCursor;
                hasMore = pageHasMore && !string.IsNullOrWhiteSpace(nextCursor);
            }

            _dispatcherQueue.TryEnqueue(() =>
            {
                if (ct.IsCancellationRequested)
                {
                    return;
                }

                CarouselDramas.Clear();
                AppendCarouselItems(collected);
                _hasLoadedCarousel = true;

                // 若推荐列表尚未加载，则复用发现页已拉取数据（跳过前 10 条轮播短剧）
                if (RecommendedDramas.Count == 0 && _discoverCursor is null)
                {
                    _carouselSkippedCount = 0;
                    _discoverCursor = cursor;
                    _hasMoreDiscover = hasMore;
                    int added = AppendDiscoverDramas(collected);
                    if (added > 0 && SelectedSection?.SectionType == HomeSectionType.Recommend)
                    {
                        VideoListUpdated?.Invoke(this, EventArgs.Empty);
                    }
                }
            });
        }
        catch (OperationCanceledException)
        {
            // 请求已取消，正常忽略
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"尝试加载首页发现轮播时出错.");
        }
    }

    private async Task LoadDiscoverVideosAsync(long requestId, CancellationToken ct)
    {
        if (!_hasMoreDiscover)
        {
            return;
        }

        try
        {
            int totalAdded = 0;
            int safetyPages = 0;
            List<Drama> carouselBuffer = _discoverCursor is null
                ? []
                : [.. CarouselDramas.Select(x => x.Drama)];
            HashSet<string> carouselSeen =
            [
                with(StringComparer.Ordinal),
                .. carouselBuffer.Select(d => d.Id),
            ];

            while (_hasMoreDiscover && safetyPages < 6)
            {
                safetyPages++;
                bool isInitialPage = _discoverCursor is null;
                (List<Drama> dramas, string nextCursor, bool pageHasMore) =
                    await FetchDiscoverDramaPageAsync(_discoverCursor, ct);

                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                TaskCompletionSource<(int Added, int CarouselCount)> tcs = new();
                _dispatcherQueue.TryEnqueue(() =>
                {
                    if (requestId != _currentRequestId || ct.IsCancellationRequested)
                    {
                        tcs.TrySetResult((0, CarouselDramas.Count));
                        return;
                    }

                    if (isInitialPage)
                    {
                        _carouselSkippedCount = 0;
                        carouselBuffer.Clear();
                        carouselSeen.Clear();
                        CarouselDramas.Clear();
                    }

                    if (!_hasLoadedCarousel || CarouselDramas.Count < CarouselLimit)
                    {
                        foreach (Drama d in dramas)
                        {
                            if (CarouselDramas.Count >= CarouselLimit)
                            {
                                break;
                            }

                            if (!string.IsNullOrWhiteSpace(d.Id) && carouselSeen.Add(d.Id))
                            {
                                carouselBuffer.Add(d);
                                CarouselDramas.Add(
                                    new DramaItemViewModel(d, VideoCardStyle.NewArrival)
                                );
                            }
                        }

                        if (CarouselDramas.Count >= CarouselLimit)
                        {
                            _hasLoadedCarousel = true;
                        }
                    }

                    _discoverCursor = nextCursor;
                    _hasMoreDiscover = pageHasMore && !string.IsNullOrWhiteSpace(nextCursor);
                    int addedCount = AppendDiscoverDramas(dramas);
                    tcs.TrySetResult((addedCount, CarouselDramas.Count));
                });

                (int added, int carouselCount) = await tcs.Task;
                totalAdded += added;
                if (
                    (carouselCount >= CarouselLimit && totalAdded >= CarouselLimit)
                    || !_hasMoreDiscover
                    || ct.IsCancellationRequested
                )
                {
                    break;
                }
            }

            if (CarouselDramas.Count > 0 && !_hasLoadedCarousel)
            {
                _hasLoadedCarousel = true;
            }

            if (totalAdded > 0 && requestId == _currentRequestId && !ct.IsCancellationRequested)
            {
                _dispatcherQueue.TryEnqueue(() =>
                {
                    if (requestId == _currentRequestId && !ct.IsCancellationRequested)
                    {
                        VideoListUpdated?.Invoke(this, EventArgs.Empty);
                    }
                });
            }
        }
        catch (OperationCanceledException)
        {
            // 请求已取消，正常忽略
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"尝试加载首页发现推荐短剧时出错.");
        }
    }

    private int AppendDiscoverDramas(List<Drama> dramas)
    {
        int addedCount = 0;
        foreach (Drama item in dramas)
        {
            if (_carouselSkippedCount < CarouselLimit)
            {
                _carouselSkippedCount++;
                continue;
            }

            if (_seenRecommendIds.Add(item.Id) && RecommendedDramas.All(v => v.Drama.Id != item.Id))
            {
                RecommendedDramas.Add(new DramaItemViewModel(item, VideoCardStyle.Recommend));
                addedCount++;
            }
        }

        return addedCount;
    }

    private async Task LoadNewArrivalDramasAsync(long requestId, CancellationToken ct)
    {
        if (!_hasMoreNewArrivals)
        {
            return;
        }

        try
        {
            int requestOffset = _newArrivalOffset;
            NewDramaRecommendationPage page =
                await _recommendService.GetNewDramaRecommendationsAsync(
                    offset: requestOffset,
                    sessionId: _newArrivalSessionId,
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

                int addedCount = ApplyNewArrivalPage(page, requestOffset);
                if (addedCount > 0)
                {
                    VideoListUpdated?.Invoke(this, EventArgs.Empty);
                }
            });
        }
        catch (OperationCanceledException)
        {
            // 请求已取消，正常忽略
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"尝试加载首页上新短剧时出错.");
        }
    }

    private int ApplyNewArrivalPage(NewDramaRecommendationPage page, int requestOffset)
    {
        bool hasValidNextOffset = page.NextOffset > requestOffset;
        _newArrivalOffset = page.NextOffset;
        _newArrivalSessionId = page.SessionId;
        _hasMoreNewArrivals = page.HasMore && hasValidNextOffset && page.Items.Count > 0;

        int addedCount = 0;
        foreach (Drama item in page.Items)
        {
            if (string.IsNullOrWhiteSpace(item.Id))
            {
                continue;
            }

            if (_seenNewArrivalIds.Add(item.Id) && NewArrivalDramas.All(v => v.Drama.Id != item.Id))
            {
                NewArrivalDramas.Add(new DramaItemViewModel(item, VideoCardStyle.NewArrival));
                addedCount++;
            }
        }

        return addedCount;
    }

    private void AppendCarouselItems(IReadOnlyList<Drama> items)
    {
        foreach (Drama item in items)
        {
            if (CarouselDramas.Count >= CarouselLimit)
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(item.Id))
            {
                continue;
            }

            CarouselDramas.Add(new DramaItemViewModel(item, VideoCardStyle.NewArrival));
        }
    }
}
