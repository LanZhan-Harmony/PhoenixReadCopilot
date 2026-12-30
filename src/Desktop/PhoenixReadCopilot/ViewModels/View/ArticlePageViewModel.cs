using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Core.Models.Statistics;
using PhoenixReadCopilot.Pages;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Components;
using PhoenixReadCopilot.ViewModels.Items;
using PhoenixReadCopilot.Windows;
using Windows.ApplicationModel.DataTransfer;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 红果圈图文详情视图模型（支持图文浏览历史、点赞、收藏、关注与评论回复）.
/// </summary>
internal sealed partial class ArticlePageViewModel(
    IContentService contentService,
    IFollowService followService,
    ILikeService likeService,
    IFavoriteService favoriteService,
    IHistoryService historyService,
    IPostDownloadService postDownloadService,
    IShareService shareService,
    IReservationService reservationService,
    IAuthenticationService authService,
    IStatisticsService statisticsService,
    INavigationService navigationService,
    IWindowService windowService,
    ILogger<ArticlePageViewModel> logger,
    INotificationService notificationService,
    CommentMainViewModel commentMainViewModel
) : ViewModelBase
{
    private readonly IContentService _contentService = contentService;
    private readonly IFollowService _followService = followService;
    private readonly ILikeService _likeService = likeService;
    private readonly IFavoriteService _favoriteService = favoriteService;
    private readonly IHistoryService _historyService = historyService;
    private readonly IPostDownloadService _postDownloadService = postDownloadService;
    private readonly IShareService _shareService = shareService;
    private readonly IReservationService _reservationService = reservationService;
    private readonly IAuthenticationService _authService = authService;
    private readonly IStatisticsService _statisticsService = statisticsService;
    private readonly INavigationService _navigationService = navigationService;
    private readonly IWindowService _windowService = windowService;
    private readonly ILogger<ArticlePageViewModel> _logger = logger;
    private readonly INotificationService _notificationService = notificationService;
    private readonly DispatcherQueue? _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

    private bool _isReservationSubscribed;
    private string _postId = string.Empty;
    private LocalLibraryEntry? _localEntry;
    private long _postEnteredTickMs;
    private bool _postReadCounted;

    [ObservableProperty]
    public partial CommentMainViewModel CommentMainViewModel { get; set; } = commentMainViewModel;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial Post? Post { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<CircleImage> Images { get; set; } = [];

    [ObservableProperty]
    public partial int SelectedImageIndex { get; set; }

    /// <summary>
    /// PipsPager 安全页数（至少为 1，避免 NumberOfPages 为 0 时 WinUI 抛出 ArgumentOutOfRangeException）.
    /// </summary>
    public int PipsPageCount => Math.Max(1, Images.Count);

    /// <summary>
    /// 是否显示底部多图轮播页码指示器（图片大于 1 张时显示）.
    /// </summary>
    public bool ShowPipsPager => Images.Count > 1;

    partial void OnSelectedImageIndexChanged(int value)
    {
        int maxIndex = Math.Max(0, Images.Count - 1);
        if (value < 0)
        {
            SelectedImageIndex = 0;
        }
        else if (value > maxIndex)
        {
            SelectedImageIndex = maxIndex;
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAnySpecialWindowMode))]
    public partial bool IsFullScreen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAnySpecialWindowMode))]
    public partial bool IsFullWindow { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAnySpecialWindowMode))]
    public partial bool IsCompactOverlay { get; set; }

    [ObservableProperty]
    public partial bool IsSeparateWindow { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTitleRow))]
    public partial bool IsIncognito { get; set; }

    /// <summary>
    /// 是否处于任意独占窗口模式（全屏 / 全窗口 / 小窗）.
    /// </summary>
    public bool IsAnySpecialWindowMode => IsFullScreen || IsFullWindow || IsCompactOverlay;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayTitle))]
    [NotifyPropertyChangedFor(nameof(ShowTitleRow))]
    public partial string Title { get; set; } = string.Empty;

    /// <summary>
    /// 是否显示标题行（存在标题或处于无痕查看模式时显示）.
    /// </summary>
    public bool ShowTitleRow => !string.IsNullOrEmpty(Title) || IsIncognito;

    [ObservableProperty]
    public partial string Content { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayTitle))]
    public partial string AuthorName { get; set; } = string.Empty;

    /// <summary>
    /// 窗口标题展示文本（优先图文标题，其次作者名，最后应用名）.
    /// </summary>
    public string DisplayTitle =>
        !string.IsNullOrWhiteSpace(Title)
            ? Title
            : (!string.IsNullOrWhiteSpace(AuthorName) ? AuthorName : Resources.AppName);

    [ObservableProperty]
    public partial string AuthorAvatarUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AuthorId { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FollowText))]
    public partial bool IsFollowed { get; set; }

    public string FollowText => IsFollowed ? Resources.Following : Resources.Follow;

    [ObservableProperty]
    public partial bool IsLiked { get; set; }

    [ObservableProperty]
    public partial long LikeCount { get; set; }

    [ObservableProperty]
    public partial bool IsFavorited { get; set; }

    [ObservableProperty]
    public partial long FavoriteCount { get; set; }

    [ObservableProperty]
    public partial long CommentCount { get; set; }

    [ObservableProperty]
    public partial string PublishTime { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ObservableCollection<ArticleRelatedDramaItemViewModel> RelatedDramas { get; set; } =
    [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOnlineMode))]
    [NotifyPropertyChangedFor(nameof(CanSwitchToOnlineReading))]
    [NotifyCanExecuteChangedFor(nameof(SwitchToOnlineReadingCommand))]
    public partial bool IsLocalMode { get; set; }

    public bool IsOnlineMode => !IsLocalMode;

    public bool CanSwitchToOnlineReading => IsLocalMode && !string.IsNullOrWhiteSpace(_postId);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DownloadButtonText))]
    public partial bool IsDownloaded { get; set; }

    public string DownloadButtonText => IsDownloaded ? Resources.Downloaded : Resources.Download;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DownloadPostCommand))]
    public partial bool IsDownloading { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SwitchToOnlineReadingCommand))]
    public partial bool IsCheckingOnlineReading { get; set; }

    public async Task InitializeAsync(object parameter)
    {
        await CommitPostReadSessionAsync();
        SubscribeReservationChanged();

        int preferredImageIndex = 0;
        if (parameter is ArticleNavigationArgs navArgs)
        {
            preferredImageIndex = navArgs.InitialImageIndex;
            IsIncognito = navArgs.IsIncognito;
            if (navArgs.LocalEntry is not null)
            {
                InitializeLocalPost(navArgs.LocalEntry, preferredImageIndex);
                return;
            }
        }
        else if (parameter is LocalLibraryEntry localEntry)
        {
            IsIncognito = false;
            InitializeLocalPost(localEntry);
            return;
        }
        else
        {
            IsIncognito = false;
        }

        _localEntry = null;
        IsLocalMode = false;
        IsDownloaded = false;

        Post? initialPost = parameter switch
        {
            ArticleNavigationArgs args => args.Post,
            Post p => p,
            CircleItem { Value: Post cp } => cp,
            UserWork { Value: Post up } => up,
            HistoryItem<Post> hp => hp.Target,
            _ => null,
        };

        string postId = parameter switch
        {
            ArticleNavigationArgs args when !string.IsNullOrEmpty(args.PostId) => args.PostId,
            _ => initialPost?.Id ?? (parameter as string ?? string.Empty),
        };
        if (initialPost is not null)
        {
            ApplyPost(initialPost, preferredImageIndex);
        }

        if (string.IsNullOrEmpty(postId))
        {
            return;
        }

        _postId = postId;
        _postEnteredTickMs = Environment.TickCount64;
        _postReadCounted = false;
        OnPropertyChanged(nameof(CanSwitchToOnlineReading));
        CommentMainViewModel.Initialize(CommentTarget.FromPost(postId));
        _ = CommentMainViewModel.TryFirstLoadAsync();

        IsLoading = true;
        try
        {
            Post detailedPost = await _contentService.GetPostDetailsAsync(postId);
            ApplyPost(detailedPost, initialPost is not null ? null : preferredImageIndex);
            _likeService.SyncLikedState(postId, LikeType.Post, detailedPost.IsLiked);
            _favoriteService.SyncFavoritedState(
                postId,
                PhoenixContentType.Post,
                detailedPost.IsFavorited,
                detailedPost
            );
            if (!IsIncognito)
            {
                _ = _historyService.ReportPostHistoryAsync(postId, detailedPost);
                RecordPostReadStart(detailedPost);
            }
            _ = RefreshDownloadedStateAsync(postId);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"获取图文详情失败: {postId}");
            if (initialPost is not null && !IsIncognito)
            {
                _ = _historyService.ReportPostHistoryAsync(postId, initialPost);
                RecordPostReadStart(initialPost);
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void InitializeLocalPost(LocalLibraryEntry localEntry, int initialImageIndex = 0)
    {
        _localEntry = localEntry;
        _postId = localEntry.Metadata.MediaId;
        _postEnteredTickMs = Environment.TickCount64;
        _postReadCounted = false;
        IsLocalMode = true;
        IsDownloaded = true;
        IsLoading = false;
        OnPropertyChanged(nameof(CanSwitchToOnlineReading));
        SwitchToOnlineReadingCommand.NotifyCanExecuteChanged();

        List<CircleImage> localImages =
        [
            .. localEntry.AvailableEpisodes.Select(ep => new CircleImage
            {
                Url = Path.Combine(localEntry.FolderPath, ep.FileName),
            }),
        ];

        Post localPost = new()
        {
            Id = localEntry.Metadata.MediaId,
            Title = localEntry.Metadata.Title,
            PureText = localEntry.Metadata.Description,
            Author = new User { Name = localEntry.Metadata.Author },
            Images = localImages,
        };

        ApplyPost(localPost, initialImageIndex);
        CommentMainViewModel.Clear();
        if (!string.IsNullOrEmpty(_postId) && !IsIncognito)
        {
            _ = _historyService.ReportPostHistoryAsync(_postId, localPost, reportOnline: false);
            RecordPostReadStart(localPost);
        }
    }

    /// <summary>
    /// 离开图文页面时结算图文停留阅读时长并退出特殊窗口模式.
    /// </summary>
    public Task CleanAsync()
    {
        ExitCurrentWindowMode();
        UnsubscribeReservationChanged();
        return CommitPostReadSessionAsync();
    }

    private void SubscribeReservationChanged()
    {
        if (_isReservationSubscribed)
        {
            return;
        }

        _reservationService.ReservationChanged += OnReservationServiceChanged;
        _isReservationSubscribed = true;
    }

    private void UnsubscribeReservationChanged()
    {
        if (!_isReservationSubscribed)
        {
            return;
        }

        _reservationService.ReservationChanged -= OnReservationServiceChanged;
        _isReservationSubscribed = false;
    }

    private void OnReservationServiceChanged(object? sender, EventArgs e)
    {
        if (_dispatcherQueue is { } queue)
        {
            queue.TryEnqueue(SyncRelatedDramaReservationStates);
        }
        else
        {
            SyncRelatedDramaReservationStates();
        }
    }

    private void SyncRelatedDramaReservationStates()
    {
        foreach (ArticleRelatedDramaItemViewModel item in RelatedDramas)
        {
            if (item.CanReserve && !string.IsNullOrEmpty(item.Drama.Id))
            {
                item.IsReserved = _reservationService.IsReserved(item.Drama.Id);
            }
        }
    }

    private void RecordPostReadStart(Post post)
    {
        if (IsIncognito || string.IsNullOrWhiteSpace(post.Id) || _postReadCounted)
        {
            return;
        }

        _postReadCounted = true;
        _ = _statisticsService.RecordPostReadAsync(
            post.Id,
            readSeconds: 0,
            countAsRead: true,
            BuildPostMediaInfo(post, IsLocalMode)
        );
    }

    private async Task CommitPostReadSessionAsync()
    {
        string postId = _postId;
        long enteredTick = _postEnteredTickMs;
        if (IsIncognito || string.IsNullOrWhiteSpace(postId) || enteredTick <= 0)
        {
            return;
        }

        _postEnteredTickMs = 0;
        long elapsedSeconds = (Environment.TickCount64 - enteredTick) / 1000L;
        if (elapsedSeconds < 2)
        {
            return;
        }

        Post? post = Post;
        await _statisticsService.RecordPostReadAsync(
            postId,
            readSeconds: elapsedSeconds,
            countAsRead: !_postReadCounted,
            post is not null ? BuildPostMediaInfo(post, IsLocalMode) : null
        );
        _postReadCounted = true;
    }

    private static StatisticsMediaInfo BuildPostMediaInfo(Post post, bool isLocalMode) =>
        new()
        {
            Key = StatisticsMediaInfo.BuildKey(MediaType.Post, post.Id),
            MediaType = MediaType.Post,
            MediaId = post.Id,
            Title = !string.IsNullOrWhiteSpace(post.Title)
                ? post.Title
                : (
                    !string.IsNullOrWhiteSpace(post.PureText)
                        ? post.PureText[..Math.Min(40, post.PureText.Length)]
                        : string.Empty
                ),
            CoverUrl = isLocalMode
                ? (post.Images.FirstOrDefault()?.Url ?? string.Empty)
                : string.Empty,
            AuthorId = post.Author.Id,
            AuthorName = post.Author.Name,
        };

    private async Task RefreshDownloadedStateAsync(string postId)
    {
        try
        {
            IReadOnlyList<LocalLibraryEntry> downloaded =
                await _postDownloadService.GetDownloadedPostsAsync();
            if (_postId == postId)
            {
                IsDownloaded = downloaded.Any(e =>
                    string.Equals(e.Metadata.MediaId, postId, StringComparison.Ordinal)
                );
            }
        }
        catch { }
    }

    private void ApplyPost(Post post, int? preferredImageIndex = null)
    {
        int targetIndex = preferredImageIndex ?? SelectedImageIndex;
        Post = post;
        Title = post.Title;
        Content = post.PureText;
        AuthorName = post.Author.Name;
        AuthorAvatarUrl = post.Author.AvatarUrl;
        AuthorId = post.Author.Id;
        LikeCount = post.LikeCount;
        FavoriteCount = post.FavoriteCount;
        CommentCount = post.CommentCount;
        CommentMainViewModel.SetCommentCount(post.CommentCount);
        IsLiked = post.IsLiked || _likeService.IsLiked(post.Id, LikeType.Post);
        IsFavorited =
            post.IsFavorited || _favoriteService.IsFavorited(post.Id, PhoenixContentType.Post);
        IsFollowed =
            !string.IsNullOrEmpty(post.Author.Id) && _followService.IsFollowing(post.Author.Id);

        if (post.CreatedAtUnixSeconds > 0)
        {
            DateTimeOffset time = DateTimeOffset
                .FromUnixTimeSeconds(post.CreatedAtUnixSeconds)
                .ToLocalTime();
            PublishTime = time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }
        else
        {
            PublishTime = string.Empty;
        }

        Images.Clear();
        foreach (CircleImage img in post.Images)
        {
            Images.Add(img);
        }

        SelectedImageIndex = Math.Clamp(targetIndex, 0, Math.Max(0, Images.Count - 1));
        OnPropertyChanged(nameof(PipsPageCount));
        OnPropertyChanged(nameof(ShowPipsPager));

        RelatedDramas.Clear();
        foreach (Drama drama in post.RelatedDramas)
        {
            bool isReserved =
                !string.IsNullOrEmpty(drama.Id) && _reservationService.IsReserved(drama.Id);
            RelatedDramas.Add(new ArticleRelatedDramaItemViewModel(drama, isReserved));
        }
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (string.IsNullOrWhiteSpace(_postId))
        {
            return;
        }

        ArticleNavigationArgs args = new(
            _postId,
            DisplayTitle,
            IsLocalMode ? null : Post,
            SelectedImageIndex,
            IsLocalMode ? _localEntry : null,
            IsIncognito
        );
        StandaloneWindow.OpenArticle(args);
    }

    [RelayCommand]
    private void ToggleFullScreen()
    {
        if (IsFullScreen)
        {
            ExitCurrentWindowMode();
        }
        else
        {
            if (IsFullWindow)
            {
                _windowService.ExitOverlap();
                IsFullWindow = false;
            }

            if (IsCompactOverlay)
            {
                _windowService.ExitCompactOverlay();
                IsCompactOverlay = false;
            }

            IsFullScreen = true;
            _windowService.EnterFullScreen();
        }
    }

    [RelayCommand]
    private void ToggleFullWindow()
    {
        if (IsFullWindow)
        {
            ExitCurrentWindowMode();
        }
        else
        {
            if (IsFullScreen)
            {
                _windowService.ExitFullScreen();
                IsFullScreen = false;
            }

            if (IsCompactOverlay)
            {
                _windowService.ExitCompactOverlay();
                IsCompactOverlay = false;
            }

            IsFullWindow = true;
            _windowService.EnterOverlap();
        }
    }

    [RelayCommand]
    private void ToggleCompactOverlay()
    {
        if (IsCompactOverlay)
        {
            ExitCurrentWindowMode();
        }
        else
        {
            if (IsFullScreen)
            {
                _windowService.ExitFullScreen();
                IsFullScreen = false;
            }

            if (IsFullWindow)
            {
                _windowService.ExitOverlap();
                IsFullWindow = false;
            }

            IsCompactOverlay = true;
            _windowService.EnterCompactOverlay();
        }
    }

    /// <summary>
    /// 退出当前独占窗口模式（全屏 / 全窗口 / 小窗）.
    /// </summary>
    public void ExitCurrentWindowMode()
    {
        if (IsFullScreen)
        {
            IsFullScreen = false;
            _windowService.ExitFullScreen();
        }
        else if (IsFullWindow)
        {
            IsFullWindow = false;
            _windowService.ExitOverlap();
        }
        else if (IsCompactOverlay)
        {
            IsCompactOverlay = false;
            _windowService.ExitCompactOverlay();
        }
    }

    [RelayCommand]
    private async Task ToggleLikeAsync()
    {
        if (string.IsNullOrEmpty(_postId))
        {
            return;
        }

        bool next = !IsLiked;
        try
        {
            PhoenixOperationResult res = await _likeService.SetLikeAsync(
                _postId,
                next,
                LikeType.Post,
                Post
            );
            if (res.Succeeded)
            {
                IsLiked = next;
                LikeCount = Math.Max(0, LikeCount + (next ? 1 : -1));
                _notificationService.ShowInAppNotification(
                    next ? Resources.LikeSucceed : Resources.UnlikeSucceed,
                    NotificationType.Success
                );
            }
            else
            {
                _notificationService.ShowInAppNotification(
                    res.Message ?? Resources.LikeFailed,
                    NotificationType.Warning
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"点赞图文帖子失败: {_postId}");
            _notificationService.ShowInAppNotification(
                Resources.LikeFailed,
                NotificationType.Error
            );
        }
    }

    [RelayCommand]
    private async Task ToggleFavoriteAsync()
    {
        if (string.IsNullOrEmpty(_postId))
        {
            return;
        }

        bool next = !IsFavorited;
        try
        {
            bool success = await _favoriteService.SetFavoriteAsync(
                FavoriteTarget.FromPost(_postId),
                next,
                Post
            );
            if (success)
            {
                IsFavorited = next;
                FavoriteCount = Math.Max(0, FavoriteCount + (next ? 1 : -1));
                _notificationService.ShowInAppNotification(
                    next ? Resources.AddFavoriteSucceed : Resources.CancelFavoriteSucceed,
                    NotificationType.Success
                );
            }
            else
            {
                _notificationService.ShowInAppNotification(
                    Resources.FavoriteFailed,
                    NotificationType.Warning
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"收藏图文帖子失败: {_postId}");
            _notificationService.ShowInAppNotification(
                Resources.FavoriteFailed,
                NotificationType.Error
            );
        }
    }

    [RelayCommand]
    private void OpenAuthorSpace()
    {
        if (Post?.Author is { Id.Length: > 0 } author)
        {
            NavigateFromArticle(typeof(UserSpacePage), author);
        }
        else if (!string.IsNullOrEmpty(AuthorId))
        {
            NavigateFromArticle(typeof(UserSpacePage), AuthorId);
        }
    }

    [RelayCommand]
    private async Task ToggleFollowAsync()
    {
        if (string.IsNullOrEmpty(AuthorId))
        {
            return;
        }

        try
        {
            bool next = !IsFollowed;
            User? user = Post?.Author;
            PhoenixOperationResult res = await _followService.SetFollowAsync(AuthorId, next, user);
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
            _logger.ZLogError(ex, $"关注操作异常");
            _notificationService.ShowInAppNotification(
                Resources.FailedToFollowUser,
                NotificationType.Error
            );
        }
    }

    private bool CanDownloadPost() => !IsDownloading && !string.IsNullOrEmpty(_postId);

    [RelayCommand]
    private async Task ShareAsync()
    {
        if (!IsOnlineMode || string.IsNullOrWhiteSpace(_postId))
        {
            return;
        }

        try
        {
            string? title = !string.IsNullOrWhiteSpace(Title) ? Title : Content;
            string? coverUrl = Images.FirstOrDefault()?.Url;
            ShareTarget target = ShareTarget.FromPost(_postId, title: title, coverUrl: coverUrl);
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
            _notificationService.ShowInAppNotification(Resources.Copied, NotificationType.Success);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"分享图文失败: {_postId}");
        }
    }

    [RelayCommand(CanExecute = nameof(CanDownloadPost))]
    private async Task DownloadPostAsync()
    {
        if (IsDownloading || string.IsNullOrEmpty(_postId))
        {
            return;
        }

        Post target = Post
            ?? new Post
            {
                Id = _postId,
                Title = Title,
                PureText = Content,
                Author = new User { Id = AuthorId, Name = AuthorName },
                Images = [.. Images],
            };

        IsDownloading = true;
        try
        {
            string? dir = await _postDownloadService.DownloadPostAsync(target);
            if (!string.IsNullOrEmpty(dir))
            {
                IsDownloaded = true;
            }
        }
        finally
        {
            IsDownloading = false;
        }
    }

    private bool CanExecuteSwitchToOnlineReading() =>
        !IsCheckingOnlineReading && CanSwitchToOnlineReading;

    [RelayCommand(CanExecute = nameof(CanExecuteSwitchToOnlineReading))]
    private async Task SwitchToOnlineReadingAsync()
    {
        if (!IsLocalMode || string.IsNullOrWhiteSpace(_postId) || IsCheckingOnlineReading)
        {
            return;
        }

        IsCheckingOnlineReading = true;
        try
        {
            Post onlinePost = await _contentService.GetPostDetailsAsync(_postId);
            if (string.IsNullOrEmpty(onlinePost.Id))
            {
                _notificationService.ShowInAppNotification(
                    Resources.OnlineReadingUnavailable,
                    NotificationType.Warning
                );
                return;
            }

            await InitializeAsync(
                ArticleNavigationArgs.FromPost(
                    onlinePost,
                    SelectedImageIndex,
                    isIncognito: IsIncognito
                )
            );
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"切换图文在线阅读失败: {_postId}");
            _notificationService.ShowInAppNotification(
                Resources.OnlineReadingUnavailable,
                NotificationType.Warning
            );
        }
        finally
        {
            IsCheckingOnlineReading = false;
        }
    }

    [RelayCommand]
    private async Task ToggleDramaReservationAsync(ArticleRelatedDramaItemViewModel? item)
    {
        if (
            item is null
            || item.IsReserving
            || !item.CanReserve
            || string.IsNullOrEmpty(item.Drama.Id)
        )
        {
            return;
        }

        item.IsReserving = true;
        try
        {
            bool targetActive = !item.IsReserved;
            bool success = await _reservationService.SetReservationAsync(
                item.Drama.Id,
                targetActive,
                title: item.Title,
                coverUri: item.CoverUri,
                trailerVideoIds: item.Drama.TrailerVideoIds
            );

            if (success)
            {
                item.IsReserved = targetActive;
                string msg = targetActive
                    ? Resources.ReserveSucceed
                    : Resources.CancelReserveSucceed;
                _notificationService.ShowInAppNotification(msg, NotificationType.Success);
            }
            else
            {
                _notificationService.ShowInAppNotification(
                    Resources.ReserveFailed,
                    NotificationType.Error
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"预约关联短剧失败: dramaId={item.Drama.Id}");
            _notificationService.ShowInAppNotification(
                Resources.ReserveFailed,
                NotificationType.Error
            );
        }
        finally
        {
            item.IsReserving = false;
        }
    }

    [RelayCommand]
    private void PlayDrama(ArticleRelatedDramaItemViewModel? item)
    {
        if (item is not null && !string.IsNullOrEmpty(item.Drama.Id))
        {
            NavigateFromArticle(
                typeof(VideoPlayerPage),
                PlayableMedia.FromDrama(item.Drama) with
                {
                    IsIncognito = IsIncognito,
                }
            );
        }
    }

    private void NavigateFromArticle(Type pageType, object parameter)
    {
        if (IsSeparateWindow)
        {
            _windowService.ActivateMainWindow();
        }
        else
        {
            ExitCurrentWindowMode();
        }

        _navigationService.NavigateToOver(pageType, parameter);
    }
}
