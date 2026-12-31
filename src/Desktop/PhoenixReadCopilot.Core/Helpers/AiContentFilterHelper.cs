using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;

namespace PhoenixReadCopilot.Core.Helpers;

/// <summary>
/// AI 生成内容过滤辅助类（统一处理集合、联合类型及分页结果）.
/// </summary>
public static class AiContentFilterHelper
{
    private static bool ShouldFilter(ISettingsService settingsService) =>
        settingsService.Settings.HideAiGeneratedContent;

    public static bool IsAllowed(Drama drama) => !drama.IsAiGenerated;

    public static bool IsAllowed(VideoAlbum album) => !album.IsAiGenerated;

    public static bool IsAllowed(ShortVideo video) => !video.IsAiGenerated;

    public static bool IsAllowed(DailyReleaseItem item) => !item.Drama.IsAiGenerated;

    public static bool IsAllowed(ComprehensiveDiscoverItem item) =>
        item.Value switch
        {
            Drama d => !d.IsAiGenerated,
            VideoAlbum va => !va.IsAiGenerated,
            ShortVideo sv => !sv.IsAiGenerated,
            _ => true,
        };

    public static bool IsAllowed(VideoSearchItem item) =>
        item.Value switch
        {
            VideoAlbum va => !va.IsAiGenerated,
            ShortVideo sv => !sv.IsAiGenerated,
            _ => true,
        };

    public static bool IsAllowed(ComprehensiveSearchItem item) =>
        item.Value switch
        {
            Drama d => !d.IsAiGenerated,
            VideoAlbum va => !va.IsAiGenerated,
            ShortVideo sv => !sv.IsAiGenerated,
            _ => true,
        };

    public static bool IsAllowed(RecommendationFeedItem item) =>
        item.Value switch
        {
            Drama d => !d.IsAiGenerated,
            _ => true,
        };

    public static bool IsAllowed(RelatedWorkItem item) =>
        item.Value switch
        {
            Drama d => !d.IsAiGenerated,
            _ => true,
        };

    public static bool IsAllowed(UserWork item) =>
        item.Value switch
        {
            Drama d => !d.IsAiGenerated,
            VideoAlbum va => !va.IsAiGenerated,
            ShortVideo sv => !sv.IsAiGenerated,
            _ => true,
        };

    public static bool IsAllowed(CircleItem item) =>
        item.Value switch
        {
            ShortVideo sv => !sv.IsAiGenerated,
            _ => true,
        };

    public static bool IsAllowed(CommunityDiscoverItem item) =>
        item.Value switch
        {
            ShortVideo sv => !sv.IsAiGenerated,
            _ => true,
        };

    public static bool IsAllowed(LikeItem item) =>
        item.Target.Value switch
        {
            Drama d => !d.IsAiGenerated,
            VideoAlbum va => !va.IsAiGenerated,
            ShortVideo sv => !sv.IsAiGenerated,
            _ => true,
        };

    public static IReadOnlyList<T> FilterList<T>(
        IReadOnlyList<T> items,
        Func<T, bool> predicate,
        ISettingsService settingsService
    )
    {
        if (!ShouldFilter(settingsService) || items.Count == 0)
        {
            return items;
        }

        List<T>? filtered = null;
        for (int i = 0; i < items.Count; i++)
        {
            T item = items[i];
            if (!predicate(item))
            {
                if (filtered is null)
                {
                    filtered = [with(items.Count - 1)];
                    for (int j = 0; j < i; j++)
                    {
                        filtered.Add(items[j]);
                    }
                }
            }
            else
            {
                filtered?.Add(item);
            }
        }

        return filtered ?? items;
    }

    public static DiscoverPage<T> Filter<T>(
        DiscoverPage<T> page,
        Func<T, bool> predicate,
        ISettingsService settingsService
    )
    {
        IReadOnlyList<T> items = FilterList(page.Items, predicate, settingsService);
        return ReferenceEquals(items, page.Items)
            ? page
            : new DiscoverPage<T>
            {
                Items = items,
                Cursor = page.Cursor,
                HasMore = page.HasMore,
            };
    }

    public static NewDramaRecommendationPage Filter(
        NewDramaRecommendationPage page,
        ISettingsService settingsService
    )
    {
        IReadOnlyList<Drama> items = FilterList(page.Items, IsAllowed, settingsService);
        return ReferenceEquals(items, page.Items)
            ? page
            : new NewDramaRecommendationPage
            {
                Items = items,
                HasMore = page.HasMore,
                NextOffset = page.NextOffset,
                SessionId = page.SessionId,
            };
    }

    public static ShortDramaLeaderboardPage Filter(
        ShortDramaLeaderboardPage page,
        ISettingsService settingsService
    )
    {
        IReadOnlyList<Drama> items = FilterList(page.Items, IsAllowed, settingsService);
        return ReferenceEquals(items, page.Items)
            ? page
            : new ShortDramaLeaderboardPage
            {
                Items = items,
                BoardTitle = page.BoardTitle,
                HasMore = page.HasMore,
                NextOffset = page.NextOffset,
                SessionId = page.SessionId,
            };
    }

    public static DailyReleasePage Filter(DailyReleasePage page, ISettingsService settingsService)
    {
        IReadOnlyList<DailyReleaseItem> items = FilterList(page.Items, IsAllowed, settingsService);
        return ReferenceEquals(items, page.Items)
            ? page
            : new DailyReleasePage
            {
                Date = page.Date,
                AvailableDates = page.AvailableDates,
                Items = items,
                NextOffset = page.NextOffset,
                HasMore = page.HasMore,
                SessionId = page.SessionId,
            };
    }

    public static ShortDramaFilterPage Filter(
        ShortDramaFilterPage page,
        ISettingsService settingsService
    )
    {
        IReadOnlyList<Drama> items = FilterList(page.Items, IsAllowed, settingsService);
        return ReferenceEquals(items, page.Items)
            ? page
            : new ShortDramaFilterPage
            {
                Items = items,
                NextOffset = page.NextOffset,
                HasMore = page.HasMore,
                SessionId = page.SessionId,
            };
    }

    public static SearchPage<T> Filter<T>(
        SearchPage<T> page,
        Func<T, bool> predicate,
        ISettingsService settingsService
    )
    {
        IReadOnlyList<T> items = FilterList(page.Items, predicate, settingsService);
        return ReferenceEquals(items, page.Items)
            ? page
            : new SearchPage<T>
            {
                Items = items,
                Total = page.Total,
                NextOffset = page.NextOffset,
                HasMore = page.HasMore,
                SearchId = page.SearchId,
                Passback = page.Passback,
                IsLimited = page.IsLimited,
                Warning = page.Warning,
            };
    }

    public static RecommendationFeedPage Filter(
        RecommendationFeedPage page,
        ISettingsService settingsService
    )
    {
        IReadOnlyList<RecommendationFeedItem> items = FilterList(
            page.Items,
            IsAllowed,
            settingsService
        );
        return ReferenceEquals(items, page.Items)
            ? page
            : new RecommendationFeedPage
            {
                Title = page.Title,
                CellId = page.CellId,
                SessionId = page.SessionId,
                NextOffset = page.NextOffset,
                HasMore = page.HasMore,
                Items = items,
            };
    }

    public static Drama? Filter(Drama? drama, ISettingsService settingsService) =>
        drama is not null && ShouldFilter(settingsService) && drama.IsAiGenerated ? null : drama;

    public static UserWorkPage Filter(UserWorkPage page, ISettingsService settingsService)
    {
        IReadOnlyList<UserWork> items = FilterList(page.Items, IsAllowed, settingsService);
        return ReferenceEquals(items, page.Items)
            ? page
            : new UserWorkPage
            {
                Items = items,
                Cursor = page.Cursor,
                HasMore = page.HasMore,
                Total = page.Total,
            };
    }

    public static DramaPage Filter(DramaPage page, ISettingsService settingsService)
    {
        IReadOnlyList<Drama> items = FilterList(page.Items, IsAllowed, settingsService);
        return ReferenceEquals(items, page.Items)
            ? page
            : new DramaPage
            {
                Items = items,
                Total = page.Total,
                NextOffset = page.NextOffset,
                HasMore = page.HasMore,
            };
    }

    public static LikePage Filter(LikePage page, ISettingsService settingsService)
    {
        IReadOnlyList<LikeItem> items = FilterList(page.Items, IsAllowed, settingsService);
        return ReferenceEquals(items, page.Items)
            ? page
            : new LikePage
            {
                Items = items,
                Total = page.Total,
                NextOffset = page.NextOffset,
                HasMore = page.HasMore,
            };
    }

    public static CirclePage Filter(CirclePage page, ISettingsService settingsService)
    {
        IReadOnlyList<CircleItem> items = FilterList(page.Items, IsAllowed, settingsService);
        return ReferenceEquals(items, page.Items)
            ? page
            : new CirclePage
            {
                Items = items,
                Cursor = page.Cursor,
                HasMore = page.HasMore,
                Total = page.Total,
            };
    }
}
