using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadCopilot.Contracts.ViewModels;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Search;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Components;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 搜索页面视图模型（支持短剧、视频、讨论、用户、小说、听书 6 路搜索）.
/// </summary>
internal sealed partial class SearchPageViewModel(
    ISearchService searchService,
    ILogger<SearchPageViewModel> logger,
    ISettingsService settingsService,
    DispatcherQueue dispatcherQueue,
    ILoggerFactory loggerFactory
) : LayoutPageViewModelBase(settingsService)
{
    private readonly ISearchService _searchService = searchService;
    private readonly ILogger<SearchPageViewModel> _logger = logger;
    private readonly DispatcherQueue _dispatcherQueue = dispatcherQueue;
    private readonly ILoggerFactory _loggerFactory = loggerFactory;

    [ObservableProperty]
    public partial string Keyword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsSearching { get; set; }

    [ObservableProperty]
    public partial ISearchSectionDetailViewModel? SelectedSection { get; set; }

    /// <summary>
    /// 详情分区列表.
    /// </summary>
    [ObservableProperty]
    public partial List<ISearchSectionDetailViewModel>? Sections { get; set; }

    /// <summary>
    /// 分区初始化完成.
    /// </summary>
    public event EventHandler? SectionInitialized;

    /// <inheritdoc/>
    protected override string GetPageKey() => nameof(SearchPage);

    public void Search(string keyword) => _ = SearchAsync(keyword);

    public async Task SearchAsync(string keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword))
        {
            return;
        }

        if (keyword == Keyword && Sections is { Count: > 0 })
        {
            return;
        }

        Keyword = keyword;
        Sections = null;
        SelectedSection = null;

        try
        {
            IsSearching = true;

            VideoSearchSectionDetailViewModel dramaSection = new(
                _searchService,
                _dispatcherQueue,
                _loggerFactory.CreateLogger<VideoSearchSectionDetailViewModel>()
            );
            dramaSection.Initialize(keyword, new SearchPartition(0, Resources.Drama));

            ShortVideoSearchSectionDetailViewModel videoSection = new(
                _searchService,
                _dispatcherQueue,
                _loggerFactory.CreateLogger<ShortVideoSearchSectionDetailViewModel>()
            );
            videoSection.Initialize(keyword, new SearchPartition(1, Resources.VideoAndAlbum));

            DiscussionSearchSectionDetailViewModel discussionSection = new(
                _searchService,
                _dispatcherQueue,
                _loggerFactory.CreateLogger<DiscussionSearchSectionDetailViewModel>()
            );
            discussionSection.Initialize(keyword, new SearchPartition(2, Resources.Discussion));

            UserSearchSectionDetailViewModel userSection = new(
                _searchService,
                _dispatcherQueue,
                _loggerFactory.CreateLogger<UserSearchSectionDetailViewModel>()
            );
            userSection.Initialize(keyword, new SearchPartition(3, Resources.User));

            BookSearchSectionDetailViewModel bookSection = new(
                _searchService,
                _dispatcherQueue,
                _loggerFactory.CreateLogger<BookSearchSectionDetailViewModel>()
            );
            bookSection.Initialize(keyword, new SearchPartition(4, Resources.Book));

            AudiobookSearchSectionDetailViewModel audiobookSection = new(
                _searchService,
                _dispatcherQueue,
                _loggerFactory.CreateLogger<AudiobookSearchSectionDetailViewModel>()
            );
            audiobookSection.Initialize(keyword, new SearchPartition(5, Resources.Audiobook));

            Sections =
            [
                dramaSection,
                videoSection,
                discussionSection,
                userSection,
                bookSection,
                audiobookSection,
            ];

            ISearchSectionDetailViewModel targetSection = dramaSection;
            if (
                !string.IsNullOrEmpty(_settings.SearchPageLastSelectedSectionId)
                && Enum.TryParse<SearchSectionType>(
                    _settings.SearchPageLastSelectedSectionId,
                    out SearchSectionType lastSectionType
                )
            )
            {
                targetSection =
                    Sections.FirstOrDefault(s => s.SectionType == lastSectionType) ?? dramaSection;
            }

            SelectSection(targetSection);
            SectionInitialized?.Invoke(this, EventArgs.Empty);

            await targetSection.TryFirstLoadAsync();
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"尝试初始化搜索结果时失败.");
        }
        finally
        {
            IsSearching = false;
        }
    }

    /// <summary>
    /// 选择分区.
    /// </summary>
    public void SelectSection(ISearchSectionDetailViewModel? section)
    {
        if (section is null || section == SelectedSection)
        {
            return;
        }

        SelectedSection = section;
        _settings.SearchPageLastSelectedSectionId = section.SectionType.ToString();
        _ = section.TryFirstLoadAsync();
    }
}
