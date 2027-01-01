using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Pages;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.ViewModels.Items;
using Windows.ApplicationModel.DataTransfer;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 播放器社交互动视图模型（点赞、收藏、关注作者、分享、稍后再看）.
/// </summary>
internal sealed partial class VideoInteractionViewModel : ViewModelBase, IDisposable
{
    private readonly VideoPlayerMetadataViewModel _metadata;
    private readonly ILikeService _likeService;
    private readonly IFavoriteService _favoriteService;
    private readonly IFollowService _followService;
    private readonly IShareService _shareService;
    private readonly IReservationService _reservationService;
    private readonly IViewLaterService _viewLaterService;
    private readonly INavigationService _navigationService;
    private readonly INotificationService _notificationService;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly ILogger<VideoInteractionViewModel> _logger;
    private bool _disposed;

    [ObservableProperty]
    public partial bool IsLiked { get; set; }

    [ObservableProperty]
    public partial bool IsFavorited { get; set; }

    [ObservableProperty]
    public partial List<PlayerFavoriteFolderViewModel>? FavoriteFolders { get; set; }

    [ObservableProperty]
    public partial bool IsRelatedDramaReserved { get; set; }

    [ObservableProperty]
    public partial bool IsRelatedDramaReserving { get; set; }

    public VideoInteractionViewModel(
        VideoPlayerMetadataViewModel metadata,
        ILikeService likeService,
        IFavoriteService favoriteService,
        IFollowService followService,
        IShareService shareService,
        IReservationService reservationService,
        IViewLaterService viewLaterService,
        INavigationService navigationService,
        INotificationService notificationService,
        DispatcherQueue dispatcherQueue,
        ILogger<VideoInteractionViewModel> logger
    )
    {
        _metadata = metadata;
        _likeService = likeService;
        _favoriteService = favoriteService;
        _followService = followService;
        _shareService = shareService;
        _reservationService = reservationService;
        _viewLaterService = viewLaterService;
        _navigationService = navigationService;
        _notificationService = notificationService;
        _dispatcherQueue = dispatcherQueue;
        _logger = logger;

        _favoriteService.FavoriteChanged += OnFavoriteChanged;
        _likeService.LikeChanged += OnLikeChanged;
        _reservationService.ReservationChanged += OnReservationServiceChanged;
    }

    /// <summary>
    /// 同步当前分集或短视频的点赞状态.
    /// </summary>
    public void SyncLikeState(string videoId, ShortVideo? shortVideo = null)
    {
        if (string.IsNullOrEmpty(videoId))
        {
            IsLiked = false;
            return;
        }

        if (_metadata.CurrentMediaType == MediaType.Drama)
        {
            IsLiked = _likeService.IsLiked(_metadata.MediaId, videoId);
            return;
        }

        IsLiked =
            _likeService.IsLiked(videoId, LikeType.ShortVideo) || (shortVideo?.IsLiked ?? false);

        if (shortVideo is { IsLiked: true })
        {
            _likeService.SyncLikedState(shortVideo.Id, LikeType.ShortVideo, true);
        }
    }

    /// <summary>
    /// 同步短视频的本地收藏状态.
    /// </summary>
    public void SyncShortVideoFavoriteState(ShortVideo video)
    {
        if (_metadata.CurrentMediaType != MediaType.ShortVideo)
        {
            return;
        }

        IsFavorited =
            _favoriteService.IsFavorited(video.Id, PhoenixContentType.ShortVideo)
            || video.IsFavorited;
        if (video.IsFavorited)
        {
            _favoriteService.SyncFavoritedState(
                video.Id,
                PhoenixContentType.ShortVideo,
                true,
                video
            );
        }
    }

    /// <summary>
    /// 异步刷新收藏状态.
    /// </summary>
    public async Task RefreshFavoriteStateAsync(
        string id,
        PhoenixContentType contentType,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrEmpty(id))
        {
            return;
        }

        try
        {
            bool favorited = await _favoriteService.IsFavoritedAsync(
                id,
                contentType,
                cancellationToken: cancellationToken
            );
            if (!cancellationToken.IsCancellationRequested)
            {
                _dispatcherQueue.TryEnqueue(() =>
                {
                    if (!cancellationToken.IsCancellationRequested)
                    {
                        IsFavorited = favorited;
                    }
                });
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>
    /// 获取当前媒体对应的收藏内容类型.
    /// </summary>
    public PhoenixContentType GetFavoriteContentType() =>
        _metadata.CurrentMediaType switch
        {
            MediaType.VideoAlbum => PhoenixContentType.VideoAlbum,
            MediaType.ShortVideo => PhoenixContentType.ShortVideo,
            _ => PhoenixContentType.Drama,
        };

    /// <summary>
    /// 重置互动状态.
    /// </summary>
    public void Reset()
    {
        IsLiked = false;
        IsFavorited = false;
        FavoriteFolders = null;
    }

    [RelayCommand]
    private async Task ToggleLikeAsync()
    {
        try
        {
            string mediaId = _metadata.MediaId;
            string targetVideoId = _metadata.CurrentVideoId;
            if (string.IsNullOrEmpty(mediaId) || string.IsNullOrEmpty(targetVideoId))
            {
                return;
            }

            bool state = !IsLiked;
            PhoenixOperationResult res =
                _metadata.CurrentMediaType == MediaType.Drama
                    ? await _likeService.SetDramaEpisodeLikeAsync(
                        mediaId,
                        targetVideoId,
                        state,
                        drama: _metadata.DramaDetails?.Drama
                    )
                    : await _likeService.SetLikeAsync(
                        targetVideoId,
                        state,
                        LikeType.ShortVideo,
                        _metadata.CurrentShortVideo
                    );

            if (res.Succeeded)
            {
                IsLiked = state;
                _metadata.LikeCount = Math.Max(0, _metadata.LikeCount + (state ? 1 : -1));
                string tip = state
                    ? Strings.Resources.LikeSucceed
                    : Strings.Resources.UnlikeSucceed;
                _notificationService.ShowInAppNotification(tip, NotificationType.Success);
            }
            else
            {
                _notificationService.ShowInAppNotification(
                    res.Message ?? Strings.Resources.LikeOperationFailed,
                    NotificationType.Warning
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"尝试点赞/取消点赞失败.");
            _notificationService.ShowInAppNotification(
                Strings.Resources.LikeOperationFailed,
                NotificationType.Error
            );
        }
    }

    [RelayCommand]
    private async Task ToggleFavoriteAsync()
    {
        try
        {
            FavoriteTarget? target = BuildFavoriteTarget(out object? metadata);
            if (target is null)
            {
                return;
            }

            bool targetState = !IsFavorited;
            bool success = await _favoriteService.SetFavoriteAsync(target, targetState, metadata);

            if (success)
            {
                IsFavorited = targetState;
                _metadata.FavoriteCount = Math.Max(
                    0,
                    _metadata.FavoriteCount + (targetState ? 1 : -1)
                );
                string tip = targetState
                    ? Strings.Resources.AddFavoriteSucceed
                    : Strings.Resources.CancelFavoriteSucceed;
                _notificationService.ShowInAppNotification(tip, NotificationType.Success);
            }
            else
            {
                _notificationService.ShowInAppNotification(
                    Strings.Resources.FavoriteFailed,
                    NotificationType.Warning
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"尝试收藏/取消收藏失败.");
            _notificationService.ShowInAppNotification(
                Strings.Resources.FavoriteFailed,
                NotificationType.Error
            );
        }
    }

    [RelayCommand]
    private async Task ToggleAuthorFollowAsync()
    {
        User? author = ResolveCurrentAuthor();
        if (author is null || string.IsNullOrWhiteSpace(author.Id))
        {
            return;
        }

        try
        {
            bool next = !_metadata.IsFollowingAuthor;
            PhoenixOperationResult res = await _followService.SetFollowAsync(
                author.Id,
                next,
                author
            );
            if (res.Succeeded)
            {
                _metadata.IsFollowingAuthor = next;
                _notificationService.ShowInAppNotification(
                    next ? Strings.Resources.FollowSucceed : Strings.Resources.Unfollowed,
                    NotificationType.Success
                );
            }
            else
            {
                _notificationService.ShowInAppNotification(
                    res.Message ?? Strings.Resources.OperationFailed,
                    NotificationType.Warning
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"关注作者操作失败.");
        }
    }

    [RelayCommand]
    private void OpenAuthorSpace()
    {
        User? author = ResolveCurrentAuthor();
        if (author is null || string.IsNullOrWhiteSpace(author.Id))
        {
            return;
        }

        _navigationService.NavigateToOver(typeof(UserSpacePage), author);
    }

    [RelayCommand]
    private async Task ShareAsync()
    {
        try
        {
            ShareTarget? target = BuildShareTarget();
            if (target is null)
            {
                DataPackage textPkg = new();
                textPkg.SetText(_metadata.Title);
                Clipboard.SetContent(textPkg);
                _notificationService.ShowInAppNotification(
                    Strings.Resources.Copied,
                    NotificationType.Success
                );
                return;
            }

            ShareLink shareInfo = await _shareService.CreateShareLinkAsync(target);
            string url = !string.IsNullOrEmpty(shareInfo.ShortUrl)
                ? shareInfo.ShortUrl
                : shareInfo.Url;

            DataPackage package = new();
            package.SetText(url);
            if (Uri.TryCreate(url, UriKind.Absolute, out Uri? shareUri))
            {
                package.SetWebLink(shareUri);
            }
            Clipboard.SetContent(package);
            _notificationService.ShowInAppNotification(
                Strings.Resources.Copied,
                NotificationType.Success
            );
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"分享链接失败.");
        }
    }

    private ShareTarget? BuildShareTarget()
    {
        if (_metadata.IsLocalMode)
        {
            return null;
        }

        switch (_metadata.CurrentMediaType)
        {
            case MediaType.Drama:
                if (string.IsNullOrWhiteSpace(_metadata.MediaId))
                {
                    return null;
                }

                return ShareTarget.FromDrama(
                    _metadata.MediaId,
                    videoId: _metadata.CurrentVideoId,
                    title: _metadata.MediaTitle,
                    description: _metadata.Description,
                    coverUrl: _metadata.CoverUri?.ToString()
                );

            case MediaType.VideoAlbum:
            {
                string videoId = !string.IsNullOrWhiteSpace(_metadata.CurrentVideoId)
                    ? _metadata.CurrentVideoId
                    : (_metadata.CurrentShortVideo?.Id ?? string.Empty);
                if (string.IsNullOrWhiteSpace(videoId))
                {
                    return null;
                }

                return ShareTarget.FromShortVideo(
                    videoId,
                    title: _metadata.CurrentShortVideo?.Title ?? _metadata.Title,
                    description: _metadata.CurrentShortVideo?.Description ?? _metadata.Description,
                    coverUrl: _metadata.CurrentShortVideo?.CoverUrl
                        ?? _metadata.CoverUri?.ToString(),
                    author: _metadata.AlbumAuthor?.Name ?? _metadata.CurrentShortVideo?.Author?.Name
                );
            }

            case MediaType.ShortVideo:
            {
                string videoId = !string.IsNullOrWhiteSpace(_metadata.CurrentVideoId)
                    ? _metadata.CurrentVideoId
                    : (_metadata.CurrentShortVideo?.Id ?? _metadata.MediaId);
                if (string.IsNullOrWhiteSpace(videoId))
                {
                    return null;
                }

                return ShareTarget.FromShortVideo(
                    videoId,
                    title: _metadata.CurrentShortVideo?.Title ?? _metadata.Title,
                    description: _metadata.CurrentShortVideo?.Description ?? _metadata.Description,
                    coverUrl: _metadata.CurrentShortVideo?.CoverUrl
                        ?? _metadata.CoverUri?.ToString(),
                    author: _metadata.CurrentShortVideo?.Author?.Name
                );
            }

            default:
                return null;
        }
    }

    [RelayCommand]
    public async Task AddToViewLaterAsync()
    {
        try
        {
            bool added;
            switch (_metadata.CurrentMediaType)
            {
                case MediaType.Drama:
                {
                    if (string.IsNullOrEmpty(_metadata.MediaId))
                    {
                        return;
                    }

                    Drama drama = _metadata.DramaDetails?.Drama
                        ?? new Drama
                        {
                            Id = _metadata.MediaId,
                            Title = _metadata.Title,
                            CoverUrl = _metadata.CoverUri?.AbsoluteUri ?? string.Empty,
                        };
                    added = await _viewLaterService.AddItemAsync(drama, ViewLaterType.Drama);
                    break;
                }

                case MediaType.VideoAlbum:
                {
                    if (string.IsNullOrEmpty(_metadata.MediaId))
                    {
                        return;
                    }

                    VideoAlbum album = _metadata.AlbumDetails?.Album
                        ?? new VideoAlbum
                        {
                            Id = _metadata.MediaId,
                            Title = _metadata.Title,
                            CoverUrl = _metadata.CoverUri?.AbsoluteUri ?? string.Empty,
                        };
                    added = await _viewLaterService.AddItemAsync(album, ViewLaterType.VideoAlbum);
                    break;
                }

                case MediaType.ShortVideo:
                {
                    if (_metadata.CurrentShortVideo is not { Id.Length: > 0 } sv)
                    {
                        return;
                    }

                    added = await _viewLaterService.AddItemAsync(sv, ViewLaterType.ShortVideo);
                    break;
                }

                default:
                    return;
            }

            _notificationService.ShowInAppNotification(
                added
                    ? Strings.Resources.AddViewLaterSucceed
                    : Strings.Resources.AlreadyInViewLater,
                added ? NotificationType.Success : NotificationType.Warning
            );
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"加入稍后再看失败");
            _notificationService.ShowInAppNotification(
                Strings.Resources.AddViewLaterFailed,
                NotificationType.Error
            );
        }
    }

    private User? ResolveCurrentAuthor() =>
        _metadata.CurrentShortVideo?.Author is { Id.Length: > 0 }
            ? _metadata.CurrentShortVideo.Author
            : _metadata.AlbumAuthor;

    private FavoriteTarget? BuildFavoriteTarget(out object? metadata)
    {
        switch (_metadata.CurrentMediaType)
        {
            case MediaType.Drama:
                string dramaVid = _metadata.CurrentVideoId;
                if (string.IsNullOrEmpty(_metadata.MediaId) || string.IsNullOrEmpty(dramaVid))
                {
                    metadata = null;
                    return null;
                }
                metadata = _metadata.DramaDetails?.Drama;
                return FavoriteTarget.FromDrama(_metadata.MediaId, dramaVid);

            case MediaType.VideoAlbum:
                if (string.IsNullOrEmpty(_metadata.MediaId))
                {
                    metadata = null;
                    return null;
                }
                metadata = _metadata.AlbumDetails?.Album;
                return FavoriteTarget.FromVideoAlbum(_metadata.MediaId);

            case MediaType.ShortVideo:
                string shortVid = !string.IsNullOrEmpty(_metadata.CurrentVideoId)
                    ? _metadata.CurrentVideoId
                    : _metadata.MediaId;
                if (string.IsNullOrEmpty(shortVid))
                {
                    metadata = null;
                    return null;
                }
                metadata = _metadata.CurrentShortVideo;
                return FavoriteTarget.FromShortVideo(shortVid);

            default:
                metadata = null;
                return null;
        }
    }

    private void OnLikeChanged(object? sender, EventArgs e)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (
                string.IsNullOrEmpty(_metadata.MediaId)
                || string.IsNullOrEmpty(_metadata.CurrentVideoId)
            )
            {
                return;
            }

            IsLiked =
                _metadata.CurrentMediaType == MediaType.Drama
                    ? _likeService.IsLiked(_metadata.MediaId, _metadata.CurrentVideoId)
                    : _likeService.IsLiked(_metadata.CurrentVideoId, LikeType.ShortVideo);
        });
    }

    private void OnFavoriteChanged(object? sender, EventArgs e)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (string.IsNullOrEmpty(_metadata.MediaId))
            {
                return;
            }

            PhoenixContentType favType = GetFavoriteContentType();
            string favId =
                _metadata.CurrentMediaType == MediaType.ShortVideo
                    ? _metadata.CurrentVideoId
                    : _metadata.MediaId;
            if (!string.IsNullOrEmpty(favId))
            {
                IsFavorited = _favoriteService.IsFavorited(favId, favType);
            }
        });
    }

    public void SyncRelatedDramaReservationState()
    {
        Drama? drama = _metadata.RelatedDrama;
        IsRelatedDramaReserved =
            drama is not null
            && !string.IsNullOrEmpty(drama.Id)
            && _reservationService.IsReserved(drama.Id);
    }

    [RelayCommand]
    private void PlayRelatedDrama()
    {
        Drama? drama = _metadata.RelatedDrama;
        if (drama is null || string.IsNullOrEmpty(drama.Id))
        {
            return;
        }

        _navigationService.NavigateToOver(typeof(VideoPlayerPage), PlayableMedia.FromDrama(drama));
    }

    [RelayCommand]
    private async Task ToggleRelatedDramaReservationAsync()
    {
        Drama? drama = _metadata.RelatedDrama;
        if (IsRelatedDramaReserving || drama is null || string.IsNullOrEmpty(drama.Id))
        {
            return;
        }

        IsRelatedDramaReserving = true;
        try
        {
            bool targetActive = !IsRelatedDramaReserved;
            bool success = await _reservationService.SetReservationAsync(
                drama.Id,
                targetActive,
                title: drama.Title,
                coverUri: _metadata.RelatedDramaCoverUri,
                trailerVideoIds: drama.TrailerVideoIds
            );

            if (success)
            {
                IsRelatedDramaReserved = targetActive;
                string msg = targetActive
                    ? Strings.Resources.ReserveSucceed
                    : Strings.Resources.CancelReserveSucceed;
                _notificationService.ShowInAppNotification(msg, NotificationType.Success);
            }
            else
            {
                _notificationService.ShowInAppNotification(
                    Strings.Resources.ReserveFailed,
                    NotificationType.Error
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"预约关联短剧失败: dramaId={drama.Id}");
            _notificationService.ShowInAppNotification(
                Strings.Resources.ReserveFailed,
                NotificationType.Error
            );
        }
        finally
        {
            IsRelatedDramaReserving = false;
        }
    }

    private void OnReservationServiceChanged(object? sender, EventArgs e)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (!_disposed)
            {
                SyncRelatedDramaReservationState();
            }
        });
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _favoriteService.FavoriteChanged -= OnFavoriteChanged;
        _likeService.LikeChanged -= OnLikeChanged;
        _reservationService.ReservationChanged -= OnReservationServiceChanged;
    }
}
