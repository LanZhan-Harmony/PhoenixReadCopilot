using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Contracts.ViewModels;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.Components;

/// <summary>
/// 评论主视图模型（基于 <see cref="CommentTarget"/> 统一复用在短剧分集、合集子视频、短视频与图文帖子）.
/// </summary>
internal sealed partial class CommentMainViewModel : ViewModelBase, IPlayerSectionDetailViewModel
{
    private readonly ILogger<CommentMainViewModel> _logger;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ICommentService _commentService;
    private readonly IAuthenticationService _authService;
    private readonly INotificationService? _notificationService;

    private bool _preventLoadMore;
    private string _cursor = string.Empty;
    private CommentTarget? _target;
    private CommentItemViewModel? _replyItem;
    private int _loadGeneration;
    private long _commentCount;
    private CancellationTokenSource? _loadCts;

    [ObservableProperty]
    public partial CommentReplyViewModel? TopItem { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedItem))]
    public partial CommentReplyViewModel? SelectedItem { get; set; }

    /// <summary>
    /// 是否正在查看某条评论的回复详情.
    /// </summary>
    public bool HasSelectedItem => SelectedItem is not null;

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool IsLoggedIn { get; set; }

    [ObservableProperty]
    public partial List<SortOrder> Sorts { get; set; } = [SortOrder.Hot, SortOrder.Latest];

    [ObservableProperty]
    public partial SortOrder SortType { get; set; } = SortOrder.Hot;

    [ObservableProperty]
    public partial string ReplyTarget { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsReplying { get; set; }

    [ObservableProperty]
    public partial string CommentCountText { get; set; } = string.Empty;

    /// <summary>
    /// 已初始化.
    /// </summary>
    public event EventHandler? Initialized;

    /// <summary>
    /// 列表已更新.
    /// </summary>
    public event EventHandler? ListUpdated;

    /// <summary>
    /// 评论总数已从服务端或本地操作更新.
    /// </summary>
    public event EventHandler<long>? CommentCountChanged;

    /// <summary>
    /// 请求滚动到评论列表顶部.
    /// </summary>
    public event EventHandler? ScrollToTopRequested;

    /// <summary>
    /// 评论列表.
    /// </summary>
    public ObservableCollection<CommentReplyViewModel> Comments { get; } = [];

    /// <summary>
    /// 标识符.
    /// </summary>
    public string Id { get; private set; } = string.Empty;

    /// <inheritdoc/>
    public string Title { get; private set; } = Resources.Comments;

    public CommentMainViewModel(
        ILogger<CommentMainViewModel> logger,
        DispatcherQueue dispatcherQueue,
        ILoggerFactory loggerFactory,
        ICommentService commentService,
        IAuthenticationService authService,
        INotificationService? notificationService = null
    )
    {
        _logger = logger;
        _dispatcherQueue = dispatcherQueue;
        _loggerFactory = loggerFactory;
        _commentService = commentService;
        _authService = authService;
        _notificationService = notificationService;

        Sorts = [SortOrder.Hot, SortOrder.Latest];
        SortType = SortOrder.Hot;
        UpdateLoginState();
    }

    /// <summary>
    /// 使用通用评论目标初始化评论区.
    /// </summary>
    public void Initialize(
        CommentTarget target,
        SortOrder sortOrder = SortOrder.Hot,
        string? title = null
    )
    {
        ArgumentNullException.ThrowIfNull(target);
        if (
            TargetEquals(_target, target)
            && SortType == sortOrder
            && (IsLoading || Comments.Count > 0 || IsEmpty)
        )
        {
            Title = string.IsNullOrWhiteSpace(title) ? Resources.Comments : title;
            return;
        }

        Clear();
        _target = target;
        Id = !string.IsNullOrEmpty(target.SecondaryId) ? target.SecondaryId : target.PrimaryId;
        SortType = sortOrder;
        Title = string.IsNullOrWhiteSpace(title) ? Resources.Comments : title;
        UpdateLoginState();
        Initialized?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 判断当前是否已绑定到指定评论目标.
    /// </summary>
    public bool IsTargetActive(CommentTarget target) => TargetEquals(_target, target);

    /// <summary>
    /// 预设评论分区标题.
    /// </summary>
    public void SetTitle(string title)
    {
        if (!string.IsNullOrWhiteSpace(title))
        {
            Title = title;
        }
    }

    /// <summary>
    /// 设置评论总数展示文本.
    /// </summary>
    public void SetCommentCount(long count) => SetCommentCount(count, notify: false);

    private void SetCommentCount(long count, bool notify)
    {
        _commentCount = Math.Max(0, count);
        CommentCountText =
            _commentCount > 0
                ? string.Format(
                    _commentCount == 1
                        ? Resources.CommentCountSingularFormat
                        : Resources.CommentCountFormat,
                    FormatHelper.FormatCount(_commentCount)
                )
                : string.Empty;

        if (notify)
        {
            CommentCountChanged?.Invoke(this, _commentCount);
        }
    }

    /// <summary>
    /// 初始化红果短剧分集评论.
    /// </summary>
    public void Initialize(
        string dramaId,
        string videoId,
        SortOrder sortOrder = SortOrder.Hot,
        string? title = null
    ) => Initialize(CommentTarget.FromEpisode(dramaId, videoId), sortOrder, title);

    /// <summary>
    /// 刷新当前登录态.
    /// </summary>
    public void UpdateLoginState()
    {
        IsLoggedIn = _authService.IsAuthenticated;
    }

    public async Task TryFirstLoadAsync()
    {
        if (Comments.Count > 0)
        {
            return;
        }

        await LoadItemsAsync();
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        CommentTarget? target = _target;
        string targetId = Id;
        SortOrder sortType = SortType;
        string savedCommentCountText = CommentCountText;

        Clear();

        _target = target;
        Id = targetId;
        SortType = sortType;
        CommentCountText = savedCommentCountText;

        await LoadItemsAsync();
    }

    public async Task LoadItemsAsync()
    {
        if (_target is null || string.IsNullOrEmpty(Id) || IsLoading || _preventLoadMore || IsEmpty)
        {
            return;
        }

        UpdateLoginState();

        int generation = _loadGeneration;
        CommentTarget target = _target;
        string targetId = Id;
        SortOrder sortType = SortType;
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = new CancellationTokenSource();
        CancellationToken cancellationToken = _loadCts.Token;

        try
        {
            IsLoading = true;
            bool isFirstPage = string.IsNullOrEmpty(_cursor);
            CommentPage page = await _commentService.GetCommentsAsync(
                target,
                count: 20,
                cursor: _cursor,
                sort: sortType,
                cancellationToken: cancellationToken
            );

            if (
                generation != _loadGeneration
                || !TargetEquals(_target, target)
                || Id != targetId
                || SortType != sortType
            )
            {
                return;
            }

            _cursor = page.Cursor;
            _preventLoadMore = !page.HasMore;
            if (isFirstPage && (page.Total > 0 || page.Items.Count == 0))
            {
                SetCommentCount(page.Total, notify: true);
            }
            TopItem = null;

            foreach (Comment item in page.Items)
            {
                if (Comments.Any(p => p.Data.Id == item.Id))
                {
                    continue;
                }

                CommentItemViewModel itemVm = new(
                    item,
                    _target,
                    _commentService,
                    _authService,
                    markReplyTargetAction: SetReplyTarget,
                    deleteAction: DeleteCommentAsync
                );
                Comments.Add(
                    new CommentReplyViewModel(
                        itemVm,
                        ShowMore,
                        _dispatcherQueue,
                        _loggerFactory.CreateLogger<CommentReplyViewModel>(),
                        _commentService,
                        _authService,
                        _notificationService,
                        _target
                    )
                );
            }

            ListUpdated?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"加载评论列表失败");
            _preventLoadMore = true;
        }
        finally
        {
            if (generation == _loadGeneration)
            {
                IsLoading = false;
                IsEmpty = TopItem is null && Comments.Count == 0;
            }
        }
    }

    public async Task ChangeSortTypeAsync(SortOrder type)
    {
        SortType = type;
        await RefreshAsync();
    }

    [RelayCommand]
    private void BackToMain() => SelectedItem = null;

    [RelayCommand]
    private async Task SendReplyAsync(string content)
    {
        if (IsReplying || string.IsNullOrWhiteSpace(content) || _target is null)
        {
            return;
        }

        content = EmojiHelper.FormatEmojiText(content.Trim());

        if (!_authService.IsAuthenticated)
        {
            _notificationService?.ShowInAppNotification(
                Resources.LoginRequiredBeforeComment,
                NotificationType.Warning
            );
            return;
        }

        IsReplying = true;
        try
        {
            if (_replyItem is null)
            {
                Comment created = await _commentService.SendCommentAsync(_target, content);
                Comment commentToInsert = EnsureCommentAuthor(created);
                CommentItemViewModel itemVm = new(
                    commentToInsert,
                    _target,
                    _commentService,
                    _authService,
                    markReplyTargetAction: SetReplyTarget,
                    deleteAction: DeleteCommentAsync
                );
                CommentReplyViewModel replyVm = new(
                    itemVm,
                    ShowMore,
                    _dispatcherQueue,
                    _loggerFactory.CreateLogger<CommentReplyViewModel>(),
                    _commentService,
                    _authService,
                    _notificationService,
                    _target
                );

                Comments.Insert(0, replyVm);
                IsEmpty = false;
                SetCommentCount(_commentCount + 1, notify: true);

                _notificationService?.ShowInAppNotification(
                    Resources.CommentPublishedSucceed,
                    NotificationType.Success
                );
                ResetReplyTarget();
                ScrollToTopRequested?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                await _commentService.SendCommentReplyAsync(
                    _target,
                    _replyItem.Id,
                    content,
                    _replyItem.UserId
                );
                _replyItem.ReplyCount++;

                _notificationService?.ShowInAppNotification(
                    Resources.ReplySentSucceed,
                    NotificationType.Success
                );
                ResetReplyTarget();
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"发送评论失败");
            _notificationService?.ShowInAppNotification(
                string.Format(Resources.SendCommentFailedFormat, ex.Message),
                NotificationType.Error
            );
        }
        finally
        {
            IsReplying = false;
        }
    }

    [RelayCommand]
    private void ResetReplyTarget()
    {
        _replyItem = null;
        ReplyTarget = string.Empty;
    }

    private void SetReplyTarget(CommentItemViewModel item)
    {
        _replyItem = item;
        ReplyTarget = item?.UserName ?? string.Empty;
    }

    private void ShowMore(CommentReplyViewModel vm) => SelectedItem = vm;

    private async Task DeleteCommentAsync(CommentItemViewModel item)
    {
        if (_target is null || string.IsNullOrEmpty(item.Id))
        {
            return;
        }

        try
        {
            PhoenixOperationResult res = await _commentService.DeleteCommentAsync(_target, item.Id);
            if (res.Succeeded)
            {
                CommentReplyViewModel? targetVm = Comments.FirstOrDefault(c =>
                    c.Data == item || c.Data.Id == item.Id
                );
                if (targetVm is not null)
                {
                    Comments.Remove(targetVm);
                }

                if (TopItem?.Data == item || TopItem?.Data.Id == item.Id)
                {
                    TopItem = null;
                }

                if (SelectedItem?.Data == item || SelectedItem?.Data.Id == item.Id)
                {
                    SelectedItem = null;
                }

                if (_commentCount > 0)
                {
                    SetCommentCount(_commentCount - 1, notify: true);
                }

                IsEmpty = TopItem is null && Comments.Count == 0;
                _notificationService?.ShowInAppNotification(
                    Resources.CommentDeletedSucceed,
                    NotificationType.Success
                );
            }
            else
            {
                _notificationService?.ShowInAppNotification(
                    string.IsNullOrWhiteSpace(res.Message)
                        ? string.Format(Resources.DeleteCommentFailedFormat, string.Empty)
                        : res.Message,
                    NotificationType.Error
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"删除评论失败");
            _notificationService?.ShowInAppNotification(
                string.Format(Resources.DeleteCommentFailedFormat, ex.Message),
                NotificationType.Error
            );
        }
    }

    private Comment EnsureCommentAuthor(Comment comment)
    {
        if (
            !string.IsNullOrEmpty(comment.Author?.Id)
            || _authService.CurrentUser is not { } currentUser
        )
        {
            return comment;
        }

        return new Comment
        {
            Id = comment.Id,
            Text = comment.Text,
            Author = new User
            {
                Id = currentUser.Id,
                Name = currentUser.Name ?? string.Empty,
                AvatarUrl = currentUser.AvatarUrl ?? string.Empty,
            },
            CreatedAtUnixSeconds = comment.CreatedAtUnixSeconds,
            OffsetMs = comment.OffsetMs,
            LikeCount = comment.LikeCount,
            ReplyCount = comment.ReplyCount,
            Images = comment.Images,
        };
    }

    public void Clear()
    {
        _loadGeneration++;
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = null;
        IsLoading = false;
        TopItem?.Clear();
        if (Comments is not null)
        {
            foreach (CommentReplyViewModel item in Comments)
            {
                item.Clear();
            }
        }

        if (_dispatcherQueue.HasThreadAccess)
        {
            Comments?.Clear();
        }
        else
        {
            _dispatcherQueue.TryEnqueue(() => Comments?.Clear());
        }
        _cursor = string.Empty;
        _preventLoadMore = false;
        Id = string.Empty;
        _target = null;
        IsEmpty = false;
        TopItem = null;
        SelectedItem = null;
        _commentCount = 0;
        CommentCountText = string.Empty;
        ResetReplyTarget();
    }

    private static bool TargetEquals(CommentTarget? a, CommentTarget? b) =>
        a is not null
        && b is not null
        && a.Kind == b.Kind
        && string.Equals(a.PrimaryId, b.PrimaryId, StringComparison.Ordinal)
        && string.Equals(a.SecondaryId, b.SecondaryId, StringComparison.Ordinal);
}
