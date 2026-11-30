using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentIcons.Common;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.User;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Core;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 用户空间与个人主页视图模型（协调器核心：导航初始化、Section 切换与分页状态调度）.
/// </summary>
internal sealed partial class UserSpacePageViewModel : LayoutPageViewModelBase
{
    private readonly IUserService _userService;
    private readonly IAuthenticationService _authService;
    private readonly IFollowService _followService;
    private readonly ILikeService _likeService;
    private readonly IHistoryService _historyService;
    private readonly IFavoriteService _favoriteService;
    private readonly IViewLaterService _viewLaterService;
    private readonly IReservationService _reservationService;
    private readonly INavigationService _navigationService;
    private readonly INotificationService _notificationService;
    private readonly PinnerViewModel _pinnerViewModel;
    private readonly ILogger<UserSpacePageViewModel> _logger;
    private readonly DispatcherQueue _dispatcherQueue;

    private CancellationTokenSource? _loadingCts;
    private long _currentRequestId;
    private string _userId = string.Empty;
    private UserProfile? _phoenixProfile;
    private string _worksCursor = string.Empty;
    private string _circleCursor = string.Empty;
    private int _offset;
    private bool _isUninitializing;

    private readonly UserSpaceSectionItemViewModel _followsSection;
    private readonly UserSpaceSectionItemViewModel _fansSection;

    public event EventHandler? Initialized;
    public event EventHandler? SectionInitialized;
    public event EventHandler? DataUpdated;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmptyHolder))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool HasMore { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmptyHolder))]
    public partial bool IsEmpty { get; set; }

    public bool ShowEmptyHolder => !IsLoading && IsEmpty;

    [ObservableProperty]
    public partial string EmptyDescription { get; set; }

    [ObservableProperty]
    public partial Symbol EmptySymbol { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOpenFollows))]
    [NotifyPropertyChangedFor(nameof(CanOpenFans))]
    public partial bool IsMe { get; set; }

    [ObservableProperty]
    public partial bool IsAnonymous { get; set; }

    [ObservableProperty]
    public partial string UserName { get; set; }

    [ObservableProperty]
    public partial string HongguoId { get; set; }

    [ObservableProperty]
    public partial string AvatarUrl { get; set; }

    [ObservableProperty]
    public partial string BackgroundCoverUrl { get; set; }

    [ObservableProperty]
    public partial string Introduce { get; set; }

    [ObservableProperty]
    public partial bool IsVerified { get; set; }

    [ObservableProperty]
    public partial bool IsCreator { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FansCountText))]
    [NotifyPropertyChangedFor(nameof(CanOpenFans))]
    public partial long FansCount { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FollowCountText))]
    [NotifyPropertyChangedFor(nameof(CanOpenFollows))]
    public partial long FollowCount { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LikeCountText))]
    public partial long LikeCount { get; set; }

    public string FansCountText => FormatHelper.FormatCount(FansCount);
    public string FollowCountText => FormatHelper.FormatCount(FollowCount);
    public string LikeCountText => FormatHelper.FormatCount(LikeCount);

    public bool CanOpenFollows =>
        (IsMe && FollowCount > 0)
        || (!string.IsNullOrEmpty(_userId) && FollowCount > 0 && IsFollowsAccessible);
    public bool CanOpenFans =>
        (IsMe && FansCount > 0)
        || (!string.IsNullOrEmpty(_userId) && FansCount > 0 && IsFansAccessible);

    [ObservableProperty]
    public partial bool CanFollow { get; set; }

    [ObservableProperty]
    public partial bool IsFollowed { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOpenFans))]
    public partial bool IsFansAccessible { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOpenFollows))]
    public partial bool IsFollowsAccessible { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<string> Badges { get; set; }

    [ObservableProperty]
    public partial UserCard? Card { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<UserSpaceSectionItemViewModel> Sections { get; set; }

    [ObservableProperty]
    public partial UserSpaceSectionItemViewModel? SelectedSection { get; set; }

    [ObservableProperty]
    public partial IUserSpaceContentItem? CurrentContent { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DramaItemViewModel> Videos { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<UserVideoAlbumItemViewModel> VideoAlbums { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<UserShortVideoItemViewModel> ShortVideos { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<UserPostItemViewModel> Posts { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<UserBookItemViewModel> Books { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<UserAudiobookItemViewModel> Audiobooks { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<DailyReleaseItemViewModel> Reservations { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<UserReviewItemViewModel> Reviews { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<CircleFeedItemViewModel> CircleFeeds { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<UserItemViewModel> Relations { get; set; }

    public UserSpacePageViewModel(
        IUserService userService,
        IAuthenticationService authService,
        IFollowService followService,
        ILikeService likeService,
        IHistoryService historyService,
        IFavoriteService favoriteService,
        IViewLaterService viewLaterService,
        IReservationService reservationService,
        INavigationService navigationService,
        ISettingsService settingsService,
        INotificationService notificationService,
        PinnerViewModel pinnerViewModel,
        ILogger<UserSpacePageViewModel> logger,
        DispatcherQueue dispatcherQueue
    )
        : base(settingsService)
    {
        _userService = userService;
        _authService = authService;
        _followService = followService;
        _likeService = likeService;
        _historyService = historyService;
        _favoriteService = favoriteService;
        _viewLaterService = viewLaterService;
        _reservationService = reservationService;
        _navigationService = navigationService;
        _notificationService = notificationService;
        _pinnerViewModel = pinnerViewModel;
        _logger = logger;
        _dispatcherQueue = dispatcherQueue;

        _followsSection = new(
            "Follows",
            Resources.Follow,
            Symbol.PeopleCommunity,
            pageViewModel: this
        );
        _fansSection = new("Fans", Resources.Fans, Symbol.HeartPulse, pageViewModel: this);

        Sections = [];
        Videos = [];
        VideoAlbums = [];
        ShortVideos = [];
        Posts = [];
        Books = [];
        Audiobooks = [];
        Reservations = [];
        Reviews = [];
        CircleFeeds = [];
        Relations = [];
        Badges = [];

        SetupCollectionWatchers();

        _followService.FollowChanged += OnFollowServiceChanged;
        _likeService.LikeChanged += OnLikeServiceChanged;
        _authService.StateChanged += OnAuthStateChanged;

        EmptyDescription = Resources.NoSpecificData;
        EmptySymbol = Symbol.Warning;
        UserName = string.Empty;
        HongguoId = string.Empty;
        AvatarUrl = string.Empty;
        BackgroundCoverUrl = string.Empty;
        Introduce = string.Empty;

        NavColumnWidth = 260;
    }

    protected override string GetPageKey() => "UserSpacePage";

    public async Task InitializeAsync(object? parameter)
    {
        _isUninitializing = false;
        long requestId = ++_currentRequestId;
        _loadingCts?.Cancel();
        _loadingCts = new CancellationTokenSource();
        CancellationToken ct = _loadingCts.Token;

        IsLoading = true;
        try
        {
            (
                string targetUserId,
                string? targetSection,
                UserProfile? profile,
                string fallbackName,
                string fallbackAvatar
            ) = ParseNavigationParameter(parameter);

            _userId = targetUserId;

            if (!string.IsNullOrEmpty(targetUserId))
            {
                try
                {
                    profile ??= await _userService.GetUserProfileAsync(targetUserId, ct);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "获取网络用户资料失败: {UserId}", targetUserId);
                }
            }

            if (requestId != _currentRequestId || ct.IsCancellationRequested || _isUninitializing)
            {
                return;
            }

            _phoenixProfile = profile;
            ApplyProfile(profile, fallbackName, fallbackAvatar);

            if (!IsMe && !string.IsNullOrEmpty(targetUserId) && profile is not null)
            {
                _ = RefreshRelationAccessibilityAsync(
                    targetUserId,
                    profile.FollowCount > 0,
                    profile.FansCount > 0,
                    requestId,
                    ct
                );
            }

            if (IsMe && !_authService.IsAuthenticated)
            {
                FollowCount = await _followService.GetLocalFollowingsCountAsync(ct);
                IsFollowsAccessible = FollowCount > 0;
            }

            BuildSections(profile);

            UserSpaceSectionItemViewModel? initialSection = ResolveInitialSection(targetSection);
            SectionInitialized?.Invoke(this, EventArgs.Empty);
            Initialized?.Invoke(this, EventArgs.Empty);

            if (initialSection is not null)
            {
                await SelectSectionAsync(initialSection, force: true);
            }
            else
            {
                SelectedSection = null;
                IsEmpty = true;
                EmptyDescription = Resources.NoSpecificData;
                EmptySymbol = Symbol.Warning;
                IsLoading = false;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.LogError(ex, "初始化用户空间失败");
            IsEmpty = true;
            IsLoading = false;
        }
    }

    public void Uninitialize()
    {
        _isUninitializing = true;
        _followService.FollowChanged -= OnFollowServiceChanged;
        _likeService.LikeChanged -= OnLikeServiceChanged;
        _authService.StateChanged -= OnAuthStateChanged;
        _loadingCts?.Cancel();
    }

    /// <summary>
    /// 判断从导航栈返回时目标参数是否与当前已加载用户不一致，决定是否需要重新加载.
    /// </summary>
    public bool NeedsReloadForParameter(object? parameter)
    {
        if (string.IsNullOrEmpty(_userId) && _phoenixProfile is null && !IsMe)
        {
            return true;
        }

        (string targetUserId, _, _, _, _) = ParseNavigationParameter(parameter);
        return !string.Equals(targetUserId, _userId, StringComparison.Ordinal);
    }

    /// <summary>
    /// 从浮层子页返回缓存态个人空间时恢复事件订阅与状态，避免重复网络加载.
    /// </summary>
    public void ResumeAfterBack()
    {
        _isUninitializing = false;
        _followService.FollowChanged -= OnFollowServiceChanged;
        _followService.FollowChanged += OnFollowServiceChanged;
        _likeService.LikeChanged -= OnLikeServiceChanged;
        _likeService.LikeChanged += OnLikeServiceChanged;
        _authService.StateChanged -= OnAuthStateChanged;
        _authService.StateChanged += OnAuthStateChanged;
        IsAnonymous = IsMe && !_authService.IsAuthenticated;
    }

    private void OnAuthStateChanged(object? sender, bool isAuthenticated) =>
        _dispatcherQueue.TryEnqueue(() => IsAnonymous = IsMe && !isAuthenticated);

    public void SelectSection(UserSpaceSectionItemViewModel? section) =>
        _ = SelectSectionAsync(section);

    public async Task SelectSectionAsync(UserSpaceSectionItemViewModel? section, bool force = false)
    {
        if (section is null || _isUninitializing)
        {
            return;
        }

        if (!force && SelectedSection == section)
        {
            return;
        }

        SelectedSection = section;
        section.PageViewModel = this;

        if (section.SelectedSubTab is not null)
        {
            section.SelectedSubTab.PageViewModel = this;
            CurrentContent = section.SelectedSubTab;
        }
        else
        {
            CurrentContent = section;
        }

        await LoadSectionDataAsync(section, section.SelectedSubTab, reset: true);
    }

    public void SelectSubTab(UserSpaceSubTabItemViewModel? subTab) => _ = SelectSubTabAsync(subTab);

    public async Task SelectSubTabAsync(UserSpaceSubTabItemViewModel? subTab)
    {
        if (
            _isUninitializing
            || SelectedSection is null
            || subTab is null
            || SelectedSection.SelectedSubTab == subTab
        )
        {
            return;
        }

        SelectedSection.SelectedSubTab = subTab;
        subTab.PageViewModel = this;
        CurrentContent = subTab;
        await LoadSectionDataAsync(SelectedSection, subTab, reset: true);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (SelectedSection is not null && !_isUninitializing)
        {
            await LoadSectionDataAsync(
                SelectedSection,
                SelectedSection.SelectedSubTab,
                reset: true
            );
        }
    }

    [RelayCommand]
    public async Task LoadMoreAsync()
    {
        if (IsLoading || !HasMore || SelectedSection is null || _isUninitializing)
        {
            return;
        }

        await LoadSectionDataAsync(SelectedSection, SelectedSection.SelectedSubTab, reset: false);
    }

    public async Task LoadSectionDataAsync(
        UserSpaceSectionItemViewModel section,
        UserSpaceSubTabItemViewModel? subTab,
        bool reset = false
    )
    {
        if ((!reset && IsLoading) || _isUninitializing)
        {
            return;
        }

        long requestId;
        CancellationToken ct;

        if (reset)
        {
            requestId = ++_currentRequestId;
            _loadingCts?.Cancel();
            _loadingCts = new CancellationTokenSource();
            ct = _loadingCts.Token;

            ClearAllItemCollections();
            _worksCursor = string.Empty;
            _circleCursor = string.Empty;
            _offset = 0;
            HasMore = true;
            IsEmpty = false;
        }
        else
        {
            requestId = _currentRequestId;
            ct = _loadingCts?.Token ?? CancellationToken.None;
        }

        IsLoading = true;
        try
        {
            switch (section.Id)
            {
                case "History":
                    await LoadHistoryDataAsync(subTab, requestId, ct);
                    break;
                case "Favorite":
                    await LoadFavoriteDataAsync(subTab, requestId, ct);
                    break;
                case "ViewLater":
                    await LoadViewLaterDataAsync(subTab, requestId, ct);
                    break;
                case "Reservation":
                    await LoadReservationDataAsync(subTab, requestId, ct);
                    break;
                case "Works":
                    if (subTab?.Value is UserWorkSubTab.Review)
                    {
                        await LoadReviewsDataAsync(requestId, ct);
                    }
                    else
                    {
                        await LoadWorksDataAsync(subTab, requestId, ct);
                    }
                    break;
                case "Circle":
                    await LoadCircleDataAsync(subTab, requestId, ct);
                    break;
                case "Likes":
                    await LoadLikesDataAsync(subTab, requestId, ct);
                    break;
                case "Reviews":
                    await LoadReviewsDataAsync(requestId, ct);
                    break;
                case "Follows":
                    await LoadFollowsDataAsync(requestId, ct);
                    break;
                case "Fans":
                    await LoadFansDataAsync(requestId, ct);
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            if (requestId == _currentRequestId)
            {
                _logger.LogError(ex, "加载用户空间数据失败: Section={Section}", section.Id);
                if (reset)
                {
                    IsEmpty = true;
                    EmptyDescription = Resources.NoSpecificData;
                }
            }
        }
        finally
        {
            if (requestId == _currentRequestId && !_isUninitializing)
            {
                IsLoading = false;
                CheckEmptyState(section);
                DataUpdated?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private void ClearAllItemCollections()
    {
        Videos.Clear();
        VideoAlbums.Clear();
        ShortVideos.Clear();
        Posts.Clear();
        Books.Clear();
        Audiobooks.Clear();
        Reservations.Clear();
        Reviews.Clear();
        CircleFeeds.Clear();
        Relations.Clear();
    }

    private void SetupCollectionWatchers()
    {
        Videos.CollectionChanged += (_, _) => OnAnyCollectionChanged();
        VideoAlbums.CollectionChanged += (_, _) => OnAnyCollectionChanged();
        ShortVideos.CollectionChanged += (_, _) => OnAnyCollectionChanged();
        Posts.CollectionChanged += (_, _) => OnAnyCollectionChanged();
        Books.CollectionChanged += (_, _) => OnAnyCollectionChanged();
        Audiobooks.CollectionChanged += (_, _) => OnAnyCollectionChanged();
        Reservations.CollectionChanged += (_, _) => OnAnyCollectionChanged();
        Reviews.CollectionChanged += (_, _) => OnAnyCollectionChanged();
        CircleFeeds.CollectionChanged += (_, _) => OnAnyCollectionChanged();
        Relations.CollectionChanged += (_, _) => OnAnyCollectionChanged();
    }

    private bool HasActiveSectionContent(UserSpaceSectionItemViewModel section) =>
        section.Id switch
        {
            "History" or "Favorite" or "ViewLater" or "Likes" => Videos.Count > 0
                || VideoAlbums.Count > 0
                || ShortVideos.Count > 0
                || Posts.Count > 0
                || Books.Count > 0
                || Audiobooks.Count > 0,
            "Works" => Videos.Count > 0
                || VideoAlbums.Count > 0
                || Reservations.Count > 0
                || Reviews.Count > 0,
            "Reservation" or "Reservations" => Reservations.Count > 0,
            "Circle" => CircleFeeds.Count > 0,
            "Reviews" => Reviews.Count > 0,
            "Follows" or "Fans" => Relations.Count > 0,
            _ => Videos.Count > 0,
        };

    private void OnAnyCollectionChanged()
    {
        if (SelectedSection is not null && HasActiveSectionContent(SelectedSection))
        {
            IsEmpty = false;
        }
    }

    private void CheckEmptyState(UserSpaceSectionItemViewModel section)
    {
        IsEmpty = !HasActiveSectionContent(section);
        if (IsEmpty)
        {
            EmptyDescription = section.Id switch
            {
                "History" => Resources.NoHistory,
                "Favorite" => Resources.NoFavorite,
                "ViewLater" => Resources.NoViewLater,
                "Reservation" => Resources.NoReservation,
                "Follows" => Resources.NoFollows,
                "Fans" => Resources.NoFans,
                _ => Resources.NoSpecificData,
            };
            EmptySymbol = section.Id switch
            {
                "History" => Symbol.History,
                "Favorite" => Symbol.StarLineHorizontal3,
                "ViewLater" => Symbol.CalendarClock,
                "Reservation" => Symbol.Calendar,
                "Follows" => Symbol.PeopleEye,
                "Fans" => Symbol.People,
                _ => Symbol.Warning,
            };
        }
    }

    public void Search(string keyword) { }
}
