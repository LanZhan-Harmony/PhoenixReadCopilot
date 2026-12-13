using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using ZLogger;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 评论与剧评服务实现，统一基于 <see cref="CommentTarget"/> 调度所有目标的评论、回复与互动.
/// </summary>
public sealed class CommentService(
    PhoenixReadApiClient apiClient,
    IAuthenticationService authService,
    IStatisticsService statisticsService,
    ILogger<CommentService> logger
) : ICommentService
{
    private readonly PhoenixReadApiClient _apiClient = apiClient;
    private readonly IAuthenticationService _authService = authService;
    private readonly IStatisticsService _statisticsService = statisticsService;
    private readonly ILogger<CommentService> _logger = logger;

    /// <inheritdoc/>
    public async Task<DramaReviewPage> GetDramaReviewsAsync(
        string dramaId,
        int count = 20,
        string cursor = "",
        SortOrder sort = SortOrder.Hot,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dramaId);

        try
        {
            return await _apiClient.GetDramaReviewsAsync(
                dramaId,
                cursor,
                count,
                sort,
                cancellationToken
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"获取整剧剧评失败: dramaId={dramaId}, cursor={cursor}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<DramaReview> SendDramaReviewAsync(
        string dramaId,
        double rating,
        string text,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dramaId);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        EnsureAuthenticated();

        try
        {
            DramaReview review = await _apiClient.SendDramaReviewAsync(
                dramaId,
                rating,
                text,
                cancellationToken
            );
            await _statisticsService.RecordActionAsync(
                StatisticsActionType.DramaReviewSent,
                1,
                cancellationToken
            );
            return review;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"发送剧评失败: dramaId={dramaId}, rating={rating}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<CommentPage> GetCommentsAsync(
        CommentTarget target,
        int count = 20,
        string cursor = "",
        SortOrder sort = SortOrder.Hot,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(target);

        try
        {
            return await _apiClient.GetCommentsAsync(
                target,
                cursor,
                count,
                sort,
                cancellationToken
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(
                ex,
                $"获取评论列表失败: kind={target.Kind}, primaryId={target.PrimaryId}, secondaryId={target.SecondaryId}"
            );
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<CommentReplyPage> GetCommentRepliesAsync(
        CommentTarget target,
        string commentId,
        int count = 20,
        string cursor = "",
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(commentId);

        try
        {
            return await _apiClient.GetCommentRepliesAsync(
                target,
                commentId,
                cursor,
                count,
                cancellationToken
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"获取回复列表失败: kind={target.Kind}, commentId={commentId}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<Comment> SendCommentAsync(
        CommentTarget target,
        string text,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        EnsureAuthenticated();

        try
        {
            Comment comment = await _apiClient.SendCommentAsync(target, text, cancellationToken);
            await _statisticsService.RecordActionAsync(
                StatisticsActionType.CommentSent,
                1,
                cancellationToken
            );
            return comment;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(
                ex,
                $"发送评论失败: kind={target.Kind}, primaryId={target.PrimaryId}"
            );
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<CommentReply> SendCommentReplyAsync(
        CommentTarget target,
        string commentId,
        string text,
        string replyToUserId = "",
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(commentId);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        EnsureAuthenticated();

        try
        {
            CommentReply reply = await _apiClient.SendCommentReplyAsync(
                target,
                commentId,
                text,
                replyToUserId,
                cancellationToken
            );
            await _statisticsService.RecordActionAsync(
                StatisticsActionType.CommentSent,
                1,
                cancellationToken
            );
            return reply;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"发送评论回复失败: kind={target.Kind}, commentId={commentId}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<PhoenixOperationResult> SetCommentLikeAsync(
        CommentTarget target,
        string commentId,
        bool active = true,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(commentId);

        if (!_authService.IsAuthenticated)
        {
            return new PhoenixOperationResult { Succeeded = false, Message = "请先登录" };
        }

        try
        {
            return await _apiClient.SetCommentLikeAsync(
                target,
                commentId,
                active,
                cancellationToken
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(
                ex,
                $"设置评论点赞失败: kind={target.Kind}, commentId={commentId}, active={active}"
            );
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<PhoenixOperationResult> SetReplyLikeAsync(
        CommentTarget target,
        string replyId,
        bool active = true,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(replyId);

        if (!_authService.IsAuthenticated)
        {
            return new PhoenixOperationResult { Succeeded = false, Message = "请先登录" };
        }

        try
        {
            return await _apiClient.SetReplyLikeAsync(target, replyId, active, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(
                ex,
                $"设置回复点赞失败: kind={target.Kind}, replyId={replyId}, active={active}"
            );
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<PhoenixOperationResult> DeleteCommentAsync(
        CommentTarget target,
        string commentId,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(commentId);

        if (!_authService.IsAuthenticated)
        {
            return new PhoenixOperationResult { Succeeded = false, Message = "请先登录" };
        }

        try
        {
            return await _apiClient.DeleteCommentAsync(target, commentId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"删除评论失败: kind={target.Kind}, commentId={commentId}");
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<PhoenixOperationResult> DeleteReplyAsync(
        CommentTarget target,
        string replyId,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(replyId);

        if (!_authService.IsAuthenticated)
        {
            return new PhoenixOperationResult { Succeeded = false, Message = "请先登录" };
        }

        try
        {
            return await _apiClient.DeleteReplyAsync(target, replyId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"删除回复失败: kind={target.Kind}, replyId={replyId}");
            throw;
        }
    }

    private void EnsureAuthenticated()
    {
        if (!_authService.IsAuthenticated)
        {
            throw new InvalidOperationException("请先登录");
        }
    }
}
