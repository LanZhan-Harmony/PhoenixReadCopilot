using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.ViewModels.Components;

/// <summary>
/// 短剧搜索分区详情视图模型.
/// </summary>
internal sealed partial class VideoSearchSectionDetailViewModel(
    ISearchService searchService,
    DispatcherQueue dispatcherQueue,
    ILogger<VideoSearchSectionDetailViewModel> logger
) : SearchSectionDetailViewModelBase<DramaItemViewModel>(searchService, dispatcherQueue, logger)
{
    public override SearchSectionType SectionType => SearchSectionType.Drama;

    protected override string GetItemKey(DramaItemViewModel item) => item.Drama.Id;

    protected override async Task<(
        IReadOnlyList<DramaItemViewModel> Items,
        int NextOffset,
        bool HasMore,
        string SearchId,
        string Passback
    )> FetchPageAsync(string keyword, int offset, string? searchId, string? passback)
    {
        SearchPage<Drama> page = await SearchService.SearchDramasAsync(
            keyword,
            offset,
            20,
            searchId,
            passback
        );
        return (
            [.. page.Items.Select(d => new DramaItemViewModel(d, VideoCardStyle.Search))],
            page.NextOffset,
            page.HasMore,
            page.SearchId,
            page.Passback
        );
    }
}
