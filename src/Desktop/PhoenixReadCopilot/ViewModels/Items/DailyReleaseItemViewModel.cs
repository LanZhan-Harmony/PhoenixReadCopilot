using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Core.Models.Pin;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.Windows;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 上新日历与待播预约短剧项视图模型.
/// </summary>
internal sealed partial class DailyReleaseItemViewModel : UserSpaceManageableItemViewModel
{
    private static readonly ILogger<DailyReleaseItemViewModel> _logger =
        Ioc.Default.GetRequiredService<ILogger<DailyReleaseItemViewModel>>();

    /// <summary>
    /// 上新日历原始实体.
    /// </summary>
    public DailyReleaseItem DailyRelease { get; }

    /// <summary>
    /// 短剧原始实体.
    /// </summary>
    public Drama Drama => DailyRelease.Drama;

    /// <summary>
    /// 标题.
    /// </summary>
    public string Title => Drama.Title;

    /// <summary>
    /// 封面地址.
    /// </summary>
    public Uri? CoverUri { get; }

    #region 视图展示属性

    /// <summary>
    /// 标签（取单一分类或题材）.
    /// </summary>
    public string Tag { get; }

    /// <summary>
    /// 总集数.
    /// </summary>
    public int EpisodeCount => Drama.EpisodeCount;

    /// <summary>
    /// 集数格式化文本.
    /// </summary>
    public string? EpisodeCountText =>
        FormatHelper.FormatPlural(
            EpisodeCount,
            Resources.EpisodeCountSingularFormat,
            Resources.EpisodeCountFormat
        );

    /// <summary>
    /// 是否已正式上线.
    /// </summary>
    public bool IsOnline => DailyRelease.IsOnline;

    /// <summary>
    /// 上线说明或副标题备注.
    /// </summary>
    public string? ReleaseNote => DailyRelease.Note;

    /// <summary>
    /// 是否包含预告短视频.
    /// </summary>
    public bool HasTrailers => Drama.TrailerVideoIds is { Count: > 0 };

    /// <summary>
    /// 上线状态展示文案.
    /// </summary>
    public string OnlineStatusText =>
        HasTrailers
            ? Resources.Trailer
            : (
                IsOnline
                    ? Resources.Online
                    : (!string.IsNullOrWhiteSpace(ReleaseNote) ? ReleaseNote : Resources.Upcoming)
            );

    /// <summary>
    /// 评分.
    /// </summary>
    public double Score => Drama.Score;

    /// <summary>
    /// 是否已预约.
    /// </summary>
    [ObservableProperty]
    public partial bool IsReserved { get; set; }

    /// <summary>
    /// 是否正在操作预约.
    /// </summary>
    [ObservableProperty]
    public partial bool IsReserving { get; set; }

    /// <summary>
    /// 是否已追剧/收藏.
    /// </summary>
    [ObservableProperty]
    public partial bool IsFavorited { get; set; }

    #endregion

    public DailyReleaseItemViewModel(DailyReleaseItem item)
    {
        DailyRelease = item;

        CoverUri = UriHelper.TryCreateAbsolute(item.Drama.CoverUrl);
        Tag = !string.IsNullOrWhiteSpace(item.Drama.Category)
            ? item.Drama.Category
            : (item.Categories.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c)) ?? string.Empty);

        if (!string.IsNullOrEmpty(item.Drama.Id))
        {
            IsReserved = ItemServices.Reservation.IsReserved(item.Drama.Id);
            IsFavorited = ItemServices.Favorite.IsFavorited(item.Drama.Id);
        }
    }

    #region 命令

    [RelayCommand]
    public void Play()
    {
        if (TryToggleSelection())
        {
            return;
        }

        // 若尚未正式上线：有预告则播放预告短视频，否则点击卡片触发预约
        if (!IsOnline)
        {
            if (HasTrailers)
            {
                PlayTrailers();
            }
            else
            {
                _ = ToggleReservationAsync();
            }
            return;
        }

        if (!string.IsNullOrEmpty(Drama.Id))
        {
            _ = ItemServices.Content.GetDramaDetailsAsync(Drama.Id);
        }

        PlayerDisplayMode preferDisplayMode = ItemServices.Settings.DefaultPlayerDisplayMode;
        if (preferDisplayMode == PlayerDisplayMode.NewWindow)
        {
            OpenInNewWindow();
            return;
        }

        ItemServices.Navigation.NavigateToOver(
            typeof(VideoPlayerPage),
            PlayableMedia.FromDrama(Drama)
        );
    }

    [RelayCommand]
    public void PlayTrailers()
    {
        if (!HasTrailers)
        {
            return;
        }

        PlayableMedia playable = PlayableMedia.FromTrailers(Drama);
        if (ItemServices.Settings.DefaultPlayerDisplayMode == PlayerDisplayMode.NewWindow)
        {
            new PlayerWindow().OpenPlayable(playable);
            return;
        }

        ItemServices.Navigation.NavigateToOver(typeof(VideoPlayerPage), playable);
    }

    [RelayCommand]
    public async Task ToggleReservationAsync()
    {
        if (IsReserving || string.IsNullOrEmpty(Drama.Id))
        {
            return;
        }

        IsReserving = true;
        try
        {
            bool targetActive = !IsReserved;
            long releaseTimeSeconds = DailyRelease.ScheduledReleaseAt?.ToUnixTimeSeconds() ?? 0;
            bool success = await ItemServices.Reservation.SetReservationAsync(
                Drama.Id,
                targetActive,
                title: Drama.Title,
                coverUri: CoverUri,
                releaseAtUnixSeconds: releaseTimeSeconds,
                trailerVideoIds: Drama.TrailerVideoIds
            );

            if (success)
            {
                IsReserved = targetActive;
                string msg = targetActive
                    ? Resources.ReserveSucceed
                    : Resources.CancelReserveSucceed;
                ItemServices.Notification.ShowInAppNotification(msg, NotificationType.Success);
            }
            else
            {
                ItemServices.Notification.ShowInAppNotification(
                    Resources.ReserveFailed,
                    NotificationType.Warning
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"操作剧集预约状态失败: {Drama.Id}");
            ItemServices.Notification.ShowInAppNotification(
                Resources.ReserveFailed,
                NotificationType.Error
            );
        }
        finally
        {
            IsReserving = false;
        }
    }

    [RelayCommand]
    private void PlayIncognito()
    {
        PlayableMedia playable = (
            !IsOnline && HasTrailers
                ? PlayableMedia.FromTrailers(Drama)
                : PlayableMedia.FromDrama(Drama)
        ) with
        {
            IsIncognito = true,
        };

        if (ItemServices.Settings.DefaultPlayerDisplayMode == PlayerDisplayMode.NewWindow)
        {
            new PlayerWindow().OpenPlayable(playable);
            return;
        }

        ItemServices.Navigation.NavigateToOver(typeof(VideoPlayerPage), playable);
    }

    [RelayCommand]
    private void OpenInNewWindow() =>
        new PlayerWindow().OpenPlayable(PlayableMedia.FromDrama(Drama));

    [RelayCommand]
    private Task AddToViewLaterAsync() =>
        ItemServices.AddToViewLaterAsync(Drama, ViewLaterType.Drama, _logger);

    [RelayCommand]
    private void Pin()
    {
        string coverUri = CoverUri?.AbsoluteUri ?? string.Empty;
        PinItem pinItem = new(Drama.Id, Drama.Title, coverUri, PinType.Drama);
        ItemServices.Pinner.AddItem(pinItem);
    }

    #endregion
}
