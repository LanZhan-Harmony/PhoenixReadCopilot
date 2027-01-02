using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 个人空间删除协调器（统一路由单个与批量删除、弹窗确认及本地/后端分流）.
/// </summary>
internal sealed class UserSpaceDeleteCoordinator(
    IHistoryService historyService,
    IFavoriteService favoriteService,
    IViewLaterService viewLaterService,
    ILikeService likeService,
    IReservationService reservationService,
    IFollowService followService,
    IVideoDownloadService downloadService,
    IDialogService dialogService
)
{
    public async Task<bool> DeleteItemsAsync(
        string sectionId,
        UserSpaceSubTabItemViewModel? subTab,
        IReadOnlyList<UserSpaceManageableItemViewModel> items,
        bool isBatch,
        CancellationToken cancellationToken = default
    )
    {
        if (items.Count == 0)
        {
            return false;
        }

        if (isBatch || sectionId == "Downloads")
        {
            string title =
                sectionId == "Downloads"
                    ? Resources.ConfirmDeleteLocalDownloadTitle
                    : Resources.ConfirmBatchDeleteTitle;
            string message =
                sectionId == "Downloads"
                    ? (
                        isBatch && items.Count > 1
                            ? string.Format(
                                Resources.ConfirmBatchDeleteLocalDownloadFormat,
                                items.Count
                            )
                            : Resources.ConfirmDeleteSingleLocalDownloadContent
                    )
                    : FormatHelper.FormatPlural(
                        items.Count,
                        Resources.ConfirmBatchDeleteItemsSingularFormat,
                        Resources.ConfirmBatchDeleteItemsFormat
                    );

            bool confirmed = await dialogService.ShowDeleteConfirmDialogAsync(title, message);
            if (!confirmed)
            {
                return false;
            }
        }

        if (sectionId == "History")
        {
            await DeleteHistoryItemsAsync(subTab, items, cancellationToken);
            return true;
        }

        foreach (UserSpaceManageableItemViewModel item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await DeleteSingleCoreAsync(sectionId, subTab, item, cancellationToken);
        }

        return true;
    }

    private async Task DeleteSingleCoreAsync(
        string sectionId,
        UserSpaceSubTabItemViewModel? subTab,
        UserSpaceManageableItemViewModel item,
        CancellationToken ct
    )
    {
        switch (sectionId)
        {
            case "Favorite":
                await DeleteFavoriteItemAsync(subTab, item, ct);
                break;
            case "ViewLater":
                await DeleteViewLaterItemAsync(subTab, item, ct);
                break;
            case "Likes":
                await DeleteLikeItemAsync(subTab, item, ct);
                break;
            case "Reservation":
                if (
                    item is DailyReleaseItemViewModel resVm
                    && !string.IsNullOrEmpty(resVm.Drama.Id)
                )
                {
                    await reservationService.SetReservationAsync(
                        resVm.Drama.Id,
                        isReserved: false,
                        cancellationToken: ct
                    );
                }
                break;
            case "Follows":
                if (item is UserItemViewModel userVm && !string.IsNullOrEmpty(userVm.Id))
                {
                    await followService.SetFollowAsync(
                        userVm.Id,
                        active: false,
                        cancellationToken: ct
                    );
                }
                break;
            case "Downloads":
                await DeleteDownloadItemAsync(item, ct);
                break;
        }
    }

    private async Task DeleteHistoryItemsAsync(
        UserSpaceSubTabItemViewModel? subTab,
        IReadOnlyList<UserSpaceManageableItemViewModel> items,
        CancellationToken ct
    )
    {
        PhoenixContentType contentType = subTab?.Value is PhoenixContentType t
            ? t
            : PhoenixContentType.Drama;

        List<HistoryDeleteEntry> onlineEntries = [];
        List<HistoryDeleteEntry> localEntries = [];

        foreach (UserSpaceManageableItemViewModel item in items)
        {
            (string targetId, string? videoId, bool isLocal) = item switch
            {
                DramaItemViewModel d => (d.Drama.Id, d.InitialVideoId, d.IsLocal),
                UserVideoAlbumItemViewModel a => (a.Id, null, a.IsLocal),
                UserShortVideoItemViewModel s => (s.Data.Id, s.Id, s.IsLocal),
                UserPostItemViewModel p => (p.Id, null, p.IsLocal),
                UserBookItemViewModel b => (b.Id, null, b.IsLocal),
                UserAudiobookItemViewModel ab => (ab.Id, null, ab.IsLocal),
                _ => (string.Empty, null, false),
            };

            if (string.IsNullOrEmpty(targetId) && string.IsNullOrEmpty(videoId))
            {
                continue;
            }

            HistoryDeleteEntry entry = new()
            {
                ContentType = contentType,
                TargetId = string.IsNullOrEmpty(targetId) ? videoId! : targetId,
            };
            if (isLocal)
            {
                localEntries.Add(entry);
            }
            else
            {
                onlineEntries.Add(entry);
            }
        }

        if (onlineEntries.Count > 0)
        {
            await historyService.DeleteHistoryBatchAsync(onlineEntries, deleteOnline: true, ct);
        }

        if (localEntries.Count > 0)
        {
            await historyService.DeleteHistoryBatchAsync(localEntries, deleteOnline: false, ct);
        }
    }

    private async Task DeleteFavoriteItemAsync(
        UserSpaceSubTabItemViewModel? subTab,
        UserSpaceManageableItemViewModel item,
        CancellationToken ct
    )
    {
        PhoenixContentType contentType = subTab?.Value is PhoenixContentType t
            ? t
            : PhoenixContentType.Drama;

        string targetId = item switch
        {
            DramaItemViewModel d => d.Drama.Id,
            UserVideoAlbumItemViewModel a => a.Id,
            UserShortVideoItemViewModel s => s.Id,
            UserPostItemViewModel p => p.Id,
            UserBookItemViewModel b => b.Id,
            UserAudiobookItemViewModel ab => ab.Id,
            _ => string.Empty,
        };

        if (string.IsNullOrEmpty(targetId))
        {
            return;
        }

        await favoriteService.SetFavoriteAsync(
            new FavoriteTarget { ContentType = contentType, TargetId = targetId },
            isFavorite: false,
            cancellationToken: ct
        );
    }

    private async Task DeleteViewLaterItemAsync(
        UserSpaceSubTabItemViewModel? subTab,
        UserSpaceManageableItemViewModel item,
        CancellationToken ct
    )
    {
        ViewLaterType type = subTab?.Value is ViewLaterType t ? t : ViewLaterType.Drama;
        string id = item switch
        {
            DramaItemViewModel d => d.Drama.Id,
            UserVideoAlbumItemViewModel a => a.Id,
            UserShortVideoItemViewModel s => s.Id,
            UserPostItemViewModel p => p.Id,
            UserBookItemViewModel b => b.Id,
            UserAudiobookItemViewModel ab => ab.Id,
            _ => string.Empty,
        };

        if (!string.IsNullOrEmpty(id))
        {
            await viewLaterService.RemoveAsync(id, type, ct);
        }
    }

    private async Task DeleteLikeItemAsync(
        UserSpaceSubTabItemViewModel? subTab,
        UserSpaceManageableItemViewModel item,
        CancellationToken ct
    )
    {
        LikeType likeType = subTab?.Value is LikeType t ? t : LikeType.Drama;
        if (item is DramaItemViewModel d && !string.IsNullOrEmpty(d.Drama.Id))
        {
            await likeService.SetDramaEpisodeLikeAsync(
                d.Drama.Id,
                d.InitialVideoId ?? string.Empty,
                active: false,
                cancellationToken: ct
            );
            return;
        }

        string id = item switch
        {
            UserVideoAlbumItemViewModel a => a.Id,
            UserShortVideoItemViewModel s => s.Id,
            UserPostItemViewModel p => p.Id,
            _ => string.Empty,
        };

        if (!string.IsNullOrEmpty(id))
        {
            await likeService.SetLikeAsync(id, active: false, likeType, cancellationToken: ct);
        }
    }

    private async Task DeleteDownloadItemAsync(
        UserSpaceManageableItemViewModel item,
        CancellationToken ct
    )
    {
        string? folderPath = item switch
        {
            DramaItemViewModel d => d.LocalEntry?.FolderPath,
            UserVideoAlbumItemViewModel a => a.LocalEntry?.FolderPath,
            UserShortVideoItemViewModel s => s.LocalEntry?.FolderPath,
            UserPostItemViewModel p => p.LocalEntry?.FolderPath,
            UserBookItemViewModel b => b.LocalEntry?.FolderPath,
            UserAudiobookItemViewModel ab => ab.LocalEntry?.FolderPath,
            _ => null,
        };

        if (!string.IsNullOrWhiteSpace(folderPath))
        {
            await downloadService.DeleteLocalWorkAsync(folderPath, ct);
        }
    }
}
