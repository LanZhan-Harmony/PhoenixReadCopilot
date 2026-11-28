using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.ViewModels.Components;

/// <summary>
/// 用户/演职员搜索分区详情视图模型.
/// </summary>
internal sealed partial class UserSearchSectionDetailViewModel(
    ISearchService searchService,
    DispatcherQueue dispatcherQueue,
    ILogger<UserSearchSectionDetailViewModel> logger
) : SearchSectionDetailViewModelBase<UserItemViewModel>(searchService, dispatcherQueue, logger)
{
    public override SearchSectionType SectionType => SearchSectionType.User;

    protected override string GetItemKey(UserItemViewModel item) => item.Id;

    protected override async Task<(
        IReadOnlyList<UserItemViewModel> Items,
        int NextOffset,
        bool HasMore,
        string SearchId,
        string Passback
    )> FetchPageAsync(string keyword, int offset, string? searchId, string? passback)
    {
        SearchPage<User> page = await SearchService.SearchUsersAsync(
            keyword,
            offset,
            20,
            searchId,
            passback
        );
        return (
            [.. page.Items.Select(u => new UserItemViewModel(u))],
            page.NextOffset,
            page.HasMore,
            page.SearchId,
            page.Passback
        );
    }
}
