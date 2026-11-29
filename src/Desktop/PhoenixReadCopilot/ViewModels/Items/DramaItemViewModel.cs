using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Core.Models.Pin;
using PhoenixReadCopilot.Forms;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Strings;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 短剧卡片项视图模型 (专用于推荐、榜单、筛选、搜索、相关推荐与追剧列表).
/// </summary>
internal partial class DramaItemViewModel : ViewModelBase
{
    private static readonly ILogger<DramaItemViewModel> _logger = Ioc.Default.GetRequiredService<
        ILogger<DramaItemViewModel>
    >();

    /// <summary>
    /// 短剧原始数据实体.
    /// </summary>
    public Drama Drama { get; }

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

    #region 视图展示属性

    /// <summary>
    /// 标签.
    /// </summary>
    public string? Tag => Drama.Category;

    /// <summary>
    /// 评分 (如 "9.5").
    /// </summary>
    public string? Score => Drama.Score;

    /// <summary>
    /// 是否有评分.
    /// </summary>
    public bool HasScore => !string.IsNullOrWhiteSpace(Score) && Score != "0" && Score != "0.0";

    /// <summary>
    /// 总集数.
    /// </summary>
    public int EpisodeCount => Drama.EpisodeCount;

    /// <summary>
    /// 是否有集数.
    /// </summary>
    public bool HasEpisodeCount => EpisodeCount > 0;

    /// <summary>
    /// 集数格式化文本.
    /// </summary>
    public string? EpisodeCountText => $"{EpisodeCount}{Resources.EpisodeCount(EpisodeCount)}";

    /// <summary>
    /// 播放量.
    /// </summary>
    public long? PlayCount { get; }

    /// <summary>
    /// 播放量文本.
    /// </summary>
    public string? PlayCountText =>
        PlayCount.HasValue ? FormatHelper.FormatCount(Convert.ToInt64(PlayCount.Value)) : null;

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

    #endregion

    public DramaItemViewModel(Drama drama, VideoCardStyle style = VideoCardStyle.Recommend)
    {
        Drama = drama;
        Style = style;

        CoverUri = UriHelper.TryCreateAbsolute(drama.CoverUrl);

        if (long.TryParse(drama.Views, out long vc))
        {
            PlayCount = vc;
        }

        if (!string.IsNullOrEmpty(drama.Id))
        {
            IsFavorited = ItemServices.Favorite.IsFavorited(drama.Id);
        }
    }

    #region 命令

    [RelayCommand]
    public void Play()
    {
        if (!string.IsNullOrEmpty(Drama.Id))
        {
            _ = ItemServices.Drama.GetDramaDetailsAsync(Drama.Id);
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
    private void OpenInNewWindow() =>
        new PlayerWindow().OpenPlayable(
            PlayableMedia.FromDrama(Drama, InitialEpisodeId, InitialPositionMs)
        );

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
            DramaDetails details = await ItemServices.Drama.GetDramaDetailsAsync(Drama.Id);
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
    private async Task AddToViewLaterAsync()
    {
        try
        {
            await ItemServices.ViewLater.AddAsync(Drama);
            ItemServices.Notification.ShowInAppNotification(
                Resources.AddViewLaterSucceed,
                NotificationType.Success
            );
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"添加稍后再看失败");
            ItemServices.Notification.ShowInAppNotification(
                Resources.AddViewLaterFailed,
                NotificationType.Error
            );
        }
    }

    [RelayCommand]
    private void Pin()
    {
        string coverUri = CoverUri?.AbsoluteUri ?? string.Empty;
        PinItem pinItem = new(Drama.Id, Drama.Title, coverUri, PinType.Drama);
        ItemServices.Pinner.AddItem(pinItem);
    }

    #endregion
}
