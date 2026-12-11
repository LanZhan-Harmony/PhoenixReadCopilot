using PhoenixReadApi;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 用户空间视图模型（社交与内容：作品、动态、预约、剧评、关注与粉丝）.
/// </summary>
internal sealed partial class UserSpacePageViewModel
{
    private async Task LoadReservationDataAsync(
        UserSpaceSubTabItemViewModel? subTab,
        long requestId,
        CancellationToken ct
    )
    {
        bool filterOnline = subTab?.Value is true;
        if (!IsMe)
        {
            HasMore = false;
            return;
        }

        IReadOnlyList<ReservationItem> items = await _reservationService.GetReservationsAsync(
            count: 30,
            offset: _offset,
            isAvailable: filterOnline,
            forceRefresh: _isForceRefresh,
            cancellationToken: ct
        );
        if (requestId != _currentRequestId || ct.IsCancellationRequested)
        {
            return;
        }

        foreach (ReservationItem item in items)
        {
            if (subTab is not null && item.IsAvailable != filterOnline)
            {
                continue;
            }

            DailyReleaseItem releaseItem = new()
            {
                Drama = new Drama
                {
                    Id = item.DramaId,
                    Title = item.Title,
                    CoverUrl = item.CoverUrl,
                    TrailerVideoIds = item.TrailerVideoIds,
                },
                IsOnline = item.IsAvailable,
                PublishTime =
                    item.ReleaseAtUnixSeconds > 0
                        ? DateTimeOffset.FromUnixTimeSeconds(item.ReleaseAtUnixSeconds)
                        : null,
            };
            Reservations.Add(new DailyReleaseItemViewModel(releaseItem));
        }

        _offset += items.Count;
        HasMore = items.Count >= 30;
    }

    private async Task LoadWorksDataAsync(
        UserSpaceSubTabItemViewModel? subTab,
        long requestId,
        CancellationToken ct
    )
    {
        UserWorkSubTab workSubTab = subTab?.Value is UserWorkSubTab st ? st : UserWorkSubTab.Drama;
        UserWorksQuery query = new()
        {
            SubTab = workSubTab,
            Cursor = _worksCursor,
            Count = 30,
        };

        UserWorkPage page = await _userService.GetUserWorksAsync(_userId, query, ct);
        if (requestId != _currentRequestId || ct.IsCancellationRequested)
        {
            return;
        }

        foreach (UserWork item in page.Items)
        {
            switch (item.Value)
            {
                case Drama drama:
                    if (workSubTab == UserWorkSubTab.Reservation)
                    {
                        Reservations.Add(
                            new DailyReleaseItemViewModel(
                                new DailyReleaseItem { Drama = drama, IsOnline = false }
                            )
                        );
                    }
                    else
                    {
                        Videos.Add(new DramaItemViewModel(drama));
                    }
                    break;
                case VideoAlbum album:
                    VideoAlbum hydratedAlbum =
                        string.IsNullOrWhiteSpace(album.Author.Name)
                        && !string.IsNullOrWhiteSpace(UserName)
                            ? new VideoAlbum
                            {
                                Id = album.Id,
                                Title = album.Title,
                                Description = album.Description,
                                CoverUrl = album.CoverUrl,
                                Author = new User
                                {
                                    Id = _userId,
                                    Name = UserName,
                                    AvatarUrl = AvatarUrl,
                                },
                                Remark = album.Remark,
                                Status = album.Status,
                                VideoCount = album.VideoCount,
                                CreatedAtUnixSeconds = album.CreatedAtUnixSeconds,
                                Heat = album.Heat,
                                PlayCount = album.PlayCount,
                                LikeCount = album.LikeCount,
                                FavoriteCount = album.FavoriteCount,
                                IsAiGenerated = album.IsAiGenerated,
                            }
                            : album;
                    VideoAlbums.Add(new UserVideoAlbumItemViewModel(hydratedAlbum));
                    break;
                case ShortVideo sv:
                    ShortVideos.Add(
                        new UserShortVideoItemViewModel(
                            sv,
                            getPlaylistVideos: BuildShortVideoPlaylist
                        )
                    );
                    break;
                case Post post:
                    Posts.Add(new UserPostItemViewModel(post));
                    break;
                case UserReview review:
                    Reviews.Add(new UserReviewItemViewModel(review));
                    break;
            }
        }

        _worksCursor = page.Cursor;
        HasMore = page.HasMore;
    }

    private IReadOnlyList<ShortVideo> BuildShortVideoPlaylist(UserShortVideoItemViewModel current)
    {
        if (current.IsLocal)
        {
            return [];
        }

        int index = ShortVideos.IndexOf(current);
        if (index < 0)
        {
            return [current.Data];
        }

        List<ShortVideo> playlist = [current.Data];
        for (int i = index + 1; i < ShortVideos.Count; i++)
        {
            if (!ShortVideos[i].IsLocal)
            {
                playlist.Add(ShortVideos[i].Data);
            }
        }

        return playlist;
    }

    private async Task LoadCircleDataAsync(
        UserSpaceSubTabItemViewModel? subTab,
        long requestId,
        CancellationToken ct
    )
    {
        bool wantVideo = string.Equals(
            subTab?.Value as string,
            "CircleVideo",
            StringComparison.Ordinal
        );
        CirclePage page = await _userService.GetUserCircleAsync(
            _userId,
            count: 30,
            cursor: _circleCursor,
            cancellationToken: ct
        );
        if (requestId != _currentRequestId || ct.IsCancellationRequested)
        {
            return;
        }

        foreach (CircleItem item in page.Items)
        {
            if (wantVideo && item.Value is ShortVideo sv)
            {
                ShortVideos.Add(
                    new UserShortVideoItemViewModel(sv, getPlaylistVideos: BuildShortVideoPlaylist)
                );
            }
            else if (!wantVideo && item.Value is Post post)
            {
                Posts.Add(new UserPostItemViewModel(post));
            }
        }

        _circleCursor = page.Cursor;
        HasMore = page.HasMore;
    }

    private async Task LoadReviewsDataAsync(long requestId, CancellationToken ct)
    {
        UserWorksQuery query = new()
        {
            SubTab = UserWorkSubTab.Review,
            Cursor = _worksCursor,
            Count = 30,
        };

        UserWorkPage page = await _userService.GetUserWorksAsync(_userId, query, ct);
        if (requestId != _currentRequestId || ct.IsCancellationRequested)
        {
            return;
        }

        foreach (UserWork item in page.Items)
        {
            if (item.Value is UserReview review)
            {
                Reviews.Add(new UserReviewItemViewModel(review));
            }
        }

        _worksCursor = page.Cursor;
        HasMore = page.HasMore;
    }

    private async Task LoadFollowsDataAsync(long requestId, CancellationToken ct)
    {
        UserRelationPage page;
        if (IsMe)
        {
            page = await _followService.GetFollowingsAsync(
                cursor: _worksCursor,
                count: 30,
                cancellationToken: ct
            );
        }
        else
        {
            if (string.IsNullOrEmpty(_userId))
            {
                HasMore = false;
                return;
            }

            page = await _userService.GetUserFollowingsAsync(
                _userId,
                cursor: _worksCursor,
                count: 30,
                cancellationToken: ct
            );
        }

        if (requestId != _currentRequestId || ct.IsCancellationRequested)
        {
            return;
        }

        if (!IsMe && page.IsPrivacyProtected)
        {
            IsFollowsAccessible = false;
            HasMore = false;
            return;
        }

        foreach (UserRelationItem relation in page.Items)
        {
            if (relation.User is not null)
            {
                Relations.Add(new UserItemViewModel(relation));
            }
        }

        _worksCursor = page.Cursor;
        HasMore = page.HasMore;
    }

    private async Task LoadFansDataAsync(long requestId, CancellationToken ct)
    {
        UserRelationPage page;
        if (IsMe)
        {
            page = await _followService.GetFollowersAsync(
                cursor: _worksCursor,
                count: 30,
                cancellationToken: ct
            );
        }
        else
        {
            if (string.IsNullOrEmpty(_userId))
            {
                HasMore = false;
                return;
            }

            page = await _userService.GetUserFollowersAsync(
                _userId,
                cursor: _worksCursor,
                count: 30,
                cancellationToken: ct
            );
        }

        if (requestId != _currentRequestId || ct.IsCancellationRequested)
        {
            return;
        }

        if (!IsMe && page.IsPrivacyProtected)
        {
            IsFansAccessible = false;
            HasMore = false;
            return;
        }

        foreach (UserRelationItem relation in page.Items)
        {
            if (relation.User is not null)
            {
                Relations.Add(new UserItemViewModel(relation));
            }
        }

        _worksCursor = page.Cursor;
        HasMore = page.HasMore;
    }
}
