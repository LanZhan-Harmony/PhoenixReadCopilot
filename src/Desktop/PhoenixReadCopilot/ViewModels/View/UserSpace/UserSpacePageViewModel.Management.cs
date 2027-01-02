using System.Collections;
using System.Collections.Specialized;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 个人空间管理与批量选择状态协调（保持主 ViewModel 精简）.
/// </summary>
internal sealed partial class UserSpacePageViewModel
{
    private bool _isUpdatingSelectAll;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSubTabsBar))]
    public partial bool IsSelectionMode { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedCountText))]
    public partial int SelectedCount { get; set; }

    [ObservableProperty]
    public partial bool IsAllSelected { get; set; }

    /// <summary>
    /// 当前板块是否支持管理/删除（仅本人主页且处于可管理板块）.
    /// </summary>
    public bool CanManageCurrentSection =>
        IsMe
        && SelectedSection?.Id
            is "History"
                or "Favorite"
                or "ViewLater"
                or "Likes"
                or "Reservation"
                or "Follows"
                or "Downloads";

    /// <summary>
    /// 是否显示子分类栏（选择模式下隐藏以展示覆盖操作栏）.
    /// </summary>
    public bool ShowSubTabsBar => (SelectedSection?.HasSubTabs ?? false) && !IsSelectionMode;

    /// <summary>
    /// 已选择项目提示文案.
    /// </summary>
    public string SelectedCountText =>
        FormatHelper.FormatPlural(
            SelectedCount,
            Resources.SelectedItemsCountSingularFormat,
            Resources.SelectedItemsCountFormat
        );

    private void InitializeManagementWatchers()
    {
        INotifyCollectionChanged[] collections =
        [
            Dramas,
            VideoAlbums,
            ShortVideos,
            Posts,
            Books,
            Audiobooks,
            Reservations,
            Relations,
        ];

        foreach (INotifyCollectionChanged col in collections)
        {
            col.CollectionChanged += OnManageableCollectionChanged;
        }

        _reservationService.ReservationChanged += OnReservationServiceChanged;
    }

    private void OnReservationServiceChanged(object? sender, EventArgs e)
    {
        if (_isUninitializing || !IsMe || SelectedSection?.Id != "Reservation")
        {
            return;
        }

        _dispatcherQueue.TryEnqueue(() =>
        {
            if (_isUninitializing || SelectedSection?.Id != "Reservation")
            {
                return;
            }

            for (int i = Reservations.Count - 1; i >= 0; i--)
            {
                if (!Reservations[i].IsReserved)
                {
                    Reservations.RemoveAt(i);
                }
            }
            CheckEmptyState(SelectedSection);
        });
    }

    private void OnManageableCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
        {
            foreach (object item in e.NewItems)
            {
                if (item is UserSpaceManageableItemViewModel vm)
                {
                    ApplyManagementState(vm);
                }
            }
        }

        UpdateSelectionStats();
    }

    private void ApplyManagementState(UserSpaceManageableItemViewModel vm)
    {
        string? sectionId = SelectedSection?.Id;
        vm.CanManage = CanManageCurrentSection;
        vm.CanAddToViewLater = sectionId != "ViewLater";
        vm.DeleteMenuText = sectionId switch
        {
            "History" => Resources.RemoveFromHistory,
            "Favorite" => Resources.Unfavorite,
            "ViewLater" => Resources.RemoveFromViewLater,
            "Likes" => Resources.Unlike,
            "Reservation" => Resources.CancelReserve,
            "Follows" => Resources.Unfollow,
            "Downloads" => Resources.DeleteLocalFiles,
            _ => Resources.Delete,
        };
        vm.IsSelectionMode = IsSelectionMode && vm.CanManage;
        vm.SelectionChangedCallback = _ => UpdateSelectionStats();
        vm.DeleteRequestedCallback = DeleteSingleItemAsync;
    }

    private void RefreshAllItemsManagementState()
    {
        foreach (UserSpaceManageableItemViewModel item in EnumerateActiveManageableItems())
        {
            ApplyManagementState(item);
        }

        UpdateSelectionStats();
    }

    private IEnumerable<UserSpaceManageableItemViewModel> EnumerateActiveManageableItems()
    {
        IList[] lists =
        [
            Dramas,
            VideoAlbums,
            ShortVideos,
            Posts,
            Books,
            Audiobooks,
            Reservations,
            Relations,
        ];

        foreach (IList list in lists)
        {
            foreach (object obj in list)
            {
                if (obj is UserSpaceManageableItemViewModel vm)
                {
                    yield return vm;
                }
            }
        }
    }

    public void ClearSelection()
    {
        _isUpdatingSelectAll = true;
        try
        {
            foreach (UserSpaceManageableItemViewModel item in EnumerateActiveManageableItems())
            {
                item.IsSelected = false;
            }
        }
        finally
        {
            _isUpdatingSelectAll = false;
        }

        UpdateSelectionStats();
    }

    [RelayCommand]
    private void ToggleSelectAll()
    {
        List<UserSpaceManageableItemViewModel> all = [.. EnumerateActiveManageableItems()];
        if (all.Count == 0)
        {
            return;
        }

        bool targetState = !IsAllSelected;
        _isUpdatingSelectAll = true;
        try
        {
            foreach (UserSpaceManageableItemViewModel item in all)
            {
                item.IsSelected = targetState;
            }
        }
        finally
        {
            _isUpdatingSelectAll = false;
        }

        UpdateSelectionStats();
    }

    [RelayCommand]
    private async Task DeleteSelectedAsync()
    {
        if (!CanManageCurrentSection || SelectedSection is null)
        {
            return;
        }

        List<UserSpaceManageableItemViewModel> selected =
        [
            .. EnumerateActiveManageableItems().Where(i => i.IsSelected),
        ];
        if (selected.Count == 0)
        {
            return;
        }

        bool deleted = await _deleteCoordinator.DeleteItemsAsync(
            SelectedSection.Id,
            SelectedSection.SelectedSubTab,
            selected,
            isBatch: true
        );
        if (!deleted)
        {
            return;
        }

        RemoveItemsFromCollections(selected);
        IsSelectionMode = false;
        RefreshAllItemsManagementState();
        if (SelectedSection.Id == "History")
        {
            _ = LoadSectionDataAsync(
                SelectedSection,
                SelectedSection.SelectedSubTab,
                reset: true,
                forceRefresh: true
            );
            return;
        }

        CheckEmptyState(SelectedSection);
    }

    private async Task DeleteSingleItemAsync(UserSpaceManageableItemViewModel item)
    {
        if (!CanManageCurrentSection || SelectedSection is null)
        {
            return;
        }

        bool deleted = await _deleteCoordinator.DeleteItemsAsync(
            SelectedSection.Id,
            SelectedSection.SelectedSubTab,
            [item],
            isBatch: false
        );
        if (!deleted)
        {
            return;
        }

        RemoveItemsFromCollections([item]);
        CheckEmptyState(SelectedSection);
    }

    private void RemoveItemsFromCollections(
        IReadOnlyCollection<UserSpaceManageableItemViewModel> items
    )
    {
        foreach (UserSpaceManageableItemViewModel item in items)
        {
            switch (item)
            {
                case DramaItemViewModel d:
                    Dramas.Remove(d);
                    _snapshotVideos.Remove(d);
                    break;
                case UserVideoAlbumItemViewModel a:
                    VideoAlbums.Remove(a);
                    _snapshotVideoAlbums.Remove(a);
                    break;
                case UserShortVideoItemViewModel s:
                    ShortVideos.Remove(s);
                    _snapshotShortVideos.Remove(s);
                    break;
                case UserPostItemViewModel p:
                    Posts.Remove(p);
                    _snapshotPosts.Remove(p);
                    break;
                case UserBookItemViewModel b:
                    Books.Remove(b);
                    _snapshotBooks.Remove(b);
                    break;
                case UserAudiobookItemViewModel ab:
                    Audiobooks.Remove(ab);
                    _snapshotAudiobooks.Remove(ab);
                    break;
                case DailyReleaseItemViewModel r:
                    Reservations.Remove(r);
                    _snapshotReservations.Remove(r);
                    break;
                case UserItemViewModel u:
                    Relations.Remove(u);
                    _snapshotRelations.Remove(u);
                    break;
            }
        }
    }

    private void UpdateSelectionStats()
    {
        if (_isUpdatingSelectAll)
        {
            return;
        }

        List<UserSpaceManageableItemViewModel> all = [.. EnumerateActiveManageableItems()];
        int selected = all.Count(i => i.IsSelected);
        SelectedCount = selected;
        IsAllSelected = all.Count > 0 && selected == all.Count;

        bool shouldBeSelectionMode = CanManageCurrentSection && selected > 0;
        if (IsSelectionMode != shouldBeSelectionMode)
        {
            IsSelectionMode = shouldBeSelectionMode;
            foreach (UserSpaceManageableItemViewModel item in all)
            {
                item.IsSelectionMode = shouldBeSelectionMode && item.CanManage;
            }
        }
    }

    private void ExitSelectionModeOnSectionSwitch()
    {
        IsSelectionMode = false;
        SelectedCount = 0;
        IsAllSelected = false;
        OnPropertyChanged(nameof(CanManageCurrentSection));
        OnPropertyChanged(nameof(ShowSubTabsBar));
    }
}
