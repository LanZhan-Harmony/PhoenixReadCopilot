using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentIcons.Common;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.User;
using PhoenixReadCopilot.Core.Services;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Core;
using PhoenixReadCopilot.ViewModels.Items;
using ZLogger;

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
    private readonly IVideoDownloadService _downloadService;
    private readonly UserSpaceDeleteCoordinator _deleteCoordinator;
    private readonly INotificationService _notificationService;
    private readonly PinnerViewModel _pinnerViewModel;
    private readonly ILogger<UserSpacePageViewModel> _logger;
    private readonly DispatcherQueue _dispatcherQueue;

    private CancellationTokenSource? _loadingCts;
    private readonly DownloadFolderWatcher _downloadWatcher;
    private long _currentRequestId;
    private string _userId = string.Empty;
    private object? _lastNavigationParameter;
    private UserProfile? _phoenixProfile;
    private string _worksCursor = string.Empty;
    private string _circleCursor = string.Empty;
    private readonly HashSet<string> _seenCirclePostIds = [with(StringComparer.Ordinal)];
    private readonly HashSet<string> _seenCircleShortVideoIds = [with(StringComparer.Ordinal)];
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

    [ObservableProperty]
    public partial bool IsSearchActive { get; set; }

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
    public partial string LargeAvatarUrl { get; set; }

    [ObservableProperty]
    public partial string BackgroundCoverUrl { get; set; }

    [ObservableProperty]
    public partial string Description { get; set; }

    [ObservableProperty]
    public partial bool IsVerified { get; set; }

    [ObservableProperty]
    public partial bool IsCreator { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FollowerCountText))]
    [NotifyPropertyChangedFor(nameof(CanOpenFans))]
    public partial long FollowerCount { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FollowingCountText))]
    [NotifyPropertyChangedFor(nameof(CanOpenFollows))]
    public partial long FollowingCount { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LikeCountText))]
    public partial long LikeCount { get; set; }

    public string FollowerCountText => FormatHelper.FormatCount(FollowerCount);
    public string FollowingCountText => FormatHelper.FormatCount(FollowingCount);
    public string LikeCountText => FormatHelper.FormatCount(LikeCount);

    public bool CanOpenFollows =>
        (IsMe && FollowingCount > 0)
        || (!string.IsNullOrEmpty(_userId) && FollowingCount > 0 && IsFollowsAccessible);
    public bool CanOpenFans =>
        (IsMe && FollowerCount > 0)
        || (!string.IsNullOrEmpty(_userId) && FollowerCount > 0 && IsFansAccessible);

    [ObservableProperty]
    public partial bool CanFollow { get; set; }

    [ObservableProperty]
    public partial bool IsFollowing { get; set; }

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
    public partial ObservableCollection<DramaItemViewModel> Dramas { get; set; }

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
        IVideoDownloadService downloadService,
        IDialogService dialogService,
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
        _downloadService = downloadService;
        _deleteCoordinator = new UserSpaceDeleteCoordinator(
            historyService,
            favoriteService,
            viewLaterService,
            likeService,
            reservationService,
            followService,
            downloadService,
            dialogService
        );
        _notificationService = notificationService;
        _pinnerViewModel = pinnerViewModel;
        _logger = logger;
        _downloadWatcher = new DownloadFolderWatcher(logger);
        _dispatcherQueue = dispatcherQueue;

        _followsSection = new("Follows", Resources.Follow, Symbol.PeopleEye, pageViewModel: this);
        _fansSection = new("Fans", Resources.Fans, Symbol.PeopleCommunity, pageViewModel: this);

        Sections = [];
        Dramas = [];
        VideoAlbums = [];
        ShortVideos = [];
        Posts = [];
        Books = [];
        Audiobooks = [];
        Reservations = [];
        Reviews = [];
        Relations = [];
        Badges = [];

        SetupCollectionWatchers();
        InitializeManagementWatchers();

        _followService.FollowChanged += OnFollowServiceChanged;
        _likeService.LikeChanged += OnLikeServiceChanged;
        _historyService.HistoryChanged += OnHistoryServiceChanged;
        _authService.StateChanged += OnAuthStateChanged;
        _downloadWatcher.FolderChanged += OnDownloadWatcherFolderChanged;

        EmptyDescription = Resources.NoSpecificData;
        EmptySymbol = Symbol.Warning;
        UserName = string.Empty;
        HongguoId = string.Empty;
        AvatarUrl = string.Empty;
        LargeAvatarUrl = string.Empty;
        BackgroundCoverUrl = string.Empty;
        Description = string.Empty;
    }

    protected override string GetPageKey() => "UserSpacePage";

    protected override double GetDefaultNavColumnWidth() => 260d;

    public async Task InitializeAsync(object? parameter)
    {
        _isUninitializing = false;
        _lastNavigationParameter = parameter;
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
                    _logger.ZLogWarning(ex, $"获取网络用户资料失败: {targetUserId}");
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
                    profile.FollowingCount > 0,
                    profile.FollowerCount > 0,
                    requestId,
                    ct
                );
            }

            if (IsMe && !_authService.IsAuthenticated)
            {
                FollowingCount = await _followService.GetLocalFollowingsCountAsync(ct);
                IsFollowsAccessible = FollowingCount > 0;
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
            _logger.ZLogError(ex, $"初始化用户空间失败");
            IsEmpty = true;
            IsLoading = false;
        }
    }

    public void Uninitialize()
    {
        _isUninitializing = true;
        StopDownloadFolderWatcher();
        _followService.FollowChanged -= OnFollowServiceChanged;
        _likeService.LikeChanged -= OnLikeServiceChanged;
        _historyService.HistoryChanged -= OnHistoryServiceChanged;
        _authService.StateChanged -= OnAuthStateChanged;
        _reservationService.ReservationChanged -= OnReservationServiceChanged;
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
        _historyService.HistoryChanged -= OnHistoryServiceChanged;
        _historyService.HistoryChanged += OnHistoryServiceChanged;
        _authService.StateChanged -= OnAuthStateChanged;
        _authService.StateChanged += OnAuthStateChanged;
        _reservationService.ReservationChanged -= OnReservationServiceChanged;
        _reservationService.ReservationChanged += OnReservationServiceChanged;
        IsAnonymous = IsMe && !_authService.IsAuthenticated;
        if (SelectedSection?.Id == "Downloads")
        {
            StartDownloadFolderWatcher();
        }
        else if (IsMe && SelectedSection?.Id == "History")
        {
            _ = LoadSectionDataAsync(
                SelectedSection,
                SelectedSection.SelectedSubTab,
                reset: true,
                forceRefresh: true
            );
        }
    }

    private void OnHistoryServiceChanged(object? sender, HistoryChangedEventArgs e)
    {
        if (_isUninitializing || !IsMe || SelectedSection?.Id != "History" || IsSelectionMode)
        {
            return;
        }

        if (e.ContentType is not null)
        {
            PhoenixContentType activeType = SelectedSection.SelectedSubTab?.Value
                is PhoenixContentType t
                ? t
                : PhoenixContentType.Drama;
            if (e.ContentType.Value != activeType)
            {
                return;
            }
        }

        _dispatcherQueue.TryEnqueue(() =>
        {
            if (_isUninitializing || !IsMe || SelectedSection?.Id != "History" || IsSelectionMode)
            {
                return;
            }

            if (e.ContentType is not null)
            {
                PhoenixContentType activeType = SelectedSection.SelectedSubTab?.Value
                    is PhoenixContentType t
                    ? t
                    : PhoenixContentType.Drama;
                if (e.ContentType.Value != activeType)
                {
                    return;
                }
            }

            _ = LoadSectionDataAsync(
                SelectedSection,
                SelectedSection.SelectedSubTab,
                reset: true,
                forceRefresh: true
            );
        });
    }

    private void OnAuthStateChanged(object? sender, bool isAuthenticated) =>
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (_isUninitializing)
            {
                return;
            }

            if (
                IsMe
                || (
                    isAuthenticated
                    && string.Equals(
                        _userId,
                        _authService.CurrentUser?.Id,
                        StringComparison.Ordinal
                    )
                )
            )
            {
                _ = InitializeAsync(_lastNavigationParameter);
                return;
            }

            IsAnonymous = IsMe && !isAuthenticated;
        });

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
        if (IsMe && section != _followsSection && section != _fansSection)
        {
            _settings.UserSpacePageLastSelectedSectionId = section.Id;
        }

        section.PageViewModel = this;
        ExitSelectionModeOnSectionSwitch();

        if (section.Id == "Downloads")
        {
            StartDownloadFolderWatcher();
        }
        else
        {
            StopDownloadFolderWatcher();
        }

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

        if (SelectedSection.Id == "Circle")
        {
            CheckEmptyState(SelectedSection);
            bool isCurrentEmpty = IsCircleVideoSubTab(subTab)
                ? ShortVideos.Count == 0
                : Posts.Count == 0;
            if (isCurrentEmpty && !IsSearchActive && HasMore && !IsLoading)
            {
                await LoadSectionDataAsync(SelectedSection, subTab, reset: false);
            }
            else
            {
                DataUpdated?.Invoke(this, EventArgs.Empty);
            }

            return;
        }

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
                reset: true,
                forceRefresh: true
            );
        }
    }

    [RelayCommand]
    public async Task LoadMoreAsync()
    {
        if (IsLoading || !HasMore || IsSearchActive || SelectedSection is null || _isUninitializing)
        {
            return;
        }

        await LoadSectionDataAsync(SelectedSection, SelectedSection.SelectedSubTab, reset: false);
    }

    private bool _isForceRefresh;

    public async Task LoadSectionDataAsync(
        UserSpaceSectionItemViewModel section,
        UserSpaceSubTabItemViewModel? subTab,
        bool reset = false,
        bool forceRefresh = false
    )
    {
        if ((!reset && IsLoading) || _isUninitializing)
        {
            return;
        }

        _isForceRefresh = forceRefresh;

        long requestId;
        CancellationToken ct;

        if (reset)
        {
            requestId = ++_currentRequestId;
            _loadingCts?.Cancel();
            _loadingCts = new CancellationTokenSource();
            ct = _loadingCts.Token;

            ResetSearchSnapshot();
            ClearAllItemCollections();
            _worksCursor = string.Empty;
            _circleCursor = string.Empty;
            _seenCirclePostIds.Clear();
            _seenCircleShortVideoIds.Clear();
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
                case "Downloads":
                    await LoadDownloadsDataAsync(subTab, requestId, ct);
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
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (requestId == _currentRequestId)
            {
                _logger.ZLogError(ex, $"加载用户空间数据失败: Section={section.Id}");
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
        Dramas.Clear();
        VideoAlbums.Clear();
        ShortVideos.Clear();
        Posts.Clear();
        Books.Clear();
        Audiobooks.Clear();
        Reservations.Clear();
        Reviews.Clear();
        Relations.Clear();
    }

    private void SetupCollectionWatchers()
    {
        Dramas.CollectionChanged += (_, _) => OnAnyCollectionChanged();
        VideoAlbums.CollectionChanged += (_, _) => OnAnyCollectionChanged();
        ShortVideos.CollectionChanged += (_, _) => OnAnyCollectionChanged();
        Posts.CollectionChanged += (_, _) => OnAnyCollectionChanged();
        Books.CollectionChanged += (_, _) => OnAnyCollectionChanged();
        Audiobooks.CollectionChanged += (_, _) => OnAnyCollectionChanged();
        Reservations.CollectionChanged += (_, _) => OnAnyCollectionChanged();
        Reviews.CollectionChanged += (_, _) => OnAnyCollectionChanged();
        Relations.CollectionChanged += (_, _) => OnAnyCollectionChanged();
    }

    private bool HasActiveSectionContent(UserSpaceSectionItemViewModel section) =>
        section.Id switch
        {
            "History" or "Favorite" or "ViewLater" or "Likes" or "Downloads" => Dramas.Count > 0
                || VideoAlbums.Count > 0
                || ShortVideos.Count > 0
                || Posts.Count > 0
                || Books.Count > 0
                || Audiobooks.Count > 0,
            "Works" => Dramas.Count > 0
                || VideoAlbums.Count > 0
                || Reservations.Count > 0
                || Reviews.Count > 0,
            "Reservation" or "Reservations" => Reservations.Count > 0,
            "Circle" => IsCircleVideoSubTab(section.SelectedSubTab)
                ? ShortVideos.Count > 0
                : Posts.Count > 0,
            "Reviews" => Reviews.Count > 0,
            "Follows" or "Fans" => Relations.Count > 0,
            _ => Dramas.Count > 0,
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
                "Downloads" => Resources.NoDownloadedContent,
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
                "Downloads" => Symbol.ArrowDownload,
                "Follows" => Symbol.PeopleEye,
                "Fans" => Symbol.People,
                _ => Symbol.Warning,
            };
        }
    }

    private readonly List<DramaItemViewModel> _snapshotVideos = [];
    private readonly List<UserVideoAlbumItemViewModel> _snapshotVideoAlbums = [];
    private readonly List<UserShortVideoItemViewModel> _snapshotShortVideos = [];
    private readonly List<UserPostItemViewModel> _snapshotPosts = [];
    private readonly List<UserBookItemViewModel> _snapshotBooks = [];
    private readonly List<UserAudiobookItemViewModel> _snapshotAudiobooks = [];
    private readonly List<DailyReleaseItemViewModel> _snapshotReservations = [];
    private readonly List<UserReviewItemViewModel> _snapshotReviews = [];
    private readonly List<UserItemViewModel> _snapshotRelations = [];

    /// <summary>
    /// 从当前已加载的内存集合中提取本地搜索建议.
    /// </summary>
    public IReadOnlyList<string> GetSearchSuggestions(string keyword, int maxResults = 8)
    {
        if (maxResults <= 0)
        {
            return [];
        }

        string trimmed = keyword?.Trim() ?? string.Empty;
        IEnumerable<string?> candidates = GetActiveCandidateTitles();
        List<string> results = [];
        HashSet<string> seen = [with(StringComparer.OrdinalIgnoreCase)];

        foreach (string? candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            if (
                !string.IsNullOrEmpty(trimmed)
                && !candidate.Contains(trimmed, StringComparison.OrdinalIgnoreCase)
            )
            {
                continue;
            }

            if (seen.Add(candidate))
            {
                results.Add(candidate);
                if (results.Count >= maxResults)
                {
                    break;
                }
            }
        }

        return results;
    }

    private IEnumerable<string?> GetActiveCandidateTitles()
    {
        IEnumerable<DramaItemViewModel> videos = IsSearchActive ? _snapshotVideos : Dramas;
        IEnumerable<UserVideoAlbumItemViewModel> albums = IsSearchActive
            ? _snapshotVideoAlbums
            : VideoAlbums;
        IEnumerable<UserShortVideoItemViewModel> shortVideos = IsSearchActive
            ? _snapshotShortVideos
            : ShortVideos;
        IEnumerable<UserPostItemViewModel> posts = IsSearchActive ? _snapshotPosts : Posts;
        IEnumerable<UserBookItemViewModel> books = IsSearchActive ? _snapshotBooks : Books;
        IEnumerable<UserAudiobookItemViewModel> audiobooks = IsSearchActive
            ? _snapshotAudiobooks
            : Audiobooks;
        IEnumerable<DailyReleaseItemViewModel> reservations = IsSearchActive
            ? _snapshotReservations
            : Reservations;
        IEnumerable<UserReviewItemViewModel> reviews = IsSearchActive ? _snapshotReviews : Reviews;
        IEnumerable<UserItemViewModel> relations = IsSearchActive ? _snapshotRelations : Relations;

        return SelectedSection?.Id switch
        {
            "History" or "Favorite" or "ViewLater" or "Likes" or "Downloads" => videos
                .Select(string? (v) => v.Title)
                .Concat(albums.Select(string? (a) => a.Title))
                .Concat(shortVideos.Select(string? (s) => s.Title))
                .Concat(posts.Select(string? (p) => p.Title))
                .Concat(books.Select(string? (b) => b.Title))
                .Concat(audiobooks.Select(string? (a) => a.Title)),
            "Works" => videos
                .Select(string? (v) => v.Title)
                .Concat(albums.Select(string? (a) => a.Title))
                .Concat(reservations.Select(string? (r) => r.Title))
                .Concat(reviews.Select(string? (r) => r.DramaTitle)),
            "Reservation" or "Reservations" => reservations.Select(string? (r) => r.Title),
            "Circle" => posts
                .Select(string? (p) => p.Title)
                .Concat(shortVideos.Select(string? (s) => s.Title)),
            "Reviews" => reviews.Select(string? (r) => r.DramaTitle),
            "Follows" or "Fans" => relations.Select(string? (r) => r.Name),
            _ => videos.Select(string? (v) => v.Title),
        };
    }

    /// <summary>
    /// 在当前已加载的内存集合中按关键字筛选内容.
    /// </summary>
    public void Search(string keyword)
    {
        string trimmed = keyword?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(trimmed))
        {
            ClearSearch();
            return;
        }

        CaptureSearchSnapshotIfNeeded();
        IsSearchActive = true;

        ApplyFilter(Dramas, _snapshotVideos, item =>
            Matches(trimmed, item.Title, item.Tag, item.Drama.Remark)
        );
        ApplyFilter(VideoAlbums, _snapshotVideoAlbums, item =>
            Matches(trimmed, item.Title, item.AuthorName)
        );
        ApplyFilter(ShortVideos, _snapshotShortVideos, item =>
            Matches(trimmed, item.Title, item.AuthorName)
        );
        ApplyFilter(Posts, _snapshotPosts, item => Matches(trimmed, item.Title, item.AuthorName));
        ApplyFilter(Books, _snapshotBooks, item => Matches(trimmed, item.Title, item.AuthorName));
        ApplyFilter(Audiobooks, _snapshotAudiobooks, item =>
            Matches(trimmed, item.Title, item.AuthorName)
        );
        ApplyFilter(Reservations, _snapshotReservations, item =>
            Matches(trimmed, item.Title, item.Tag)
        );
        ApplyFilter(Reviews, _snapshotReviews, item =>
            Matches(trimmed, item.DramaTitle, item.Text)
        );
        ApplyFilter(Relations, _snapshotRelations, item =>
            Matches(trimmed, item.Name, item.Description)
        );

        if (SelectedSection is not null)
        {
            CheckEmptyState(SelectedSection);
        }
    }

    /// <summary>
    /// 清除搜索筛选并恢复完整列表.
    /// </summary>
    [RelayCommand]
    private void ClearSearch()
    {
        if (!IsSearchActive)
        {
            return;
        }

        RestoreCollection(Dramas, _snapshotVideos);
        RestoreCollection(VideoAlbums, _snapshotVideoAlbums);
        RestoreCollection(ShortVideos, _snapshotShortVideos);
        RestoreCollection(Posts, _snapshotPosts);
        RestoreCollection(Books, _snapshotBooks);
        RestoreCollection(Audiobooks, _snapshotAudiobooks);
        RestoreCollection(Reservations, _snapshotReservations);
        RestoreCollection(Reviews, _snapshotReviews);
        RestoreCollection(Relations, _snapshotRelations);

        ResetSearchSnapshot();
        if (SelectedSection is not null)
        {
            CheckEmptyState(SelectedSection);
        }
    }

    private void StartDownloadFolderWatcher() =>
        _downloadWatcher.Start(_downloadService.DownloadFolderPath);

    private void StopDownloadFolderWatcher() => _downloadWatcher.Stop();

    private void OnDownloadWatcherFolderChanged(object? sender, EventArgs e)
    {
        if (_isUninitializing || SelectedSection?.Id != "Downloads")
        {
            return;
        }

        _dispatcherQueue.TryEnqueue(() =>
        {
            if (!_isUninitializing && SelectedSection?.Id == "Downloads")
            {
                _ = LoadSectionDataAsync(
                    SelectedSection,
                    SelectedSection.SelectedSubTab,
                    reset: true
                );
            }
        });
    }

    private void CaptureSearchSnapshotIfNeeded()
    {
        if (IsSearchActive)
        {
            return;
        }

        SnapshotCollection(Dramas, _snapshotVideos);
        SnapshotCollection(VideoAlbums, _snapshotVideoAlbums);
        SnapshotCollection(ShortVideos, _snapshotShortVideos);
        SnapshotCollection(Posts, _snapshotPosts);
        SnapshotCollection(Books, _snapshotBooks);
        SnapshotCollection(Audiobooks, _snapshotAudiobooks);
        SnapshotCollection(Reservations, _snapshotReservations);
        SnapshotCollection(Reviews, _snapshotReviews);
        SnapshotCollection(Relations, _snapshotRelations);
    }

    private void ResetSearchSnapshot()
    {
        IsSearchActive = false;
        _snapshotVideos.Clear();
        _snapshotVideoAlbums.Clear();
        _snapshotShortVideos.Clear();
        _snapshotPosts.Clear();
        _snapshotBooks.Clear();
        _snapshotAudiobooks.Clear();
        _snapshotReservations.Clear();
        _snapshotReviews.Clear();
        _snapshotRelations.Clear();
    }

    private static void SnapshotCollection<T>(ObservableCollection<T> source, List<T> snapshot)
    {
        snapshot.Clear();
        snapshot.AddRange(source);
    }

    private static void ApplyFilter<T>(
        ObservableCollection<T> target,
        List<T> snapshot,
        Func<T, bool> predicate
    )
    {
        target.Clear();
        foreach (T item in snapshot)
        {
            if (predicate(item))
            {
                target.Add(item);
            }
        }
    }

    private static void RestoreCollection<T>(ObservableCollection<T> target, List<T> snapshot)
    {
        target.Clear();
        foreach (T item in snapshot)
        {
            target.Add(item);
        }
    }

    private static bool Matches(string keyword, params string?[] fields)
    {
        foreach (string? field in fields)
        {
            if (
                !string.IsNullOrEmpty(field)
                && field.Contains(keyword, StringComparison.OrdinalIgnoreCase)
            )
            {
                return true;
            }
        }

        return false;
    }
}
