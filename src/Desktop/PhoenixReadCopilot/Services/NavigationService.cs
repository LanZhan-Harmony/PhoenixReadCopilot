using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Core.Models.Settings;
using PhoenixReadCopilot.Pages;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Windows;

namespace PhoenixReadCopilot.Services;

/// <summary>
/// 页面导航服务实现.
/// </summary>
internal sealed class NavigationService : INavigationService
{
    private readonly IPageService _pageService;
    private readonly IWindowService _windowService;
    private readonly AppSettings _settings;

    private Frame? _frame;
    private Frame? _overFrame;
    private object? _currentVideoPlayerParameter;
    private bool _isTopNavBarShown;

    /// <inheritdoc/>
    public event EventHandler<Type>? Navigated;

    /// <inheritdoc/>
    public event EventHandler<Type>? OverlayNavigated;

    /// <inheritdoc/>
    public event EventHandler<bool>? OverlayStateChanged;

    /// <inheritdoc/>
    public event EventHandler? SubPageStatusChanged;

    /// <summary>
    /// 主页面导航框架.
    /// </summary>
    public Frame? Frame
    {
        get => _frame;
        set
        {
            UnregisterFrameEvents();
            _frame = value;
            RegisterFrameEvents();
        }
    }

    /// <summary>
    /// 浮层导航框架.
    /// </summary>
    public Frame? OverlayFrame
    {
        get => _overFrame;
        set
        {
            UnregisterOverlayEvents();
            _overFrame = value;
            RegisterOverlayEvents();
        }
    }

    /// <inheritdoc/>
    public bool CanGoBack => IsOverlayOpen || (_frame is not null && _frame.CanGoBack);

    /// <inheritdoc/>
    public bool IsOverlayOpen
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                OverlayStateChanged?.Invoke(this, value);
                CheckSubPageStatus();
            }
        }
    }

    /// <inheritdoc/>
    public bool IsTopNavBarShown
    {
        get => _isTopNavBarShown;
        set
        {
            if (_isTopNavBarShown != value)
            {
                _isTopNavBarShown = value;
                _settings.IsTopNavBarShown = value;
                SubPageStatusChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <inheritdoc/>
    public bool IsFavoritePage { get; private set; }

    /// <inheritdoc/>
    public bool IsHistoryPage { get; private set; }

    /// <inheritdoc/>
    public bool IsViewLaterPage { get; private set; }

    public NavigationService(
        IPageService pageService,
        ISettingsService settingsService,
        IWindowService windowService
    )
    {
        _pageService = pageService;
        _settings = settingsService.Settings;
        _windowService = windowService;
        _isTopNavBarShown = _settings.IsTopNavBarShown;
        _settings.PropertyChanged += OnSettingsPropertyChanged;
    }

    /// <summary>
    /// 初始化导航框架.
    /// </summary>
    public void Initialize(Frame navFrame, Frame overFrame)
    {
        Frame = navFrame;
        OverlayFrame = overFrame;
    }

    /// <inheritdoc/>
    public bool NavigateTo(string pageKey, object? parameter = null, bool clearNavigation = false)
    {
        Type pageType = _pageService.GetPageType(pageKey);
        return NavigateTo(pageType, parameter, clearNavigation);
    }

    /// <inheritdoc/>
    public bool NavigateTo(Type pageType, object? parameter = null, bool clearNavigation = false)
    {
        if (_frame is null)
        {
            throw new InvalidOperationException("导航框架未初始化.");
        }

        ActiveMainWindow();
        string lastSelectedPage = _settings.LastSelectedFeaturePage;
        if (IsOverlayOpen)
        {
            IsOverlayOpen = false;
            _frame.Opacity = 1;
            if (_overFrame?.Content is VideoPlayerPage vPage)
            {
                vPage.ViewModel.Clean();
                vPage.OnOverlayHidden();
            }
            else if (_overFrame?.Content is NovelPage nPage)
            {
                nPage.ViewModel.Clean();
                _overFrame.Navigate(typeof(Page));
                _overFrame.Content = null;
            }
            else if (_overFrame is not null)
            {
                _overFrame.Navigate(typeof(Page));
                _overFrame.Content = null;
            }
            _overFrame?.BackStack.Clear();
            CheckSubPageStatus();

            if (pageType.FullName == lastSelectedPage)
            {
                return true;
            }
        }

        if (
            lastSelectedPage == pageType.FullName
            && _frame.Content is not null
            && _frame.Content.GetType().FullName == lastSelectedPage
        )
        {
            if (parameter is not null && _frame.Content is UserSpacePage userSpacePage)
            {
                _ = userSpacePage.ViewModel.InitializeAsync(parameter);
            }
            return true;
        }

        bool isFirstNavigation = _frame.Content is null;
        _settings.LastSelectedFeaturePage = pageType.FullName ?? string.Empty;
        bool navigated = _frame.Navigate(
            pageType,
            parameter,
            new EntranceNavigationTransitionInfo()
        );
        if (clearNavigation || isFirstNavigation)
        {
            _frame.BackStack.Clear();
        }
        return navigated;
    }

    /// <inheritdoc/>
    public bool NavigateToOver(string pageKey, object? parameter = null)
    {
        Type pageType = _pageService.GetPageType(pageKey);
        return NavigateToOver(pageType, parameter);
    }

    /// <inheritdoc/>
    public bool NavigateToOver(Type pageType, object? parameter = null)
    {
        if (_overFrame is null)
        {
            throw new InvalidOperationException("浮层导航框架未初始化.");
        }

        bool wasOverlayOpen = IsOverlayOpen;
        if (_overFrame.BackStack.Count > 0)
        {
            _overFrame.BackStack.Clear();
        }

        ActiveMainWindow();
        _frame?.Opacity = 0;
        if (
            pageType == typeof(VideoPlayerPage)
            && _overFrame.Content is VideoPlayerPage page
            && page.ViewModel.MatchesPreferredPlayerType()
        )
        {
            IsOverlayOpen = true;
            _currentVideoPlayerParameter = parameter;
            page.PrepareForReuse();
            if (parameter is PlayableMedia playable)
            {
                _ = page.ViewModel.InitializePageAsync(playable);
            }
            CheckSubPageStatus();
            OverlayNavigated?.Invoke(this, typeof(VideoPlayerPage));
            return true;
        }

        bool isPlayerPage = pageType == typeof(VideoPlayerPage);
        VideoPlayerPage? leavingPlayerPage = _overFrame.Content as VideoPlayerPage;
        object? leavingPlayerParameter = _currentVideoPlayerParameter;
        if (leavingPlayerPage is not null)
        {
            PlayableMedia snapshot = leavingPlayerPage.ViewModel.BuildPlayableSnapshot();
            if (!string.IsNullOrWhiteSpace(snapshot.MediaId))
            {
                leavingPlayerParameter = _currentVideoPlayerParameter
                    is PlayableMedia previousPlayable
                    ? snapshot with
                    {
                        LocalEntry = previousPlayable.LocalEntry,
                        ShortVideoPlaylist = previousPlayable.ShortVideoPlaylist,
                        TrailerVideoIds = previousPlayable.TrailerVideoIds,
                    }
                    : snapshot;
            }
        }

        if (isPlayerPage)
        {
            _currentVideoPlayerParameter = parameter;
            // 先折叠主视图并暂停首页后台轮播，避免透明播放页在入场渲染瞬间透出首页残留
            IsOverlayOpen = true;
        }

        bool navigated = _overFrame.Navigate(
            pageType,
            parameter,
            new EntranceNavigationTransitionInfo()
        );
        if (!wasOverlayOpen)
        {
            // 上一个浮层已处于关闭缓存态，避免新浮层返回栈回退到已关闭的播放页
            _overFrame.BackStack.Clear();
        }
        else if (
            leavingPlayerPage is not null
            && _overFrame.BackStack.Count > 0
            && _overFrame.BackStack[^1].SourcePageType == typeof(VideoPlayerPage)
        )
        {
            // 离开 VideoPlayerPage 时保存当前集数与进度快照到返回栈
            _overFrame.BackStack[^1] = new PageStackEntry(
                typeof(VideoPlayerPage),
                leavingPlayerParameter,
                new EntranceNavigationTransitionInfo()
            );
        }
        IsOverlayOpen = true;
        CheckSubPageStatus();
        return navigated;
    }

    /// <inheritdoc/>
    public bool GoBack()
    {
        if (_overFrame is null || _frame is null)
        {
            return false;
        }

        if (IsOverlayOpen)
        {
            for (int i = _overFrame.BackStack.Count - 1; i >= 0; i--)
            {
                if (_overFrame.BackStack[i].SourcePageType == typeof(Page))
                {
                    _overFrame.BackStack.RemoveAt(i);
                }
            }

            if (_overFrame.CanGoBack)
            {
                _overFrame.GoBack();
            }
            else
            {
                if (_overFrame.Content is VideoPlayerPage vPage)
                {
                    vPage.ViewModel.Clean();
                    vPage.OnOverlayHidden();
                }
                else if (_overFrame.Content is NovelPage nPage)
                {
                    nPage.ViewModel.Clean();
                    _overFrame.Navigate(typeof(Page));
                    _overFrame.Content = null;
                }
                else
                {
                    _overFrame.Navigate(typeof(Page));
                    _overFrame.Content = null;
                }
                _overFrame.BackStack.Clear();
                IsOverlayOpen = false;
                _frame.Opacity = 1;
                _frame.Focus(FocusState.Programmatic);
            }

            CheckSubPageStatus();
            return true;
        }

        if (_frame.CanGoBack)
        {
            _frame.GoBack();
            return true;
        }

        return false;
    }

    /// <inheritdoc/>
    public void Search(string keyword)
    {
        if (_overFrame?.Content is SearchPage page)
        {
            _ = page.ViewModel.SearchAsync(keyword);
            return;
        }

        NavigateToOver(typeof(SearchPage), keyword);
    }

    /// <inheritdoc/>
    public void SearchInRegion(string keyword)
    {
        ActiveUserSpacePage?.ViewModel.Search(keyword);
    }

    /// <inheritdoc/>
    public bool IsUserSpacePage => ActiveUserSpacePage is not null;

    /// <inheritdoc/>
    public IReadOnlyList<string> GetRegionSearchSuggestions(string keyword, int maxResults = 8) =>
        ActiveUserSpacePage?.ViewModel.GetSearchSuggestions(keyword, maxResults) ?? [];

    private UserSpacePage? ActiveUserSpacePage =>
        IsOverlayOpen ? _overFrame?.Content as UserSpacePage : _frame?.Content as UserSpacePage;

    private void RegisterFrameEvents()
    {
        if (_frame is not null)
        {
            _frame.CacheSize = 0;
            _frame.Navigated += OnFrameNavigated;
        }
    }

    private void UnregisterFrameEvents()
    {
        _frame?.Navigated -= OnFrameNavigated;
    }

    private void RegisterOverlayEvents()
    {
        _overFrame?.Navigated += OnOverlayNavigated;
    }

    private void UnregisterOverlayEvents()
    {
        _overFrame?.Navigated -= OnOverlayNavigated;
    }

    private void OnFrameNavigated(object sender, NavigationEventArgs e)
    {
        _settings.LastSelectedFeaturePage = e.SourcePageType.FullName ?? string.Empty;
        CheckSubPageStatus();
        Navigated?.Invoke(this, e.SourcePageType);
    }

    private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        Type? hiddenPageType = e.PropertyName switch
        {
            nameof(AppSettings.IsHomePageVisible) when !_settings.IsHomePageVisible =>
                typeof(HomePage),
            nameof(AppSettings.IsLeaderboardPageVisible) when !_settings.IsLeaderboardPageVisible =>
                typeof(LeaderboardPage),
            nameof(AppSettings.IsCalendarPageVisible) when !_settings.IsCalendarPageVisible =>
                typeof(CalendarPage),
            nameof(AppSettings.IsFilterPageVisible) when !_settings.IsFilterPageVisible =>
                typeof(FilterPage),
            _ => null,
        };

        if (hiddenPageType is null)
        {
            return;
        }

        if (_frame?.DispatcherQueue is { HasThreadAccess: false } dq)
        {
            dq.TryEnqueue(() => RemoveHiddenPageFromBackStack(hiddenPageType));
        }
        else
        {
            RemoveHiddenPageFromBackStack(hiddenPageType);
        }
    }

    private void RemoveHiddenPageFromBackStack(Type hiddenPageType)
    {
        if (_frame is null || _frame.BackStack.Count == 0)
        {
            return;
        }

        bool removed = false;
        for (int i = _frame.BackStack.Count - 1; i >= 0; i--)
        {
            if (_frame.BackStack[i].SourcePageType == hiddenPageType)
            {
                _frame.BackStack.RemoveAt(i);
                removed = true;
            }
        }

        if (!removed)
        {
            return;
        }

        for (int i = _frame.BackStack.Count - 1; i > 0; i--)
        {
            if (_frame.BackStack[i].SourcePageType == _frame.BackStack[i - 1].SourcePageType)
            {
                _frame.BackStack.RemoveAt(i);
            }
        }

        Type? currentPageType = _frame.Content?.GetType();
        while (_frame.BackStack.Count > 0 && _frame.BackStack[^1].SourcePageType == currentPageType)
        {
            _frame.BackStack.RemoveAt(_frame.BackStack.Count - 1);
        }

        CheckSubPageStatus();
    }

    private void OnOverlayNavigated(object sender, NavigationEventArgs e)
    {
        if (e.SourcePageType == typeof(VideoPlayerPage))
        {
            _currentVideoPlayerParameter = e.Parameter;
        }

        CheckSubPageStatus();
        OverlayNavigated?.Invoke(this, e.SourcePageType);
    }

    private void CheckSubPageStatus()
    {
        if (!IsOverlayOpen && _frame?.Content is UserSpacePage userSpacePage)
        {
            string? sectionId = userSpacePage.ViewModel.SelectedSection?.Id;
            IsFavoritePage = userSpacePage.ViewModel.IsMe && sectionId == "Favorite";
            IsHistoryPage = userSpacePage.ViewModel.IsMe && sectionId == "History";
            IsViewLaterPage = userSpacePage.ViewModel.IsMe && sectionId == "ViewLater";
        }
        else
        {
            IsFavoritePage = false;
            IsHistoryPage = false;
            IsViewLaterPage = false;
        }

        SubPageStatusChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ActiveMainWindow() => _windowService.GetWindow<MainWindow>()?.Activate();
}
