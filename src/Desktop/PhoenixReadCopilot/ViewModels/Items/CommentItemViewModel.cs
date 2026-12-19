using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Humanizer;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Appearance;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 评论项视图模型（统一支持剧评、分集评论、短视频评论与图文评论）.
/// </summary>
internal sealed partial class CommentItemViewModel : ViewModelBase
{
    private readonly ICommentService _commentService;
    private readonly IAuthenticationService _authService;

    private static readonly ILogger<CommentItemViewModel> _logger = Ioc.Default.GetRequiredService<
        ILogger<CommentItemViewModel>
    >();

    private readonly Action<CommentItemViewModel>? _markReplyTargetAction;
    private readonly Func<CommentItemViewModel, Task>? _deleteAction;

    [ObservableProperty]
    public partial bool IsLiked { get; set; }

    [ObservableProperty]
    public partial long LikeCount { get; set; }

    [ObservableProperty]
    public partial long ReplyCount { get; set; }

    /// <summary>
    /// 评论唯一标识.
    /// </summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// 评论文本正文.
    /// </summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>
    /// 发布时间戳（Unix 秒）.
    /// </summary>
    public long CreatedAtUnixSeconds { get; init; }

    /// <summary>
    /// 发布的相对时间.
    /// </summary>
    public string RelativeTime { get; init; } = string.Empty;

    /// <summary>
    /// 发布的实际时间.
    /// </summary>
    public string ActualTime { get; init; } = string.Empty;

    /// <summary>
    /// 用户头像.
    /// </summary>
    public Uri? AvatarUri { get; init; }

    /// <summary>
    /// 用户名.
    /// </summary>
    public string UserName { get; init; } = string.Empty;

    /// <summary>
    /// 用户 ID.
    /// </summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>
    /// 所属评论目标描述符.
    /// </summary>
    public CommentTarget Target { get; init; }

    /// <summary>
    /// 是否为二级回复.
    /// </summary>
    public bool IsReply { get; init; }

    /// <summary>
    /// 数据本身引用.
    /// </summary>
    public CommentItemViewModel Data => this;

    /// <summary>
    /// 富文本内容（包含文字和附图）.
    /// </summary>
    public EmoteText Content { get; init; }

    /// <summary>
    /// 是否可删除（仅当前登录用户自己的评论/回复）.
    /// </summary>
    public bool CanDelete =>
        _deleteAction is not null
        && _authService.IsAuthenticated
        && !string.IsNullOrEmpty(_authService.CurrentUser?.Id)
        && string.Equals(_authService.CurrentUser.Id, UserId, StringComparison.Ordinal);

    /// <summary>
    /// 一级评论或剧评构造函数.
    /// </summary>
    public CommentItemViewModel(
        Comment comment,
        CommentTarget target,
        ICommentService? commentService = null,
        IAuthenticationService? authService = null,
        Action<CommentItemViewModel>? markReplyTargetAction = null,
        Func<CommentItemViewModel, Task>? deleteAction = null
    )
    {
        Id = comment.Id;
        Text = comment.Text;
        Target = target;
        IsReply = false;
        _commentService = commentService ?? ItemServices.Comment;
        _authService = authService ?? Ioc.Default.GetRequiredService<IAuthenticationService>();
        _markReplyTargetAction = markReplyTargetAction;
        _deleteAction = deleteAction;

        IsLiked = false;
        LikeCount = comment.LikeCount;
        ReplyCount = comment.ReplyCount;

        UserName = comment.Author?.Name ?? Strings.Resources.AnonymousViewer;
        UserId = comment.Author?.Id ?? string.Empty;

        CreatedAtUnixSeconds = comment.CreatedAtUnixSeconds;
        (RelativeTime, ActualTime) = FormatTimestamp(comment.CreatedAtUnixSeconds);
        AvatarUri = TryCreateUri(comment.Author?.AvatarUrl);
        Content = new EmoteText(comment.Text, BuildPictures(comment.Images));
    }

    /// <summary>
    /// 二级评论回复构造函数.
    /// </summary>
    public CommentItemViewModel(
        CommentReply reply,
        CommentTarget target,
        ICommentService? commentService = null,
        IAuthenticationService? authService = null,
        Action<CommentItemViewModel>? markReplyTargetAction = null,
        Func<CommentItemViewModel, Task>? deleteAction = null
    )
    {
        Id = reply.Id;
        Text = reply.Text;
        Target = target;
        IsReply = true;
        _commentService = commentService ?? ItemServices.Comment;
        _authService = authService ?? Ioc.Default.GetRequiredService<IAuthenticationService>();
        _markReplyTargetAction = markReplyTargetAction;
        _deleteAction = deleteAction;

        IsLiked = false;
        LikeCount = reply.LikeCount;
        ReplyCount = 0;

        UserName = reply.Author?.Name ?? Strings.Resources.AnonymousViewer;
        UserId = reply.Author?.Id ?? string.Empty;

        CreatedAtUnixSeconds = reply.CreatedAtUnixSeconds;
        (RelativeTime, ActualTime) = FormatTimestamp(reply.CreatedAtUnixSeconds);
        AvatarUri = TryCreateUri(reply.Author?.AvatarUrl);
        Content = new EmoteText(reply.Text, BuildPictures(reply.Images));
    }

    private static (string Relative, string Actual) FormatTimestamp(long createdAtUnixSeconds)
    {
        if (createdAtUnixSeconds <= 0)
        {
            return (Strings.Resources.JustNow, string.Empty);
        }

        DateTimeOffset time = DateTimeOffset
            .FromUnixTimeSeconds(createdAtUnixSeconds)
            .ToLocalTime();
        return (
            time.Humanize(),
            time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
        );
    }

    private static Uri? TryCreateUri(string? url) =>
        !string.IsNullOrEmpty(url) && Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
            ? uri
            : null;

    private static List<Uri>? BuildPictures(IReadOnlyList<CommentImage>? images) =>
        images is { Count: > 0 }
            ? [.. images.Select(img => TryCreateUri(img.Url)).OfType<Uri>()]
            : null;

    [RelayCommand]
    private async Task ToggleLikeAsync()
    {
        if (!_authService.IsAuthenticated)
        {
            ItemServices.Notification.ShowInAppNotification(
                Strings.Resources.LoginRequiredBeforeLike,
                NotificationType.Warning
            );
            return;
        }

        if (Target is null)
        {
            return;
        }

        bool state = !IsLiked;
        try
        {
            PhoenixOperationResult res = IsReply
                ? await _commentService.SetReplyLikeAsync(Target, Id, state)
                : await _commentService.SetCommentLikeAsync(Target, Id, state);

            if (res.Succeeded)
            {
                IsLiked = state;
                LikeCount += state ? 1 : -1;
                ItemServices.Notification.ShowInAppNotification(
                    state ? Strings.Resources.LikeSucceed : Strings.Resources.UnlikeSucceed,
                    NotificationType.Success
                );
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"点赞评论失败");
        }
    }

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
