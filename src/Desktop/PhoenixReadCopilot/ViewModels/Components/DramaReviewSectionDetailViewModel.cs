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
using PhoenixReadCopilot.Core.Enums;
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
    private readonly Action<DramaReviewItemViewModel>? _markReplyTargetAction;
    private readonly Func<DramaReviewItemViewModel, Task>? _deleteAction;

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
        Action<DramaReviewItemViewModel>? showMoreAction = null,
        Func<DramaReviewItemViewModel, Task>? deleteAction = null,
        Action<DramaReviewItemViewModel>? markReplyTargetAction = null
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
            showMoreAction,
            deleteAction,
            markReplyTargetAction,
            review.Rating
        ) { }

    public DramaReviewItemViewModel(
        Comment comment,
        string dramaId,
        ICommentService commentService,
        IAuthenticationService authService,
        INotificationService notificationService,
        ILogger logger,
        Action<DramaReviewItemViewModel>? showMoreAction = null,
        Func<DramaReviewItemViewModel, Task>? deleteAction = null,
        Action<DramaReviewItemViewModel>? markReplyTargetAction = null,
        int rating = 0
    )
    {
        Data = comment;
        _dramaId = dramaId;
        _commentService = commentService;
        _authService = authService;
        _notificationService = notificationService;
        _logger = logger;
        _showMoreAction = showMoreAction;
        _deleteAction = deleteAction;
        _markReplyTargetAction = markReplyTargetAction;

        Id = comment.Id;
        Text = comment.Text;
        UserName = comment.Author?.Name ?? Strings.Resources.AnonymousViewer;
        UserId = comment.Author?.Id ?? string.Empty;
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
            ActualTime = time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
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
        StarRating = rating > 0 ? Math.Clamp(rating / 2.0, 0.5, 5.0) : 0.0;
    }

    public string Id { get; }
    public string Text { get; }
    public EmoteText Content { get; }
    public string UserName { get; }
    public string UserId { get; }
    public Uri? AvatarUri { get; }

    /// <summary>
    /// 是否可删除（仅当前登录用户自己的剧评）.
    /// </summary>
    public bool CanDelete =>
        _deleteAction is not null
        && _authService.IsAuthenticated
        && !string.IsNullOrEmpty(_authService.CurrentUser?.Id)
        && string.Equals(_authService.CurrentUser.Id, UserId, StringComparison.Ordinal);
    public string RelativeTime { get; }
    public string ActualTime { get; }
    public double StarRating { get; }
    public bool HasRating => StarRating > 0;

    [ObservableProperty]
    public partial long ReplyCount { get; set; }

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
                _notificationService.ShowInAppNotification(
                    next ? Strings.Resources.LikeSucceed : Strings.Resources.UnlikeSucceed,
                    NotificationType.Success
                );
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

    [RelayCommand]
    private void MarkReplyTarget() => _markReplyTargetAction?.Invoke(this);

    [RelayCommand]
    private Task DeleteAsync() =>
        CanDelete && _deleteAction is not null ? _deleteAction(this) : Task.CompletedTask;

    [RelayCommand]
    private void ShowUserSpace()
    {
        if (string.IsNullOrWhiteSpace(UserId))
        {
            return;
        }

        ItemServices.Navigation.NavigateToOver(typeof(Pages.UserSpacePage), UserId);
    }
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
    private DramaReviewItemViewModel? _replyItem;

    /// <inheritdoc/>
    public string Title => Strings.Resources.UserReviews;

    [ObservableProperty]
    public partial string ReplyTarget { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DramaId { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DramaScore { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ScoreCountText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double Rating { get; set; } = 5.0;

    [ObservableProperty]
    public partial bool IsAuthenticated { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool IsSending { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    [ObservableProperty]
    public partial long TotalCount { get; set; }

    [ObservableProperty]
    public partial List<SortOrder> Sorts { get; set; } = [SortOrder.Hot, SortOrder.Latest];

    [ObservableProperty]
    public partial SortOrder SortType { get; set; } = SortOrder.Hot;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedItem))]
    public partial CommentReplyViewModel? SelectedItem { get; set; }

    /// <summary>
    /// 是否已选中二级回复项.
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

    /// <summary>
    /// 请求滚动到剧评列表顶部事件.
    /// </summary>
    public event EventHandler? ScrollToTopRequested;

    public ObservableCollection<DramaReviewItemViewModel> Reviews { get; } = [];

    public bool CanSendReview => IsAuthenticated && !IsSending;

    public string ReviewPlaceholderText =>
        IsAuthenticated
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
        IsAuthenticated = _authService.IsAuthenticated;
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

    public async Task ChangeSortTypeAsync(SortOrder type)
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
            if (_replyItem is not null)
            {
                await _commentService.SendCommentReplyAsync(
                    CommentTarget.FromDramaReview(DramaId),
                    _replyItem.Id,
                    formatted,
                    _replyItem.UserId
                );
                _replyItem.ReplyCount++;

                _notificationService.ShowInAppNotification(
                    Strings.Resources.ReplySentSucceed,
                    NotificationType.Success
                );
                ResetReplyTarget();
                return;
            }

            int sendRating = (int)Math.Clamp(Math.Round(Rating * 2.0), 1, 10);
            DramaReview created = await _commentService.SendDramaReviewAsync(
                DramaId,
                sendRating,
                formatted
            );
            DramaReview reviewToInsert = EnsureReviewAuthor(created);
            Reviews.Insert(
                0,
                new DramaReviewItemViewModel(
                    reviewToInsert,
                    DramaId,
                    _commentService,
                    _authService,
                    _notificationService,
                    _logger,
                    ShowReviewDetail,
                    DeleteReviewAsync,
                    SetReplyTarget
                )
            );
            IsEmpty = false;
            TotalCount++;

            _notificationService.ShowInAppNotification(
                Strings.Resources.DramaReviewPublishedSucceed,
                NotificationType.Success
            );
            ScrollToTopRequested?.Invoke(this, EventArgs.Empty);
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
    private void ResetReplyTarget()
    {
        _replyItem = null;
        ReplyTarget = string.Empty;
    }

    private void SetReplyTarget(DramaReviewItemViewModel item)
    {
        _replyItem = item;
        ReplyTarget = item?.UserName ?? string.Empty;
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
            _authService,
            deleteAction: _ => DeleteReviewAsync(item)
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
                if (Reviews.All(r => r.Id != item.Id))
                {
                    Reviews.Add(
                        new DramaReviewItemViewModel(
                            item,
                            DramaId,
                            _commentService,
                            _authService,
                            _notificationService,
                            _logger,
                            ShowReviewDetail,
                            DeleteReviewAsync,
                            SetReplyTarget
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
        ResetReplyTarget();
    }

    private async Task DeleteReviewAsync(DramaReviewItemViewModel item)
    {
        if (string.IsNullOrEmpty(DramaId) || string.IsNullOrEmpty(item.Id))
        {
            return;
        }

        try
        {
            PhoenixOperationResult res = await _commentService.DeleteCommentAsync(
                CommentTarget.FromDramaReview(DramaId),
                item.Id
            );
            if (res.Succeeded)
            {
                Reviews.Remove(item);
                if (SelectedItem?.Data.Id == item.Id)
                {
                    SelectedItem = null;
                }

                if (TotalCount > 0)
                {
                    TotalCount--;
                }

                IsEmpty = Reviews.Count == 0;
                _notificationService.ShowInAppNotification(
                    Strings.Resources.CommentDeletedSucceed,
                    NotificationType.Success
                );
            }
            else
            {
                _notificationService.ShowInAppNotification(
                    string.IsNullOrWhiteSpace(res.Message)
                        ? string.Format(Strings.Resources.DeleteCommentFailedFormat, string.Empty)
                        : res.Message,
                    NotificationType.Error
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"删除剧评失败.");
            _notificationService.ShowInAppNotification(
                string.Format(Strings.Resources.DeleteCommentFailedFormat, ex.Message),
                NotificationType.Error
            );
        }
    }

    private DramaReview EnsureReviewAuthor(DramaReview review)
    {
        if (
            !string.IsNullOrEmpty(review.Author?.Id)
            || _authService.CurrentUser is not { } currentUser
        )
        {
            return review;
        }

        return new DramaReview
        {
            Id = review.Id,
            Text = review.Text,
            Author = new User
            {
                Id = currentUser.Id,
                Name = currentUser.Name ?? string.Empty,
                AvatarUrl = currentUser.AvatarUrl ?? string.Empty,
            },
            CreatedAtUnixSeconds = review.CreatedAtUnixSeconds,
            Rating = review.Rating,
            RatingText = review.RatingText,
            LikeCount = review.LikeCount,
            ReplyCount = review.ReplyCount,
            Images = review.Images,
        };
    }
}
