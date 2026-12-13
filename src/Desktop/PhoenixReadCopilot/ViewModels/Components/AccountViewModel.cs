using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.User;
using PhoenixReadCopilot.Pages;
using PhoenixReadCopilot.Strings;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.Components;

/// <summary>
/// 账户视图模型.
/// </summary>
internal sealed partial class AccountViewModel : ViewModelBase
{
    private readonly IAuthenticationService _authService;
    private readonly IHistoryService _historyService;
    private readonly IFavoriteService _favoriteService;
    private readonly IFollowService _followService;
    private readonly IUserService _userService;
    private readonly INavigationService _navService;
    private readonly ILogger<AccountViewModel> _logger;
    private readonly IAppLifecycleService _lifecycleService;
    private readonly DispatcherQueue _dispatcherQueue;

    [ObservableProperty]
    public partial UserDetailProfile? MyProfile { get; set; }

    [ObservableProperty]
    public partial bool IsAuthenticated { get; set; }

    [ObservableProperty]
    public partial string DisplayName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AvatarUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsInitializing { get; set; }

    [ObservableProperty]
    public partial long FollowingCount { get; set; }

    [ObservableProperty]
    public partial long FollowerCount { get; set; }

    [ObservableProperty]
    public partial string Introduce { get; set; } = string.Empty;

    public AccountViewModel(
        IAuthenticationService authService,
        IHistoryService historyService,
        IFavoriteService favoriteService,
        IFollowService followService,
        IUserService userService,
        INavigationService navService,
        IAppLifecycleService lifecycleService,
        ILogger<AccountViewModel> logger,
        DispatcherQueue dispatcherQueue
    )
    {
        _authService = authService;
        _historyService = historyService;
        _favoriteService = favoriteService;
        _followService = followService;
        _userService = userService;
        _navService = navService;
        _lifecycleService = lifecycleService;
        _logger = logger;
        _dispatcherQueue = dispatcherQueue;

        _authService.StateChanged += OnAuthStateChanged;
        _followService.FollowChanged += OnFollowChanged;
    }

    private void OnFollowChanged(object? sender, EventArgs e) =>
        _dispatcherQueue.TryEnqueue(() => _ = UpdateCommunityInformationAsync());

    private void OnAuthStateChanged(object? sender, bool isAuthenticated) =>
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (!isAuthenticated)
            {
                ClearProfile();
            }
            else if (_authService.CurrentUser is { } info)
            {
                ApplyAuthenticatedUser(info);
            }

            _ = UpdateCommunityInformationAsync();
        });

    public async Task InitializeAsync()
    {
        if (IsInitializing)
        {
            return;
        }

        IsInitializing = true;
        try
        {
            bool isValid = await _authService.InitializeAsync();
            if (isValid && _authService.CurrentUser is { } info)
            {
                ApplyAuthenticatedUser(info);
            }
            else
            {
                ClearProfile();
            }

            _ = UpdateCommunityInformationAsync();
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"获取已登录用户信息失败，进入未登录状态");
            ClearProfile();
        }
        finally
        {
            _lifecycleService.IsInitialLoading = false;
            IsInitializing = false;
        }
    }

    private void ClearProfile()
    {
        MyProfile = null;
        IsAuthenticated = false;
        DisplayName = string.Empty;
        AvatarUrl = string.Empty;
        FollowingCount = 0;
        FollowerCount = 0;
        Introduce = string.Empty;
    }

    private void ApplyAuthenticatedUser(AuthenticatedUser info)
    {
        if (
            MyProfile is not null
            && string.Equals(MyProfile.User.Id, info.Id, StringComparison.Ordinal)
            && string.Equals(MyProfile.User.Name, info.Name, StringComparison.Ordinal)
            && string.Equals(
                MyProfile.User.AvatarUri?.OriginalString,
                info.AvatarUrl,
                StringComparison.Ordinal
            )
            && MyProfile.IsVip == info.IsVip
        )
        {
            return;
        }

        Uri? avatar = Uri.TryCreate(info.AvatarUrl, UriKind.Absolute, out Uri? uri) ? uri : null;

        MyProfile = new UserDetailProfile
        {
            User = new PhoenixReadCopilot.Core.Models.User.User
            {
                Id = info.Id,
                Name = string.IsNullOrEmpty(info.Name) ? Resources.DefaultUserNickname : info.Name,
                AvatarUri = avatar,
            },
            Introduce = !string.IsNullOrEmpty(info.Description)
                ? info.Description
                : (info.IsVip ? Resources.VipMemberBadge : Resources.DefaultUserNickname),
            IsVip = info.IsVip,
        };
        IsAuthenticated = true;
        DisplayName = MyProfile.User.Name;
        AvatarUrl = info.AvatarUrl ?? string.Empty;
        Introduce = MyProfile.Introduce;
    }

    public async Task UpdateCommunityInformationAsync()
    {
        try
        {
            IReadOnlyList<Drama> favs = await _favoriteService.GetDramaFavoritesAsync();
            HistoryPage<Drama> history = await _historyService.GetDramaHistoryAsync(count: 1);
            if (
                _authService.IsAuthenticated
                && !string.IsNullOrWhiteSpace(_authService.CurrentUser?.Id)
            )
            {
                try
                {
                    UserProfile profile = await _userService.GetUserProfileAsync(
                        _authService.CurrentUser.Id
                    );
                    FollowingCount = profile.FollowingCount;
                    FollowerCount = profile.FollowerCount;
                }
                catch (Exception ex)
                {
                    _logger.ZLogWarning(ex, $"获取已登录用户关注/粉丝数失败，降级使用本地关注计数");
                    FollowingCount = await _followService.GetLocalFollowingsCountAsync();
                }
            }
            else
            {
                FollowingCount = await _followService.GetLocalFollowingsCountAsync();
                FollowerCount = 0;
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"获取社区/收藏计数失败");
        }
    }

    [RelayCommand]
    private async Task SignOutAsync()
    {
        await _authService.LogoutAsync();
        ClearProfile();
    }

    [RelayCommand]
    private void ShowFollows() => _navService.NavigateTo(typeof(UserSpacePage), "Follows");

    [RelayCommand]
    private void ShowFans() => _navService.NavigateTo(typeof(UserSpacePage), "Fans");

    [RelayCommand]
    private void ShowViewLater() => _navService.NavigateTo(typeof(UserSpacePage), "ViewLater");

    [RelayCommand]
    private void ShowHistory() => _navService.NavigateTo(typeof(UserSpacePage), "History");

    [RelayCommand]
    private void ShowFavorite() => _navService.NavigateTo(typeof(UserSpacePage), "Favorite");
}
