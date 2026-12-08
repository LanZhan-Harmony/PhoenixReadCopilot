using CommunityToolkit.Mvvm.Input;
using FluentIcons.Common;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Pin;
using PhoenixReadCopilot.Core.Models.User;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;
using PhoenixReadCopilot.Windows;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 用户空间视图模型（资料解析、Section/SubTab 构建与关注/个人操作）.
/// </summary>
internal sealed partial class UserSpacePageViewModel
{
    private (
        string TargetUserId,
        string? TargetSection,
        UserProfile? Profile,
        string FallbackName,
        string FallbackAvatar
    ) ParseNavigationParameter(object? parameter)
    {
        UserProfile? profile = null;
        string fallbackAvatar = string.Empty;
        string fallbackName = string.Empty;
        string targetUserId = string.Empty;
        string? targetSection = null;

        if (parameter is null)
        {
            IsMe = true;
            if (_authService is { IsAuthenticated: true, CurrentUser: { } myUser })
            {
                targetUserId = myUser.Id;
                fallbackName = myUser.Name;
                fallbackAvatar = myUser.AvatarUrl;
            }
        }
        else if (parameter is UserSpaceNavArgs navArgs)
        {
            targetUserId = navArgs.UserId ?? string.Empty;
            targetSection = navArgs.TargetSection;
            IsMe =
                string.IsNullOrEmpty(targetUserId)
                || (_authService.IsAuthenticated && _authService.CurrentUser?.Id == targetUserId);
            if (IsMe && _authService is { IsAuthenticated: true, CurrentUser: { } myUser })
            {
                targetUserId = myUser.Id;
                fallbackName = myUser.Name;
                fallbackAvatar = myUser.AvatarUrl;
            }
        }
        else if (parameter is string str)
        {
            if (
                str
                is "History"
                    or "Favorite"
                    or "ViewLater"
                    or "Reservation"
                    or "Works"
                    or "Likes"
                    or "Reviews"
                    or "Circle"
                    or "Follows"
                    or "Fans"
            )
            {
                IsMe = true;
                targetSection = str;
                if (_authService is { IsAuthenticated: true, CurrentUser: { } myUser })
                {
                    targetUserId = myUser.Id;
                    fallbackName = myUser.Name;
                    fallbackAvatar = myUser.AvatarUrl;
                }
            }
            else
            {
                targetUserId = str;
                IsMe = _authService.IsAuthenticated && _authService.CurrentUser?.Id == str;
            }
        }
        else if (parameter is DramaCredit credit)
        {
            targetUserId = credit.User?.Id ?? string.Empty;
            fallbackName = credit.User?.Name ?? string.Empty;
            fallbackAvatar = credit.User?.AvatarUrl ?? string.Empty;
            IsMe = _authService.IsAuthenticated && _authService.CurrentUser?.Id == targetUserId;
        }
        else if (parameter is ActorLeaderboardItem actor)
        {
            targetUserId = !string.IsNullOrEmpty(actor.UserId) ? actor.UserId : actor.ActorId;
            fallbackName = actor.Name;
            fallbackAvatar = actor.AvatarUrl ?? string.Empty;
            IsMe = _authService.IsAuthenticated && _authService.CurrentUser?.Id == targetUserId;
        }
        else if (parameter is UserProfile up)
        {
            targetUserId = up.User.Id;
            profile = up;
            IsMe = _authService.IsAuthenticated && _authService.CurrentUser?.Id == targetUserId;
        }
        else if (parameter is PhoenixReadApi.User apiUser)
        {
            targetUserId = apiUser.Id;
            fallbackName = apiUser.Name;
            fallbackAvatar = apiUser.AvatarUrl ?? string.Empty;
            IsMe = _authService.IsAuthenticated && _authService.CurrentUser?.Id == targetUserId;
        }

        return (targetUserId, targetSection, profile, fallbackName, fallbackAvatar);
    }

    private UserSpaceSectionItemViewModel? ResolveInitialSection(string? targetSection)
    {
        if (string.IsNullOrEmpty(targetSection))
        {
            if (IsMe && !string.IsNullOrEmpty(_settings.UserSpacePageLastSelectedSectionId))
            {
                UserSpaceSectionItemViewModel? lastSection = Sections.FirstOrDefault(s =>
                    s.Id.Equals(
                        _settings.UserSpacePageLastSelectedSectionId,
                        StringComparison.OrdinalIgnoreCase
                    )
                );
                if (lastSection is not null)
                {
                    return lastSection;
                }
            }

            return Sections.FirstOrDefault();
        }

        if (targetSection.Equals("Follows", StringComparison.OrdinalIgnoreCase))
        {
            return _followsSection;
        }

        if (targetSection.Equals("Fans", StringComparison.OrdinalIgnoreCase))
        {
            return _fansSection;
        }

        return Sections.FirstOrDefault(s =>
            s.Id.Equals(targetSection, StringComparison.OrdinalIgnoreCase)
        ) ?? Sections.FirstOrDefault();
    }

    private void ApplyProfile(UserProfile? profile, string fallbackName, string fallbackAvatar)
    {
        IsAnonymous = IsMe && !_authService.IsAuthenticated;
        if (profile is not null)
        {
            AuthenticatedUser? me =
                IsMe && _authService.IsAuthenticated ? _authService.CurrentUser : null;

            UserName =
                !string.IsNullOrWhiteSpace(me?.Name) ? me.Name
                : !string.IsNullOrWhiteSpace(profile.User.Name) ? profile.User.Name
                : fallbackName;
            HongguoId = !string.IsNullOrWhiteSpace(profile.HongguoId)
                ? profile.HongguoId
                : profile.User.Id;
            AvatarUrl =
                !string.IsNullOrWhiteSpace(me?.AvatarUrl) ? me.AvatarUrl
                : !string.IsNullOrWhiteSpace(profile.User.AvatarUrl) ? profile.User.AvatarUrl
                : fallbackAvatar;
            BackgroundCoverUrl = profile.BackgroundCoverUrl;
            Introduce = !string.IsNullOrWhiteSpace(me?.Description)
                ? me.Description
                : profile.User.Introduction;
            IsVerified = profile.IsVerified;
            IsCreator = profile.IsCreator;
            FansCount = profile.FansCount;
            FollowCount = profile.FollowCount;
            LikeCount = profile.LikeCount;
            CanFollow = !IsMe && profile.CanFollow;
            IsFollowed = !IsMe && (profile.IsFollowing || _followService.IsFollowing(_userId));

            IsFansAccessible = IsMe && profile.FansCount > 0;
            IsFollowsAccessible = IsMe && profile.FollowCount > 0;

            Badges.Clear();
            foreach (string role in profile.CreatorRoles)
            {
                Badges.Add(role);
            }
            foreach (string badge in profile.Badges)
            {
                Badges.Add(badge);
            }
            foreach (UserHonor honor in profile.Honors)
            {
                Badges.Add(honor.Name);
            }

            Card = CreateUserCard(profile, UserName, AvatarUrl);
        }
        else
        {
            if (IsMe)
            {
                UserName = _authService.IsAuthenticated
                    ? (_authService.CurrentUser?.Name ?? Resources.User)
                    : Resources.GuestUser;
                HongguoId = _authService.IsAuthenticated
                    ? (_authService.CurrentUser?.Id ?? string.Empty)
                    : Resources.ClickToLoginSyncTip;
                AvatarUrl = _authService.IsAuthenticated
                    ? (_authService.CurrentUser?.AvatarUrl ?? string.Empty)
                    : string.Empty;
                BackgroundCoverUrl = string.Empty;
                Introduce = _authService.IsAuthenticated
                    ? string.Empty
                    : Resources.LoginSyncBenefitsTip;
            }
            else
            {
                UserName = !string.IsNullOrEmpty(fallbackName) ? fallbackName : Resources.User;
                HongguoId = _userId;
                AvatarUrl = fallbackAvatar;
                BackgroundCoverUrl = string.Empty;
                Introduce = string.Empty;
            }

            IsVerified = false;
            IsCreator = false;
            FansCount = 0;
            FollowCount = 0;
            LikeCount = 0;
            CanFollow = false;
            IsFollowed = false;
            IsFansAccessible = false;
            IsFollowsAccessible = false;
            Badges.Clear();
            Card = null;
        }
    }

    private async Task RefreshRelationAccessibilityAsync(
        string targetUserId,
        bool hasFollowings,
        bool hasFollowers,
        long requestId,
        CancellationToken ct
    )
    {
        Task followingsTask = hasFollowings
            ? CheckFollowingsPrivacyAsync(targetUserId, requestId, ct)
            : Task.CompletedTask;
        Task followersTask = hasFollowers
            ? CheckFollowersPrivacyAsync(targetUserId, requestId, ct)
            : Task.CompletedTask;

        await Task.WhenAll(followingsTask, followersTask);
    }

    private async Task CheckFollowingsPrivacyAsync(
        string targetUserId,
        long requestId,
        CancellationToken ct
    )
    {
        try
        {
            UserRelationPage page = await _userService.GetUserFollowingsAsync(
                targetUserId,
                cursor: string.Empty,
                count: 1,
                cancellationToken: ct
            );
            if (requestId == _currentRequestId && !ct.IsCancellationRequested && !_isUninitializing)
            {
                IsFollowsAccessible = !page.IsPrivacyProtected;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "检查用户关注列表隐私状态失败: {UserId}", targetUserId);
        }
    }

    private async Task CheckFollowersPrivacyAsync(
        string targetUserId,
        long requestId,
        CancellationToken ct
    )
    {
        try
        {
            UserRelationPage page = await _userService.GetUserFollowersAsync(
                targetUserId,
                cursor: string.Empty,
                count: 1,
                cancellationToken: ct
            );
            if (requestId == _currentRequestId && !ct.IsCancellationRequested && !_isUninitializing)
            {
                IsFansAccessible = !page.IsPrivacyProtected;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "检查用户粉丝列表隐私状态失败: {UserId}", targetUserId);
        }
    }

    private static void AddLibraryContentSubTabs(UserSpaceSectionItemViewModel section)
    {
        section.SubTabs.Add(
            new UserSpaceSubTabItemViewModel("Drama", Resources.Drama, HistoryContentType.Drama)
        );
        section.SubTabs.Add(
            new UserSpaceSubTabItemViewModel(
                "VideoAlbum",
                Resources.VideoAlbum,
                HistoryContentType.VideoAlbum
            )
        );
        section.SubTabs.Add(
            new UserSpaceSubTabItemViewModel(
                "ShortVideo",
                Resources.ShortVideo,
                HistoryContentType.ShortVideo
            )
        );
        section.SubTabs.Add(
            new UserSpaceSubTabItemViewModel("Post", Resources.Post, HistoryContentType.Post)
        );
        section.SubTabs.Add(
            new UserSpaceSubTabItemViewModel("Book", Resources.Book, HistoryContentType.Novel)
        );
        section.SubTabs.Add(
            new UserSpaceSubTabItemViewModel(
                "Audiobook",
                Resources.Audiobook,
                HistoryContentType.Audiobook
            )
        );
        section.SelectedSubTab = section.SubTabs[0];
    }

    private static void AddSevenTypeSubTabs<TEnum>(
        UserSpaceSectionItemViewModel section,
        Func<TEnum, string> titleSelector,
        params TEnum[] values
    )
        where TEnum : struct, Enum
    {
        foreach (TEnum val in values)
        {
            section.SubTabs.Add(
                new UserSpaceSubTabItemViewModel(val.ToString(), titleSelector(val), val)
            );
        }

        if (section.SubTabs.Count > 0)
        {
            section.SelectedSubTab = section.SubTabs[0];
        }
    }

    private void BuildSections(UserProfile? profile)
    {
        Sections.Clear();

        // 个人主页
        if (IsMe)
        {
            // 历史
            UserSpaceSectionItemViewModel historySection = new(
                "History",
                Resources.History,
                Symbol.History
            );
            AddLibraryContentSubTabs(historySection);
            Sections.Add(historySection);

            // 收藏
            UserSpaceSectionItemViewModel favoriteSection = new(
                "Favorite",
                Resources.Favorite,
                Symbol.StarLineHorizontal3
            );
            AddLibraryContentSubTabs(favoriteSection);
            Sections.Add(favoriteSection);

            // 稍后再看
            UserSpaceSectionItemViewModel viewLaterSection = new(
                "ViewLater",
                Resources.ViewLater,
                Symbol.CalendarClock
            );
            AddSevenTypeSubTabs(
                viewLaterSection,
                t =>
                    t switch
                    {
                        ViewLaterType.Drama => Resources.Drama,
                        ViewLaterType.VideoAlbum => Resources.VideoAlbum,
                        ViewLaterType.ShortVideo => Resources.ShortVideo,
                        ViewLaterType.Post => Resources.Post,
                        ViewLaterType.Book => Resources.Book,
                        ViewLaterType.Audiobook => Resources.Audiobook,
                        _ => Resources.Drama,
                    },
                ViewLaterType.Drama,
                ViewLaterType.VideoAlbum,
                ViewLaterType.ShortVideo,
                ViewLaterType.Post,
                ViewLaterType.Book,
                ViewLaterType.Audiobook
            );
            Sections.Add(viewLaterSection);

            // 点赞
            UserSpaceSectionItemViewModel likesSection = new(
                "Likes",
                Resources.UserLikes,
                Symbol.Heart
            );
            AddSevenTypeSubTabs(
                likesSection,
                t =>
                    t switch
                    {
                        LikeType.Drama => Resources.Drama,
                        LikeType.VideoAlbum => Resources.VideoAlbum,
                        LikeType.ShortVideo => Resources.ShortVideo,
                        LikeType.Post => Resources.Post,
                        _ => Resources.Drama,
                    },
                LikeType.Drama,
                LikeType.VideoAlbum,
                LikeType.ShortVideo,
                LikeType.Post
            );
            Sections.Add(likesSection);

            // 下载
            UserSpaceSectionItemViewModel downloadsSection = new(
                "Downloads",
                Resources.Download,
                Symbol.ArrowDownload
            );
            AddSevenTypeSubTabs(
                downloadsSection,
                t =>
                    t switch
                    {
                        DownloadContentType.Drama => Resources.Drama,
                        DownloadContentType.VideoAlbum => Resources.VideoAlbum,
                        DownloadContentType.ShortVideo => Resources.ShortVideo,
                        DownloadContentType.Post => Resources.Post,
                        DownloadContentType.Novel => Resources.Novel,
                        DownloadContentType.Comic => Resources.Comic,
                        DownloadContentType.Audiobook => Resources.Audiobook,
                        _ => Resources.Drama,
                    },
                DownloadContentType.Drama,
                DownloadContentType.VideoAlbum,
                DownloadContentType.ShortVideo,
                DownloadContentType.Post,
                DownloadContentType.Novel,
                DownloadContentType.Comic,
                DownloadContentType.Audiobook
            );
            Sections.Add(downloadsSection);

            // 预约
            UserSpaceSectionItemViewModel reservationSection = new(
                "Reservation",
                Resources.Reserve,
                Symbol.Calendar
            );
            reservationSection.SubTabs.Add(
                new UserSpaceSubTabItemViewModel("Upcoming", Resources.Upcoming, false)
            );
            reservationSection.SubTabs.Add(
                new UserSpaceSubTabItemViewModel("Online", Resources.Online, true)
            );
            reservationSection.SelectedSubTab = reservationSection.SubTabs[0];
            Sections.Add(reservationSection);

            // 已登录用户
            if (_authService.IsAuthenticated)
            {
                // 作品
                UserSpaceSectionItemViewModel worksSection = new(
                    "Works",
                    Resources.UserWorks,
                    Symbol.VideoClip
                );
                worksSection.SubTabs.Add(
                    new UserSpaceSubTabItemViewModel("Drama", Resources.Drama, UserWorkSubTab.Drama)
                );
                worksSection.SubTabs.Add(
                    new UserSpaceSubTabItemViewModel(
                        "Collection",
                        Resources.UserCollections,
                        UserWorkSubTab.Collection
                    )
                );
                worksSection.SelectedSubTab = worksSection.SubTabs[0];
                Sections.Add(worksSection);

                // 评论
                UserSpaceSectionItemViewModel reviewsSection = new(
                    "Reviews",
                    Resources.UserReviews,
                    Symbol.Comment
                );
                reviewsSection.SubTabs.Add(
                    new UserSpaceSubTabItemViewModel(
                        "Review",
                        Resources.UserReviews,
                        UserWorkSubTab.Review
                    )
                );
                reviewsSection.SelectedSubTab = reviewsSection.SubTabs[0];
                Sections.Add(reviewsSection);
            }
        }
        // 他人空间
        else
        {
            if (profile is not null)
            {
                foreach (UserProfileTab tab in profile.AvailableTabs)
                {
                    bool isWorks = tab.Type == UserProfileTabType.Work;
                    bool isCircle = tab.Type == UserProfileTabType.Circle;
                    bool isFavorites = tab.Type == UserProfileTabType.Favorite;
                    bool isLikes = tab.Type == UserProfileTabType.Like;

                    long effectiveTotal = tab.Total;
                    if (isWorks && effectiveTotal <= 0 && profile.Works.Count > 0)
                    {
                        effectiveTotal = profile.Works.Count;
                    }
                    else if (isCircle && effectiveTotal <= 0 && profile.CircleItems.Count > 0)
                    {
                        effectiveTotal = profile.CircleItems.Count;
                    }
                    else if (isFavorites && effectiveTotal <= 0 && profile.Collections.Count > 0)
                    {
                        effectiveTotal = profile.Collections.Count;
                    }
                    else if (isLikes && effectiveTotal <= 0 && profile.Likes.Count > 0)
                    {
                        effectiveTotal = profile.Likes.Count;
                    }

                    if (effectiveTotal <= 0)
                    {
                        continue;
                    }

                    // 作品
                    if (isWorks)
                    {
                        UserSpaceSectionItemViewModel worksSection = new(
                            "Works",
                            Resources.UserWorks,
                            Symbol.VideoClip,
                            effectiveTotal
                        );
                        worksSection.SubTabs.Add(
                            new UserSpaceSubTabItemViewModel(
                                "Drama",
                                Resources.Drama,
                                UserWorkSubTab.Drama
                            )
                        );
                        worksSection.SubTabs.Add(
                            new UserSpaceSubTabItemViewModel(
                                "Reservation",
                                Resources.Reserve,
                                UserWorkSubTab.Reservation
                            )
                        );
                        worksSection.SubTabs.Add(
                            new UserSpaceSubTabItemViewModel(
                                "Collection",
                                Resources.Collections,
                                UserWorkSubTab.Collection
                            )
                        );
                        worksSection.SubTabs.Add(
                            new UserSpaceSubTabItemViewModel(
                                "Review",
                                Resources.DramaReviews,
                                UserWorkSubTab.Review
                            )
                        );
                        worksSection.SelectedSubTab = worksSection.SubTabs[0];
                        Sections.Add(worksSection);
                    }
                    // 红果圈
                    else if (isCircle)
                    {
                        UserSpaceSectionItemViewModel circleSection = new(
                            "Circle",
                            Resources.CircleFeed,
                            Symbol.DesignIdeas,
                            effectiveTotal
                        );
                        circleSection.SubTabs.Add(
                            new UserSpaceSubTabItemViewModel(
                                "Post",
                                Resources.Article,
                                "CirclePost"
                            )
                        );
                        circleSection.SubTabs.Add(
                            new UserSpaceSubTabItemViewModel(
                                "Video",
                                Resources.ShortVideo,
                                "CircleVideo"
                            )
                        );
                        circleSection.SelectedSubTab = circleSection.SubTabs[0];
                        Sections.Add(circleSection);
                    }
                    // 收藏
                    else if (isFavorites)
                    {
                        Sections.Add(
                            new UserSpaceSectionItemViewModel(
                                "Favorite",
                                Resources.Favorite,
                                Symbol.StarLineHorizontal3,
                                effectiveTotal
                            )
                        );
                    }
                    // 点赞
                    else if (isLikes)
                    {
                        UserSpaceSectionItemViewModel likesSection = new(
                            "Likes",
                            Resources.UserLikes,
                            Symbol.Heart,
                            effectiveTotal
                        );
                        AddSevenTypeSubTabs(
                            likesSection,
                            t =>
                                t switch
                                {
                                    LikeType.Drama => Resources.Drama,
                                    LikeType.VideoAlbum => Resources.VideoAlbum,
                                    LikeType.ShortVideo => Resources.ShortVideo,
                                    LikeType.Post => Resources.Post,
                                    _ => Resources.Drama,
                                },
                            LikeType.Drama,
                            LikeType.VideoAlbum,
                            LikeType.ShortVideo,
                            LikeType.Post
                        );
                        Sections.Add(likesSection);

                        UserSpaceSectionItemViewModel downloadsSection = new(
                            "Downloads",
                            Resources.Download,
                            Symbol.ArrowDownload
                        );
                        AddSevenTypeSubTabs(
                            downloadsSection,
                            t =>
                                t switch
                                {
                                    DownloadContentType.Drama => Resources.Drama,
                                    DownloadContentType.VideoAlbum => Resources.VideoAlbum,
                                    DownloadContentType.ShortVideo => Resources.ShortVideo,
                                    DownloadContentType.Post => Resources.Post,
                                    DownloadContentType.Novel => Resources.Novel,
                                    DownloadContentType.Comic => Resources.Comic,
                                    DownloadContentType.Audiobook => Resources.Audiobook,
                                    _ => Resources.Drama,
                                },
                            DownloadContentType.Drama,
                            DownloadContentType.VideoAlbum,
                            DownloadContentType.ShortVideo,
                            DownloadContentType.Post,
                            DownloadContentType.Novel,
                            DownloadContentType.Comic,
                            DownloadContentType.Audiobook
                        );
                        Sections.Add(downloadsSection);
                    }
                }
            }

            if (Sections.Count == 0 && profile is not null)
            {
                UserSpaceSectionItemViewModel worksSection = new(
                    "Works",
                    Resources.UserWorks,
                    Symbol.VideoClip
                );
                worksSection.SubTabs.Add(
                    new UserSpaceSubTabItemViewModel("Drama", Resources.Drama, UserWorkSubTab.Drama)
                );
                worksSection.SelectedSubTab = worksSection.SubTabs[0];
                Sections.Add(worksSection);
            }
        }

        foreach (UserSpaceSectionItemViewModel section in Sections)
        {
            section.PageViewModel = this;
        }
    }

    private void OnFollowServiceChanged(object? sender, EventArgs e)
    {
        if (_isUninitializing)
        {
            return;
        }

        _dispatcherQueue.TryEnqueue(async () =>
        {
            if (_isUninitializing)
            {
                return;
            }

            if (IsMe && !_authService.IsAuthenticated)
            {
                FollowCount = await _followService.GetLocalFollowingsCountAsync();
                IsFollowsAccessible = FollowCount > 0;
            }
            else if (!IsMe && !string.IsNullOrEmpty(_userId))
            {
                IsFollowed = _followService.IsFollowing(_userId);
            }

            if (SelectedSection?.Id == "Follows")
            {
                await RefreshAsync();
            }
        });
    }

    private void OnLikeServiceChanged(object? sender, EventArgs e)
    {
        if (_isUninitializing)
        {
            return;
        }

        _dispatcherQueue.TryEnqueue(async () =>
        {
            if (!_isUninitializing && IsMe && SelectedSection?.Id == "Likes")
            {
                await RefreshAsync();
            }
        });
    }

    [RelayCommand]
    private async Task ToggleFollowAsync()
    {
        if (string.IsNullOrEmpty(_userId) || IsMe)
        {
            return;
        }

        try
        {
            bool next = !IsFollowed;
            PhoenixReadApi.User? user = _phoenixProfile?.User;
            PhoenixOperationResult res = await _followService.SetFollowAsync(_userId, next, user);
            if (res.Succeeded)
            {
                IsFollowed = next;
                _notificationService.ShowInAppNotification(
                    next ? Resources.Following : Resources.Unfollowed,
                    NotificationType.Success
                );
            }
            else
            {
                _notificationService.ShowInAppNotification(
                    res.Message ?? Resources.FollowFailed,
                    NotificationType.Error
                );
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "切换关注状态失败");
            _notificationService.ShowInAppNotification(
                Resources.FailedToFollowUser,
                NotificationType.Error
            );
        }
    }

    [RelayCommand]
    private void Pin()
    {
        PinItem pinItem = new(_userId, UserName, AvatarUrl, PinType.User);
        _pinnerViewModel.AddItem(pinItem);
    }

    [RelayCommand]
    public void OpenFollows()
    {
        if (!CanOpenFollows)
        {
            if (!IsFollowsAccessible && !IsMe)
            {
                _notificationService.ShowInAppNotification(
                    Resources.PrivacyProtectedTip,
                    NotificationType.Warning
                );
            }
            return;
        }

        _ = SelectSectionAsync(_followsSection, force: true);
    }

    [RelayCommand]
    public void OpenFans()
    {
        if (!CanOpenFans)
        {
            if (!IsFansAccessible && !IsMe)
            {
                _notificationService.ShowInAppNotification(
                    Resources.PrivacyProtectedTip,
                    NotificationType.Warning
                );
            }
            return;
        }

        _ = SelectSectionAsync(_fansSection, force: true);
    }

    [RelayCommand]
    private void Login()
    {
        LoginWindow loginWindow = new();
        loginWindow.Activate();
    }

    private static UserCard CreateUserCard(UserProfile profile, string name, string avatarUrl)
    {
        Uri? avatar = Uri.TryCreate(avatarUrl, UriKind.Absolute, out Uri? uri) ? uri : null;

        return new UserCard
        {
            Profile = new UserDetailProfile
            {
                User = new PhoenixReadCopilot.Core.Models.User.User
                {
                    Id = profile.User.Id,
                    Name = name,
                    AvatarUri = avatar,
                },
                Introduce = profile.User.Introduction,
            },
            Community = new UserCommunity
            {
                FansCount = profile.FansCount,
                FollowCount = profile.FollowCount,
                LikeCount = profile.LikeCount,
            },
        };
    }
}
