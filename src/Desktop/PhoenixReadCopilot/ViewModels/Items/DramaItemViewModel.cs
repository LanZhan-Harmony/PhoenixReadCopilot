using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Core.Models.Pin;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.Windows;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 短剧卡片项视图模型 (专用于推荐、榜单、筛选、搜索、相关推荐与追剧列表).
/// </summary>
internal partial class DramaItemViewModel : UserSpaceManageableItemViewModel
{
    private static readonly ILogger<DramaItemViewModel> _logger = Ioc.Default.GetRequiredService<
        ILogger<DramaItemViewModel>
    >();

    /// <summary>
    /// 短剧原始数据实体.
    /// </summary>
    public Drama Drama { get; }

    /// <summary>
    /// 本地已下载作品条目（非空时点击直接离线播放）.
    /// </summary>
    public LocalLibraryEntry? LocalEntry { get; init; }

    /// <summary>
    /// 强制标记为本地历史（即使文件夹已被删除）.
    /// </summary>
    public bool IsLocalOverride { get; init; }

    /// <summary>
    /// 是否为本地项目（用于封面右上角角标显示）.
    /// </summary>
    public bool IsLocal => LocalEntry is not null || IsLocalOverride;

    /// <summary>
    /// 标题.
    /// </summary>
    public string Title => Drama.Title;

    /// <summary>
    /// 封面地址.
    /// </summary>
    public Uri? CoverUri { get; }

    /// <summary>
    /// 初始起播剧集 ID.
    /// </summary>
    public string? InitialEpisodeId { get; init; }

    /// <summary>
    /// 初始起播进度（毫秒）.
    /// </summary>
    public long? InitialPositionMs { get; init; }

    /// <summary>
    /// 观看进度展示文本（仅历史记录等场景赋值）.
    /// </summary>
    public string? ProgressText { get; init; }

    /// <summary>
    /// 是否隐藏评分（历史记录场景不显示评分）.
    /// </summary>
    public bool HideScore { get; init; }

    #region 视图展示属性

    /// <summary>
    /// 标签.
    /// </summary>
    public string? Tag => Drama.Category;

    /// <summary>
    /// 评分.
    /// </summary>
    public double Score => HideScore ? 0 : Drama.Score;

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
    /// 封面左下角展示文本（历史记录优先显示进度，否则显示总集数）.
    /// </summary>
    public string? CoverBottomLeftText =>
        !string.IsNullOrEmpty(ProgressText) ? ProgressText : EpisodeCountText;

    /// <summary>
    /// 播放量.
    /// </summary>
    public long PlayCount { get; }

    /// <summary>
    /// 卡片呈现样式.
    /// </summary>
    public VideoCardStyle Style { get; }

    /// <summary>
    /// 上线日期文本.
    /// </summary>
    public string OnlineDate => Drama.OnlineDate;

    /// <summary>
    /// 是否显示上线日期徽章（仅上新分区且存在上线日期时显示）.
    /// </summary>
    public bool ShowOnlineDate =>
        Style == VideoCardStyle.NewArrival && !string.IsNullOrWhiteSpace(OnlineDate);

    /// <summary>
    /// 是否已追剧/收藏.
    /// </summary>
    [ObservableProperty]
    public partial bool IsFavorited { get; set; }

    /// <summary>
    /// 是否为未上线剧集.
    /// </summary>
    public bool IsUpcoming => Drama.Status == ReleaseStatus.Upcoming;

    /// <summary>
    /// 是否包含预告短视频.
    /// </summary>
    public bool HasTrailers => Drama.TrailerVideoIds is { Count: > 0 };

    /// <summary>
    /// 是否已预约（未上线剧集使用）.
    /// </summary>
    [ObservableProperty]
    public partial bool IsReserved { get; set; }

    /// <summary>
    /// 是否正在提交预约请求.
    /// </summary>
    [ObservableProperty]
    public partial bool IsReserving { get; set; }

    #endregion

    public DramaItemViewModel(Drama drama, VideoCardStyle style = VideoCardStyle.Recommend)
    {
        Drama = drama;
        Style = style;

        CoverUri = UriHelper.TryCreateAbsolute(drama.CoverUrl);

        PlayCount = drama.PlayCount;

        if (!string.IsNullOrEmpty(drama.Id))
        {
            IsFavorited = ItemServices.Favorite.IsFavorited(drama.Id);
            if (IsUpcoming)
            {
                IsReserved = ItemServices.Reservation.IsReserved(drama.Id);
            }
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

        if (IsUpcoming)
        {
            if (HasTrailers)
            {
                PlayTrailers();
            }

            return;
        }

        if (LocalEntry is not null)
        {
            PlayerDisplayMode localDisplayMode = ItemServices.Settings.DefaultPlayerDisplayMode;
            PlayableMedia localPlayable = PlayableMedia.FromLocalEntry(
                LocalEntry,
                InitialEpisodeId,
                InitialPositionMs
            );
            if (localDisplayMode == PlayerDisplayMode.NewWindow)
            {
                new PlayerWindow().OpenPlayable(localPlayable);
            }
            else
            {
                ItemServices.Navigation.NavigateToOver(typeof(VideoPlayerPage), localPlayable);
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
            PlayableMedia.FromDrama(Drama, InitialEpisodeId, InitialPositionMs)
        );
    }

    [RelayCommand]
    private void PlayTrailers()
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
    private void PlayIncognito()
    {
        if (IsUpcoming)
        {
            if (HasTrailers)
            {
                PlayableMedia trailerPlayable = PlayableMedia.FromTrailers(Drama) with
                {
                    IsIncognito = true,
                };
                if (ItemServices.Settings.DefaultPlayerDisplayMode == PlayerDisplayMode.NewWindow)
                {
                    new PlayerWindow().OpenPlayable(trailerPlayable);
                }
                else
                {
                    ItemServices.Navigation.NavigateToOver(
                        typeof(VideoPlayerPage),
                        trailerPlayable
                    );
                }
            }

            return;
        }

        PlayableMedia playable = (
            LocalEntry is not null
                ? PlayableMedia.FromLocalEntry(LocalEntry, InitialEpisodeId, InitialPositionMs)
                : PlayableMedia.FromDrama(Drama, InitialEpisodeId, InitialPositionMs)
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
    private void OpenInNewWindow()
    {
        if (IsUpcoming)
        {
            if (HasTrailers)
            {
                new PlayerWindow().OpenPlayable(PlayableMedia.FromTrailers(Drama));
            }

            return;
        }

        PlayableMedia playable = LocalEntry is not null
            ? PlayableMedia.FromLocalEntry(LocalEntry, InitialEpisodeId, InitialPositionMs)
            : PlayableMedia.FromDrama(Drama, InitialEpisodeId, InitialPositionMs);
        new PlayerWindow().OpenPlayable(playable);
    }

    [RelayCommand]
    private async Task ToggleReservationAsync()
    {
        if (IsReserving || string.IsNullOrEmpty(Drama.Id))
        {
            return;
        }

        IsReserving = true;
        try
        {
            bool targetActive = !IsReserved;
            bool success = await ItemServices.Reservation.SetReservationAsync(
                Drama.Id,
                targetActive,
                title: Drama.Title,
                coverUri: CoverUri,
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
            _logger.ZLogError(ex, $"操作短剧预约失败: {Drama.Id}");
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
    private async Task ToggleFavoriteAsync()
    {
        if (string.IsNullOrEmpty(Drama.Id))
        {
            return;
        }

        bool targetState = !IsFavorited;
        string? videoId = InitialEpisodeId;
        if (string.IsNullOrEmpty(videoId))
        {
            DramaDetails details = await ItemServices.Content.GetDramaDetailsAsync(Drama.Id);
            videoId = details.Episodes.FirstOrDefault()?.VideoId;
        }

        if (string.IsNullOrEmpty(videoId))
        {
            ItemServices.Notification.ShowInAppNotification(
                Resources.FavoriteFailed,
                NotificationType.Warning
            );
            return;
        }

        bool success = await ItemServices.Favorite.SetFavoriteAsync(
            FavoriteTarget.FromDrama(Drama.Id, videoId),
            targetState,
            Drama
        );
        if (success)
        {
            IsFavorited = targetState;
            string msg = targetState
                ? Resources.AddFavoriteSucceed
                : Resources.CancelFavoriteSucceed;
            ItemServices.Notification.ShowInAppNotification(msg, NotificationType.Success);
        }
        else
        {
            ItemServices.Notification.ShowInAppNotification(
                Resources.FavoriteFailed,
                NotificationType.Warning
            );
        }
    }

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
