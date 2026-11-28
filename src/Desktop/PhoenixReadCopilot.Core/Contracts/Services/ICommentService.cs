using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 评论与剧评服务接口，基于 <see cref="CommentTarget"/> 统一提供剧评、分集、短视频及图文评论与回复能力.
/// </summary>
public interface ICommentService
{
    /// <summary>
    /// 获取指定剧集的一页剧评.
    /// </summary>
    Task<DramaReviewPage> GetDramaReviewsAsync(
        string dramaId,
        int count = 20,
        string cursor = "",
        CommentSortOrder sort = CommentSortOrder.Hot,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 发送剧评（评分与评语）.
    /// </summary>
    Task<DramaReview> SendDramaReviewAsync(
        string dramaId,
        double rating,
        string text,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取指定目标（短剧分集、短视频/合集子视频、图文帖子）的一页评论.
    /// </summary>
    Task<CommentPage> GetCommentsAsync(
        CommentTarget target,
        int count = 20,
        string cursor = "",
        CommentSortOrder sort = CommentSortOrder.Hot,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取指定评论或剧评下的回复列表.
    /// </summary>
    Task<CommentReplyPage> GetCommentRepliesAsync(
        CommentTarget target,
        string commentId,
        int count = 20,
        string cursor = "",
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 为指定目标（短剧分集、短视频/合集子视频、图文帖子）发送一条评论.
    /// </summary>
    Task<Comment> SendCommentAsync(
        CommentTarget target,
        string text,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 回复一条剧评或评论.
    /// </summary>
    Task<CommentReply> SendCommentReplyAsync(
        CommentTarget target,
        string commentId,
        string text,
        string replyToUserId = "",
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 点赞或取消点赞一条剧评或评论.
    /// </summary>
    Task<PhoenixOperationResult> SetCommentLikeAsync(
        CommentTarget target,
        string commentId,
        bool active = true,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 点赞或取消点赞一条回复.
    /// </summary>
    Task<PhoenixOperationResult> SetReplyLikeAsync(
        CommentTarget target,
        string replyId,
        bool active = true,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 删除自己发布的剧评或评论.
    /// </summary>
    Task<PhoenixOperationResult> DeleteCommentAsync(
        CommentTarget target,
        string commentId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 删除自己发布的一条回复.
    /// </summary>
    Task<PhoenixOperationResult> DeleteReplyAsync(
        CommentTarget target,
        string replyId,
        CancellationToken cancellationToken = default
    );
}
