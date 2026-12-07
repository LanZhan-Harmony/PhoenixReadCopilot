using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Humanizer;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Contracts.ViewModels;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.Appearance;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.ViewModels.Items;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.Components;

/// <summary>
/// 剧评列表项视图模型.
/// </summary>
internal sealed partial class DramaReviewItemViewModel : ViewModelBase
{
    private readonly ICommentService _commentService;
    private readonly IAuthenticationService _authService;
    private readonly INotificationService _notificationService;
    private readonly ILogger _logger;
    private readonly string _dramaId;
    private readonly Action<DramaReviewItemViewModel>? _showMoreAction;

    /// <summary>
    /// 评论数据实体.
    /// </summary>
    public Comment Data { get; }

    public DramaReviewItemViewModel(
        DramaReview review,
        string dramaId,
        ICommentService commentService,
        IAuthenticationService authService,
        INotificationService notificationService,
        ILogger logger,
        Action<DramaReviewItemViewModel>? showMoreAction = null
    )
        : this(
            new Comment
            {
                Id = review.Id,
                Text = review.Text,
                Author = review.Author,
                CreatedAtUnixSeconds = review.CreatedAtUnixSeconds,
                LikeCount = review.LikeCount,
                ReplyCount = review.ReplyCount,
                Images = review.Images,
            },
            dramaId,
            commentService,
            authService,
            notificationService,
            logger,
            showMoreAction
        ) { }

    public DramaReviewItemViewModel(
        Comment comment,
        string dramaId,
        ICommentService commentService,
        IAuthenticationService authService,
        INotificationService notificationService,
        ILogger logger,
        Action<DramaReviewItemViewModel>? showMoreAction = null
    )
    {
        Data = comment;
        _dramaId = dramaId;
        _commentService = commentService;
        _authService = authService;
        _notificationService = notificationService;
        _logger = logger;
        _showMoreAction = showMoreAction;

        Id = comment.Id;
        Text = comment.Text;
        UserName = comment.Author?.Name ?? Strings.Resources.AnonymousViewer;
        if (
            !string.IsNullOrEmpty(comment.Author?.AvatarUrl)
            && Uri.TryCreate(comment.Author.AvatarUrl, UriKind.Absolute, out Uri? avatarUri)
        )
        {
            AvatarUri = avatarUri;
        }

        LikeCount = comment.LikeCount;
        ReplyCount = comment.ReplyCount;

        if (comment.CreatedAtUnixSeconds > 0)
        {
            DateTimeOffset time = DateTimeOffset
                .FromUnixTimeSeconds(comment.CreatedAtUnixSeconds)
                .ToLocalTime();
            RelativeTime = time.Humanize();
            ActualTime = time.ToString("yyyy-MM-dd HH:mm:ss");
        }
        else
        {
            RelativeTime = Strings.Resources.JustNow;
            ActualTime = string.Empty;
        }

        List<Uri>? pictures =
            comment.Images?.Count > 0
                ?
                [
                    .. comment
                        .Images.Select(img =>
                            !string.IsNullOrEmpty(img.Url)
                            && Uri.TryCreate(img.Url, UriKind.Absolute, out Uri? uri)
                                ? uri
                                : null
                        )
                        .OfType<Uri>(),
                ]
                : null;
        Content = new EmoteText(comment.Text, pictures);
    }

    public string Id { get; }
    public string Text { get; }
    public EmoteText Content { get; }
    public string UserName { get; }
    public Uri? AvatarUri { get; }
    public string RelativeTime { get; }
    public string ActualTime { get; }
    public long ReplyCount { get; }

    [ObservableProperty]
    public partial bool IsLiked { get; set; }

    [ObservableProperty]
    public partial long LikeCount { get; set; }

    [RelayCommand]
    private async Task ToggleLikeAsync()
    {
        if (!_authService.IsAuthenticated)
        {
            _notificationService.ShowInAppNotification(
                Strings.Resources.LoginRequiredBeforeLike,
                NotificationType.Warning
            );
            return;
        }

        try
        {
            bool next = !IsLiked;
            PhoenixOperationResult res = await _commentService.SetCommentLikeAsync(
                CommentTarget.FromDramaReview(_dramaId),
                Id,
                next
            );
            if (res.Succeeded)
            {
                IsLiked = next;
                LikeCount += next ? 1 : -1;
            }
            else
            {
                _notificationService.ShowInAppNotification(
                    res.Message ?? Strings.Resources.LikeFailed,
                    NotificationType.Error
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"点赞剧评失败.");
        }
    }

    [RelayCommand]
    private void ShowMore() => _showMoreAction?.Invoke(this);
}

/// <summary>
/// 剧评区块视图模型 (整部剧只有一份).
/// </summary>
internal sealed partial class DramaReviewSectionDetailViewModel(
    ICommentService commentService,
    IAuthenticationService authService,
    INotificationService notificationService,
    DispatcherQueue dispatcherQueue,
    ILogger<DramaReviewSectionDetailViewModel> logger
) : ViewModelBase, IPlayerSectionDetailViewModel
{
    private readonly ICommentService _commentService = commentService;
    private readonly IAuthenticationService _authService = authService;
    private readonly INotificationService _notificationService = notificationService;
    private readonly DispatcherQueue _dispatcherQueue = dispatcherQueue;
    private readonly ILogger<DramaReviewSectionDetailViewModel> _logger = logger;

    private string _cursor = string.Empty;
    private bool _hasMore = true;

    /// <inheritdoc/>
    public string Title => Strings.Resources.UserReviews;

    [ObservableProperty]
    public partial string DramaId { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DramaScore { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ScoreCountText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double Rating { get; set; } = 5.0;

    [ObservableProperty]
    public partial bool IsLoggedIn { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool IsSending { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    [ObservableProperty]
    public partial long TotalCount { get; set; }

    [ObservableProperty]
    public partial List<CommentSortOrder> Sorts { get; set; } =
    [CommentSortOrder.Hot, CommentSortOrder.Latest];

    [ObservableProperty]
    public partial CommentSortOrder SortType { get; set; } = CommentSortOrder.Hot;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedItem))]
    public partial CommentReplyViewModel? SelectedItem { get; set; }

    /// <summary>
    /// 是否处于二级回复视图.
    /// </summary>
    public bool HasSelectedItem => SelectedItem is not null;

    /// <summary>
    /// 是否有更多剧评可加载.
    /// </summary>
    public bool HasMore => _hasMore;

    /// <summary>
    /// 列表已更新事件.
    /// </summary>
    public event EventHandler? ListUpdated;

    /// <summary>
    /// 初始化事件.
    /// </summary>
    public event EventHandler? Initialized;

    public ObservableCollection<DramaReviewItemViewModel> Reviews { get; } = [];

    public bool CanSendReview => IsLoggedIn && !IsSending;

    public string ReviewPlaceholderText =>
        IsLoggedIn
            ? Strings.Resources.DramaReviewPlaceholder
            : Strings.Resources.LoginRequiredToReview;

    /// <summary>
    /// 初始化剧评组件.
    /// </summary>
    public void Initialize(string dramaId)
    {
        DramaId = dramaId;
        UpdateLoginState();
        Clear();
        Initialized?.Invoke(this, EventArgs.Empty);
    }

    public void UpdateLoginState()
    {
        IsLoggedIn = _authService.IsAuthenticated;
        OnPropertyChanged(nameof(CanSendReview));
        OnPropertyChanged(nameof(ReviewPlaceholderText));
    }

    public async Task TryFirstLoadAsync()
    {
        if (Reviews.Count > 0 || string.IsNullOrEmpty(DramaId))
        {
            return;
        }

        await LoadItemsAsync();
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        Clear();
        await LoadItemsAsync();
    }

    public async Task ChangeSortTypeAsync(CommentSortOrder type)
    {
        SortType = type;
        await RefreshAsync();
    }

    public async Task LoadMoreAsync()
    {
        if (!_hasMore || IsLoading)
        {
            return;
        }

        await LoadItemsAsync();
    }

    [RelayCommand]
    public async Task SendReviewAsync(string content)
    {
        if (string.IsNullOrWhiteSpace(content) || IsSending || string.IsNullOrEmpty(DramaId))
        {
            return;
        }

        if (!_authService.IsAuthenticated)
        {
            _notificationService.ShowInAppNotification(
                Strings.Resources.LoginRequiredBeforeReview,
                NotificationType.Warning
            );
            return;
        }

        IsSending = true;
        OnPropertyChanged(nameof(CanSendReview));
        string formatted = EmojiHelper.FormatEmojiText(content.Trim());
        try
        {
            double sendRating = Math.Clamp(Math.Round(Rating * 2.0) / 2.0, 0.5, 5.0);
            await _commentService.SendDramaReviewAsync(DramaId, sendRating, formatted);
            _notificationService.ShowInAppNotification(
                Strings.Resources.DramaReviewPublishedSucceed,
                NotificationType.Success
            );
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"发送剧评失败.");
            _notificationService.ShowInAppNotification(
                string.Format(Strings.Resources.SendDramaReviewFailedFormat, ex.Message),
                NotificationType.Error
            );
        }
        finally
        {
            IsSending = false;
            OnPropertyChanged(nameof(CanSendReview));
        }
    }

    [RelayCommand]
    private void BackToMain() => SelectedItem = null;

    private void ShowReviewDetail(DramaReviewItemViewModel item)
    {
        CommentTarget reviewTarget = CommentTarget.FromDramaReview(DramaId);
        CommentItemViewModel commentItemVm = new(
            item.Data,
            reviewTarget,
            _commentService,
            _authService
        );

        SelectedItem = new CommentReplyViewModel(
            commentItemVm,
            showMoreAction: _ => { },
            _dispatcherQueue,
            Ioc.Default.GetRequiredService<ILogger<CommentReplyViewModel>>(),
            _commentService,
            _authService,
            _notificationService,
            reviewTarget
        );
        SelectedItem.Initialize();
    }

    private async Task LoadItemsAsync()
    {
        if (string.IsNullOrEmpty(DramaId) || IsLoading)
        {
            return;
        }

        IsLoading = true;
        UpdateLoginState();
        try
        {
            DramaReviewPage page = await _commentService.GetDramaReviewsAsync(
                DramaId,
                count: 20,
                cursor: _cursor,
                sort: SortType
            );
            _cursor = page.Cursor;
            _hasMore = page.HasMore;
            TotalCount = page.Total;
            DramaScore = page.DramaScore is > 0
                ? page.DramaScore.Value.ToString("0.0", CultureInfo.InvariantCulture)
                : string.Empty;
            ScoreCountText =
                page.ScoreCount > 0
                    ? string.Format(
                        page.ScoreCount == 1
                            ? Strings.Resources.RatingCountSingularFormat
                            : Strings.Resources.RatingCountFormat,
                        FormatHelper.FormatCount(page.ScoreCount)
                    )
                    : string.Empty;

            foreach (DramaReview item in page.Items)
            {
                if (!Reviews.Any(r => r.Id == item.Id))
                {
                    Reviews.Add(
                        new DramaReviewItemViewModel(
                            item,
                            DramaId,
                            _commentService,
                            _authService,
                            _notificationService,
                            _logger,
                            ShowReviewDetail
                        )
                    );
                }
            }

            IsEmpty = Reviews.Count == 0;
            ListUpdated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"加载剧评失败.");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void Clear()
    {
        _cursor = string.Empty;
        _hasMore = true;
        DramaScore = string.Empty;
        ScoreCountText = string.Empty;
        Reviews.Clear();
        IsEmpty = false;
        SelectedItem = null;
    }
}
