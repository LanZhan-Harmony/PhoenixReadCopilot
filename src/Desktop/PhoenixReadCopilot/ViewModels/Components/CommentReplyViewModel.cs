using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.Components;

/// <summary>
/// 评论回复详情视图模型.
/// </summary>
internal sealed partial class CommentReplyViewModel(
    CommentItemViewModel data,
    Action<CommentReplyViewModel>? showMoreAction,
    DispatcherQueue dispatcherQueue,
    ILogger<CommentReplyViewModel> logger,
    ICommentService commentService,
    IAuthenticationService authService,
    INotificationService? notificationService,
    CommentTarget target
) : ViewModelBase
{
    private readonly ILogger<CommentReplyViewModel> _logger = logger;
    private readonly Action<CommentReplyViewModel>? _showMoreAction = showMoreAction;
    private readonly DispatcherQueue _dispatcherQueue = dispatcherQueue;
    private readonly ICommentService _commentService = commentService;
    private readonly IAuthenticationService _authService = authService;
    private readonly INotificationService? _notificationService = notificationService;
    private readonly CommentTarget _target = target;

    /// <summary>
    /// 顶级主评论视图模型.
    /// </summary>
    public CommentItemViewModel Data { get; } = data;

    private bool _preventLoadMore;
    private string _cursor = string.Empty;
    private CommentItemViewModel? _replyItem;

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string ReplyTarget { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsReplying { get; set; }

    /// <summary>
    /// 列表已更新.
    /// </summary>
    public event EventHandler? ListUpdated;

    /// <summary>
    /// 请求滚动到回复列表底部.
    /// </summary>
    public event EventHandler? ScrollToBottomRequested;

    /// <summary>
    /// 评论回复列表.
    /// </summary>
    public ObservableCollection<CommentItemViewModel> Comments { get; } = [];

    [RelayCommand]
    public void Initialize()
    {
        if (Comments.Count > 0)
        {
            return;
        }

        _ = LoadItemsAsync();
    }

    public async Task LoadItemsAsync()
    {
        if (IsLoading || _preventLoadMore || IsEmpty)
        {
            return;
        }

        IsLoading = true;
        try
        {
            CommentReplyPage replyPage = await _commentService.GetCommentRepliesAsync(
                _target,
                Data.Id,
                count: 20,
                cursor: _cursor
            );

            _cursor = replyPage.Cursor;
            _preventLoadMore = !replyPage.HasMore;

            foreach (CommentReply item in replyPage.Items)
            {
                if (Comments.Any(p => p.Id == item.Id))
                {
                    continue;
                }

                InsertReplyInOrder(
                    new CommentItemViewModel(
                        item,
                        _target,
                        _commentService,
                        _authService,
                        markReplyTargetAction: SetReplyTarget,
                        deleteAction: DeleteReplyAsync
                    )
                );
            }

            ListUpdated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"加载评论回复详情时出错");
            _preventLoadMore = true;
        }
        finally
        {
            IsEmpty = Comments.Count == 0;
            IsLoading = false;
        }
    }

    [RelayCommand]
    private void Refresh()
    {
        Clear();
        _dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, async () =>
            await LoadItemsAsync()
        );
    }

    public void Clear()
    {
        Comments.Clear();
        _cursor = string.Empty;
        _preventLoadMore = false;
        IsEmpty = false;
        ResetReplyTarget();
    }

    [RelayCommand]
    private void ShowMore()
    {
        _showMoreAction?.Invoke(this);
        Initialize();
    }

    [RelayCommand]
    private async Task SendReplyAsync(string content)
    {
        if (IsReplying || string.IsNullOrWhiteSpace(content))
        {
            return;
        }

        content = EmojiHelper.FormatEmojiText(content.Trim());

        if (!_authService.IsAuthenticated)
        {
            _notificationService?.ShowInAppNotification(
                Resources.LoginRequiredBeforeReply,
                NotificationType.Warning
            );
            return;
        }

        IsReplying = true;
        try
        {
            string targetUserId = _replyItem?.UserId ?? Data.UserId;
            CommentReply created = await _commentService.SendCommentReplyAsync(
                _target,
                Data.Id,
                content,
                targetUserId
            );
            CommentReply replyToInsert = EnsureReplyAuthor(created);

            Comments.Add(
                new CommentItemViewModel(
                    replyToInsert,
                    _target,
                    _commentService,
                    _authService,
                    markReplyTargetAction: SetReplyTarget,
                    deleteAction: DeleteReplyAsync
                )
            );
            IsEmpty = false;
            Data.ReplyCount++;

            _notificationService?.ShowInAppNotification(
                Resources.ReplySentSucceed,
                NotificationType.Success
            );
            ResetReplyTarget();
            ScrollToBottomRequested?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"发送评论回复失败");
            _notificationService?.ShowInAppNotification(
                string.Format(Resources.SendReplyFailedFormat, ex.Message),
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

    private async Task DeleteReplyAsync(CommentItemViewModel item)
    {
        if (string.IsNullOrEmpty(item.Id))
        {
            return;
        }

        try
        {
            PhoenixOperationResult res = await _commentService.DeleteReplyAsync(_target, item.Id);
            if (res.Succeeded)
            {
                Comments.Remove(item);
                if (Data.ReplyCount > 0)
                {
                    Data.ReplyCount--;
                }

                IsEmpty = Comments.Count == 0;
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
            _logger.ZLogError(ex, $"删除评论回复失败");
            _notificationService?.ShowInAppNotification(
                string.Format(Resources.DeleteCommentFailedFormat, ex.Message),
                NotificationType.Error
            );
        }
    }

    private void InsertReplyInOrder(CommentItemViewModel item)
    {
        int index = 0;
        while (
            index < Comments.Count
            && Comments[index].CreatedAtUnixSeconds <= item.CreatedAtUnixSeconds
        )
        {
            index++;
        }

        Comments.Insert(index, item);
    }

    private CommentReply EnsureReplyAuthor(CommentReply reply)
    {
        if (
            !string.IsNullOrEmpty(reply.Author?.Id)
            || _authService.CurrentUser is not { } currentUser
        )
        {
            return reply;
        }

        return new CommentReply
        {
            Id = reply.Id,
            CommentId = reply.CommentId,
            ReplyToUserId = reply.ReplyToUserId,
            Text = reply.Text,
            Author = new User
            {
                Id = currentUser.Id,
                Name = currentUser.Name ?? string.Empty,
                AvatarUrl = currentUser.AvatarUrl ?? string.Empty,
            },
            CreatedAtUnixSeconds = reply.CreatedAtUnixSeconds,
            LikeCount = reply.LikeCount,
            Images = reply.Images,
        };
    }
}
