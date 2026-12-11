using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 用户空间业务服务实现.
/// </summary>
public sealed class UserService(
    PhoenixReadApiClient apiClient,
    ISettingsService settingsService,
    ILogger<UserService> logger
) : IUserService
{
    private readonly PhoenixReadApiClient _apiClient = apiClient;
    private readonly ISettingsService _settingsService = settingsService;
    private readonly ILogger<UserService> _logger = logger;

    /// <inheritdoc/>
    public async Task<UserProfile> GetUserProfileAsync(
        string userId,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            return await _apiClient.GetUserProfileAsync(userId, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "获取用户主页资料失败: {UserId}", userId);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<UserProfile> GetUserProfileAsync(
        DramaCredit credit,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            return await _apiClient.GetUserProfileAsync(credit, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "根据署名获取用户主页资料失败: {UserId}", credit.User?.Id);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<UserWorkPage> GetUserWorksAsync(
        string userId,
        UserWorksQuery query,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            UserWorkPage page = await _apiClient.GetUserWorksAsync(
                userId,
                query,
                cancellationToken
            );
            page = await HydrateUserWorksDramasAsync(page, query.SubTab, cancellationToken);
            return AiContentFilterHelper.Filter(page, _settingsService);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "FetchUserWorksFailedLog".GetLocalized(), userId, query.SubTab);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<DramaPage> GetUserFavoritesAsync(
        string userId,
        int count = 18,
        int offset = 0,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            DramaPage page = await _apiClient.GetUserFavoritesAsync(
                userId,
                offset: offset,
                count: count,
                cancellationToken: cancellationToken
            );
            return AiContentFilterHelper.Filter(page, _settingsService);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "获取用户收藏失败: {UserId}", userId);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<LikePage> GetUserLikesAsync(
        string userId,
        int count = 18,
        int offset = 0,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            LikePage page = await _apiClient.GetUserLikesAsync(
                userId,
                offset: offset,
                count: count,
                cancellationToken: cancellationToken
            );
            return AiContentFilterHelper.Filter(page, _settingsService);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "获取用户点赞失败: {UserId}", userId);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<CirclePage> GetUserCircleAsync(
        string userId,
        int count = 18,
        string cursor = "",
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            CirclePage page = await _apiClient.GetUserCircleAsync(
                userId,
                cursor: cursor,
                count: count,
                cancellationToken: cancellationToken
            );
            return AiContentFilterHelper.Filter(page, _settingsService);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "获取用户红果圈失败: {UserId}", userId);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<UserRelationPage> GetUserFollowingsAsync(
        string userId,
        string cursor = "",
        int count = 20,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            return await _apiClient.GetUserFollowingsAsync(
                userId,
                cursor,
                count,
                cancellationToken
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "获取用户关注列表失败: {UserId}", userId);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<UserRelationPage> GetUserFollowersAsync(
        string userId,
        string cursor = "",
        int count = 20,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            return await _apiClient.GetUserFollowersAsync(userId, cursor, count, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "获取用户粉丝列表失败: {UserId}", userId);
            throw;
        }
    }

    private async Task<UserWorkPage> HydrateUserWorksDramasAsync(
        UserWorkPage page,
        UserWorkSubTab subTab,
        CancellationToken ct
    )
    {
        if (subTab == UserWorkSubTab.Reservation || page.Items is not { Count: > 0 })
        {
            return page;
        }

        List<string> dramaIds =
        [
            .. page
                .Items.Select(static i => i.Value is Drama d ? d.Id : string.Empty)
                .Where(static id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.Ordinal),
        ];
        if (dramaIds.Count == 0)
        {
            return page;
        }

        Dictionary<string, Drama> detailMap = [with(StringComparer.Ordinal)];
        try
        {
            foreach (string[] chunk in dramaIds.Chunk(50))
            {
                IReadOnlyList<Drama> details = await _apiClient.GetBatchDramaDetailsAsync(
                    chunk,
                    ct
                );
                foreach (Drama d in details)
                {
                    if (!string.IsNullOrWhiteSpace(d.Id))
                    {
                        detailMap[d.Id] = d;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "补全用户作品短剧详情失败");
            return page;
        }

        if (detailMap.Count == 0)
        {
            return page;
        }

        List<UserWork> hydrated = [with(page.Items.Count)];
        foreach (UserWork work in page.Items)
        {
            if (work.Value is Drama orig && detailMap.TryGetValue(orig.Id, out Drama? full))
            {
                hydrated.Add(
                    new Drama
                    {
                        Id = orig.Id,
                        Title = !string.IsNullOrWhiteSpace(full.Title) ? full.Title : orig.Title,
                        Description = !string.IsNullOrWhiteSpace(full.Description)
                            ? full.Description
                            : orig.Description,
                        CoverUrl = !string.IsNullOrWhiteSpace(full.CoverUrl)
                            ? full.CoverUrl
                            : orig.CoverUrl,
                        Credits = full.Credits.Count > 0 ? full.Credits : orig.Credits,
                        Category = !string.IsNullOrWhiteSpace(full.Category)
                            ? full.Category
                            : orig.Category,
                        Tags = full.Tags.Count > 0 ? full.Tags : orig.Tags,
                        Remark = !string.IsNullOrWhiteSpace(full.Remark)
                            ? full.Remark
                            : orig.Remark,
                        Status = full.Status != ReleaseStatus.Unknown ? full.Status : orig.Status,
                        EpisodeCount =
                            full.EpisodeCount > 0 ? full.EpisodeCount : orig.EpisodeCount,
                        OnlineDate = !string.IsNullOrWhiteSpace(full.OnlineDate)
                            ? full.OnlineDate
                            : orig.OnlineDate,
                        CreatedAtUnixSeconds =
                            full.CreatedAtUnixSeconds > 0
                                ? full.CreatedAtUnixSeconds
                                : orig.CreatedAtUnixSeconds,
                        Score = full.Score > 0 ? full.Score : orig.Score,
                        Heat = full.Heat > 0 ? full.Heat : orig.Heat,
                        PlayCount = full.PlayCount > 0 ? full.PlayCount : orig.PlayCount,
                        LikeCount = full.LikeCount > 0 ? full.LikeCount : orig.LikeCount,
                        FavoriteCount =
                            full.FavoriteCount > 0 ? full.FavoriteCount : orig.FavoriteCount,
                        IsAiGenerated = full.IsAiGenerated || orig.IsAiGenerated,
                        TrailerVideoIds =
                            full.TrailerVideoIds.Count > 0
                                ? full.TrailerVideoIds
                                : orig.TrailerVideoIds,
                    }
                );
            }
            else
            {
                hydrated.Add(work);
            }
        }

        return new UserWorkPage
        {
            Items = hydrated,
            Cursor = page.Cursor,
            HasMore = page.HasMore,
            Total = page.Total,
        };
    }
}
