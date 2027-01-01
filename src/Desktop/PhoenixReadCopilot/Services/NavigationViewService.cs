using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.Settings;
using PhoenixReadCopilot.Pages;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;
using Symbol = FluentIcons.Common.Symbol;

namespace PhoenixReadCopilot.Services;

/// <summary>
/// 导航视图条目管理服务实现.
/// </summary>
internal sealed class NavigationViewService : INavigationViewService
{
    private readonly INavigationService _navigationService;
    private readonly AppSettings _settings;
    private NavigationView? _navigationView;

    /// <inheritdoc/>
    public ObservableCollection<AppNavigationItemViewModel> MenuItems { get; } = [];

    /// <inheritdoc/>
    public ObservableCollection<AppNavigationItemViewModel> FooterItems { get; } = [];

    public NavigationViewService(
        INavigationService navigationService,
        ISettingsService settingsService
    )
    {
        _navigationService = navigationService;
        _settings = settingsService.Settings;

        foreach (AppNavigationItemViewModel item in CreateMenuItems())
        {
            MenuItems.Add(item);
        }

        foreach (AppNavigationItemViewModel item in CreateFooterItems())
        {
            FooterItems.Add(item);
        }

        RestoreInitialSelection();

        _settings.PropertyChanged += OnSettingsPropertyChanged;
    }

    /// <inheritdoc/>
    [MemberNotNull(nameof(_navigationView))]
    public void Initialize(NavigationView navigationView)
    {
        _navigationView = navigationView;
        _navigationView.BackRequested += OnBackRequested;
        _navigationView.ItemInvoked += OnItemInvoked;
        _navigationService.Navigated += OnNavigated;
        _navigationService.OverlayStateChanged += OnOverlayStateChanged;
    }

    /// <inheritdoc/>
    public void UnregisterEvents()
    {
        if (_navigationView is not null)
        {
            _navigationView.BackRequested -= OnBackRequested;
            _navigationView.ItemInvoked -= OnItemInvoked;
        }

        _navigationService.Navigated -= OnNavigated;
        _navigationService.OverlayStateChanged -= OnOverlayStateChanged;
        _settings.PropertyChanged -= OnSettingsPropertyChanged;
    }

    /// <inheritdoc/>
    public AppNavigationItemViewModel? GetSelectedItem(Type pageType)
    {
        return MenuItems.FirstOrDefault(p => p.PageKey == pageType.FullName)
            ?? FooterItems.FirstOrDefault(p => p.PageKey == pageType.FullName);
    }

    /// <inheritdoc/>
    public void SetNavItemVisibility(Type pageType, bool isVisible)
    {
        SetNavItemVisibility(pageType.FullName ?? string.Empty, isVisible);
    }

    /// <inheritdoc/>
    public void SetNavItemVisibility(string pageKey, bool isVisible)
    {
        AppNavigationItemViewModel? item = MenuItems.FirstOrDefault(p => p.PageKey == pageKey);
        if (item is not null)
        {
            item.IsVisible = isVisible;

            if (!isVisible && item.IsSelected)
            {
                AppNavigationItemViewModel? firstVisible = MenuItems.FirstOrDefault(p =>
                    p.IsVisible
                );
                firstVisible?.NavigateCommand.Execute(null);
            }
        }
    }

    private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null)
        {
            return;
        }

        Action? action = e.PropertyName switch
        {
            nameof(AppSettings.IsHomePageVisible) => () =>
                SetNavItemVisibility(typeof(HomePage), _settings.IsHomePageVisible),
            nameof(AppSettings.IsLeaderboardPageVisible) => () =>
                SetNavItemVisibility(typeof(LeaderboardPage), _settings.IsLeaderboardPageVisible),
            nameof(AppSettings.IsCalendarPageVisible) => () =>
                SetNavItemVisibility(typeof(CalendarPage), _settings.IsCalendarPageVisible),
            nameof(AppSettings.IsFilterPageVisible) => () =>
                SetNavItemVisibility(typeof(FilterPage), _settings.IsFilterPageVisible),
            nameof(AppSettings.IsCommunityPageVisible) => () =>
                SetNavItemVisibility(typeof(CommunityPage), _settings.IsCommunityPageVisible),
            nameof(AppSettings.IsNovelDiscoverPageVisible) => () =>
                SetNavItemVisibility(
                    typeof(NovelDiscoverPage),
                    _settings.IsNovelDiscoverPageVisible
                ),
            nameof(AppSettings.IsComicDiscoverPageVisible) => () =>
                SetNavItemVisibility(
                    typeof(ComicDiscoverPage),
                    _settings.IsComicDiscoverPageVisible
                ),
            nameof(AppSettings.IsAudiobookDiscoverPageVisible) => () =>
                SetNavItemVisibility(
                    typeof(AudiobookDiscoverPage),
                    _settings.IsAudiobookDiscoverPageVisible
                ),
            nameof(AppSettings.IsClassicDiscoverPageVisible) => () =>
                SetNavItemVisibility(
                    typeof(ClassicDiscoverPage),
                    _settings.IsClassicDiscoverPageVisible
                ),
            nameof(AppSettings.IsKnowledgeDiscoverPageVisible) => () =>
                SetNavItemVisibility(
                    typeof(KnowledgeDiscoverPage),
                    _settings.IsKnowledgeDiscoverPageVisible
                ),
            _ => null,
        };

        if (action is not null)
        {
            if (_navigationView?.DispatcherQueue is { HasThreadAccess: false } dq)
            {
                dq.TryEnqueue(() => action());
            }
            else
            {
                action();
            }
        }
    }

    private void OnBackRequested(NavigationView sender, NavigationViewBackRequestedEventArgs args)
    {
        _navigationService.GoBack();
    }

    private void OnItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        AppNavigationViewItem? item = args.InvokedItemContainer as AppNavigationViewItem;
        AppNavigationItemViewModel? context =
            item?.Tag as AppNavigationItemViewModel
            ?? args.InvokedItem as AppNavigationItemViewModel;
        context?.NavigateCommand.Execute(null);
    }

    private void OnNavigated(object? sender, Type pageType)
    {
        AppNavigationItemViewModel? item = GetSelectedItem(pageType);
        if (item is not null)
        {
            UpdateSelectedItem(item);
        }
    }

    private void OnOverlayStateChanged(object? sender, bool isOpen)
    {
        if (isOpen)
        {
            UpdateSelectedItem(null);
        }
        else if (_navigationView?.SelectedItem is null)
        {
            AppNavigationItemViewModel? item = MenuItems.FirstOrDefault(p =>
                p.PageKey == _settings.LastSelectedFeaturePage
            ) ?? FooterItems.FirstOrDefault(p => p.PageKey == _settings.LastSelectedFeaturePage);
            if (item is not null)
            {
                UpdateSelectedItem(item);
            }
        }
    }

    private void UpdateSelectedItem(AppNavigationItemViewModel? item)
    {
        foreach (AppNavigationItemViewModel m in MenuItems)
        {
            m.IsSelected = (m == item);
        }

        foreach (AppNavigationItemViewModel f in FooterItems)
        {
            f.IsSelected = (f == item);
        }

        _navigationView?.SelectedItem = item;
    }

    private void RestoreInitialSelection()
    {
        string lastSelectedPage = string.IsNullOrEmpty(_settings.LastSelectedFeaturePage)
            ? typeof(HomePage).FullName ?? string.Empty
            : _settings.LastSelectedFeaturePage;

        AppNavigationItemViewModel? initialItem = MenuItems.FirstOrDefault(p =>
            p.PageKey == lastSelectedPage && p.IsVisible
        )
            ?? FooterItems.FirstOrDefault(p => p.PageKey == lastSelectedPage && p.IsVisible)
            ?? MenuItems.FirstOrDefault(p => p.IsVisible)
            ?? FooterItems.FirstOrDefault(p => p.IsVisible);

        initialItem?.IsSelected = true;
    }

    private IReadOnlyList<AppNavigationItemViewModel> CreateMenuItems()
    {
        return
        [
            GetItem<HomePage>(Resources.Home, Symbol.Home, accessKey: "NH"),
            GetItem<LeaderboardPage>(Resources.Rank, Symbol.RibbonStar, accessKey: "NR"),
            GetItem<CalendarPage>(Resources.Calendar, Symbol.Calendar, accessKey: "NC"),
            GetItem<FilterPage>(Resources.Filter, Symbol.SlideSearch, accessKey: "NF"),
            GetItem<CommunityPage>(Resources.Community, Symbol.DesignIdeas, accessKey: "NM"),
            GetItem<NovelDiscoverPage>(Resources.Novel, Symbol.BookOpen, accessKey: "NN"),
            GetItem<ComicDiscoverPage>(Resources.Comic, Symbol.BookStar, accessKey: "NO"),
            GetItem<AudiobookDiscoverPage>(Resources.Audiobook, Symbol.Headphones, accessKey: "NA"),
            GetItem<ClassicDiscoverPage>(Resources.Classic, Symbol.Library, accessKey: "NL"),
            GetItem<KnowledgeDiscoverPage>(Resources.Knowledge, Symbol.Lightbulb, accessKey: "NK"),
        ];
    }

    private IReadOnlyList<AppNavigationItemViewModel> CreateFooterItems()
    {
        List<AppNavigationItemViewModel> list =
        [
            GetItem<UserSpacePage>(Resources.PersonalSpace, Symbol.Person, accessKey: "NP"),
            GetItem<SettingsPage>(Resources.Settings, Symbol.Settings, accessKey: "NS"),
        ];
        return list;
    }

    private AppNavigationItemViewModel GetItem<TPage>(
        string title,
        Symbol symbol,
        bool isSelected = false,
        string accessKey = ""
    )
        where TPage : Page
    {
        bool isVisible = _settings.GetPageVisible(typeof(TPage));
        return new AppNavigationItemViewModel(
            _navigationService,
            typeof(TPage),
            title,
            symbol,
            isSelected,
            accessKey: accessKey,
            isVisible: isVisible
        );
    }
}
