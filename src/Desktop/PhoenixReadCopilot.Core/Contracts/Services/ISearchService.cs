using PhoenixReadApi;
using CoreHotSearchItem = PhoenixReadCopilot.Core.Models.Search.HotSearchItem;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 搜索服务契约（支持短剧、视频、讨论、小说、用户、听书 6 路强类型搜索及热搜/联想/本地历史）.
/// </summary>
public interface ISearchService
{
    /// <summary>
    /// 搜索历史记录发生变更时触发.
    /// </summary>
    event EventHandler? SearchHistoryChanged;

    /// <summary>
    /// 搜索短剧剧集.
    /// </summary>
    Task<SearchPage<Drama>> SearchDramasAsync(
        string keyword,
        int offset = 0,
        int count = 20,
        string? searchId = null,
        string? passback = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 搜索视频内容（视频合集或独立短视频联合类型）.
    /// </summary>
    Task<SearchPage<VideoSearchItem>> SearchVideosAsync(
        string keyword,
        int offset = 0,
        int count = 20,
        string? searchId = null,
        string? passback = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 搜索图文讨论帖子.
    /// </summary>
    Task<SearchPage<Post>> SearchDiscussionsAsync(
        string keyword,
        int offset = 0,
        int count = 20,
        string? searchId = null,
        string? passback = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 搜索书籍内容（小说、漫画、有声听书联合类型）.
    /// </summary>
    Task<SearchPage<BookSearchItem>> SearchBooksAsync(
        string keyword,
        int offset = 0,
        int count = 20,
        string? searchId = null,
        string? passback = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 搜索演职人员与红果创作者用户.
    /// </summary>
    Task<SearchPage<User>> SearchUsersAsync(
        string keyword,
        int offset = 0,
        int count = 20,
        string? searchId = null,
        string? passback = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 搜索有声听书作品.
    /// </summary>
    Task<SearchPage<Audiobook>> SearchAudiobooksAsync(
        string keyword,
        int offset = 0,
        int count = 20,
        string? searchId = null,
        string? passback = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取搜索建议/联想词.
    /// </summary>
    Task<IReadOnlyList<SearchSuggestion>> GetSuggestionsAsync(
        string keyword,
        int maxResults = 8,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取热搜榜单与热门推荐短剧（已映射为 UI 热搜模型）.
    /// </summary>
    Task<IReadOnlyList<CoreHotSearchItem>> GetHotSearchesAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 获取原始完整热搜数据（包含所有榜单与猜你想搜）.
    /// </summary>
    Task<HotSearch> GetRawHotSearchAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取本地保存的搜索历史记录（按时间倒序排列）.
    /// </summary>
    Task<IReadOnlyList<string>> GetSearchHistoryAsync(
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 添加一条搜索历史记录（若已存在则移至最前）.
    /// </summary>
    Task AddSearchHistoryAsync(string keyword, CancellationToken cancellationToken = default);

    /// <summary>
    /// 移除指定的单条搜索历史记录.
    /// </summary>
    Task RemoveSearchHistoryAsync(string keyword, CancellationToken cancellationToken = default);

    /// <summary>
    /// 清空所有搜索历史记录.
    /// </summary>
    Task ClearSearchHistoryAsync(CancellationToken cancellationToken = default);
}
