using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.Search;
using PhoenixReadCopilot.Core.Models.Settings;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;
using ZLogger;
using HotSearchItem = PhoenixReadCopilot.Core.Models.Search.HotSearchItem;

namespace PhoenixReadCopilot.ViewModels.Components;

/// <summary>
/// 搜索视图模型.
/// </summary>
internal sealed partial class SearchBoxViewModel : ViewModelBase
{
    private readonly ISearchService _searchService;
    private readonly ILogger<SearchBoxViewModel> _logger;
    private readonly INavigationService _navigationService;
    private readonly AppSettings _settings;
    private CancellationTokenSource? _cancellationTokenSource;
    private string _extraRegionId = string.Empty;
    private string _extraRegionName = string.Empty;

    [ObservableProperty]
    public partial string Keyword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PlaceholderText { get; set; } = Resources.OnlineSearchTip;

    /// <summary>
    /// 搜索建议.
    /// </summary>
    public ObservableCollection<SearchSuggestItemViewModel> Suggestion { get; } = [];

    /// <summary>
    /// 热搜列表.
    /// </summary>
    public ObservableCollection<HotSearchItem> HotSearchItems { get; } = [];

    public SearchBoxViewModel(
        ISearchService searchService,
        INavigationService navigationService,
        ISettingsService settingsService,
        ILogger<SearchBoxViewModel> logger
    )
    {
        _searchService = searchService;
        _navigationService = navigationService;
        _settings = settingsService.Settings;
        _logger = logger;
        _navigationService.SubPageStatusChanged += OnSubPageStatusChanged;
        UpdateExtraRegionFromNavigation();
    }

    private void OnSubPageStatusChanged(object? sender, EventArgs e) =>
        UpdateExtraRegionFromNavigation();

    private void UpdateExtraRegionFromNavigation()
    {
        if (_navigationService.IsUserSpacePage)
        {
            SetExtraRegion("space", Resources.UserSpace);
        }
        else if (!string.IsNullOrEmpty(_extraRegionId))
        {
            SetExtraRegion(string.Empty, string.Empty);
            Keyword = string.Empty;
        }
    }

    /// <summary>
    /// 设置附加搜索区域（用于在特殊页面进行局部搜索）.
    /// </summary>
    public void SetExtraRegion(string regionId, string regionName)
    {
        _extraRegionId = regionId;
        _extraRegionName = regionName;
        PlaceholderText = string.IsNullOrEmpty(regionId)
            ? Resources.OnlineSearchTip
            : Resources.SpaceSearchTip;
    }

    public async Task ReloadSuggestionsAsync()
    {
        TryCancelSuggest();

        string trimmed = Keyword.Trim();
        if (!string.IsNullOrEmpty(_extraRegionId))
        {
            Suggestion.Clear();
            if (!string.IsNullOrEmpty(trimmed))
            {
                Suggestion.Add(
                    new SearchSuggestItemViewModel(_extraRegionId, _extraRegionName)
                    {
                        SearchContent = trimmed,
                        Keyword = trimmed,
                    }
                );
            }

            IReadOnlyList<string> localMatches = _navigationService.GetRegionSearchSuggestions(
                trimmed,
                maxResults: 8
            );
            foreach (string match in localMatches)
            {
                if (!string.Equals(match, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    Suggestion.Add(new(match));
                }
            }

            if (Suggestion.Count == 0)
            {
                Suggestion.Add(new(_extraRegionId, _extraRegionName));
            }

            return;
        }

        if (string.IsNullOrEmpty(trimmed))
        {
            Suggestion.Clear();
            if (_settings.ShowSearchRecommend)
            {
                try
                {
                    IReadOnlyList<string> history = await _searchService.GetSearchHistoryAsync();
                    foreach (string item in history.Take(8))
                    {
                        Suggestion.Add(new(item));
                    }
                }
                catch (Exception ex)
                {
                    _logger.ZLogWarning(ex, $"尝试获取搜索历史时失败.");
                }
            }
        }
        else
        {
            try
            {
                Suggestion.Clear();
                _cancellationTokenSource = new CancellationTokenSource();
                IReadOnlyList<SearchSuggestion> suggests = await _searchService.GetSuggestionsAsync(
                    trimmed,
                    maxResults: 8,
                    _cancellationTokenSource.Token
                );

                if (suggests is not null)
                {
                    foreach (SearchSuggestion item in suggests)
                    {
                        Suggestion.Add(new(item.Name));
                    }
                }
            }
            catch (TaskCanceledException)
            {
                // Ignore cancellation
            }
            catch (Exception ex)
            {
                _logger.ZLogError(ex, $"尝试加载搜索建议时出错.");
            }
        }
    }

    public void TryCancelSuggest()
    {
        if (_cancellationTokenSource is not null)
        {
            _cancellationTokenSource.Cancel();
            _cancellationTokenSource.Dispose();
            _cancellationTokenSource = null;
        }
    }

    /// <summary>
    /// 根据关键词直接执行搜索.
    /// </summary>
    public void Search(string keyword)
    {
        if (string.IsNullOrEmpty(keyword))
        {
            return;
        }

        SearchSuggestItemViewModel vm = !string.IsNullOrEmpty(_extraRegionId)
            ? new SearchSuggestItemViewModel(_extraRegionId, _extraRegionName)
            {
                SearchContent = keyword,
                Keyword = keyword,
            }
            : new SearchSuggestItemViewModel(new SearchSuggestItem(keyword, keyword));
        Search(vm);
    }

    public void Search(SearchSuggestItemViewModel vm)
    {
        string keyword = vm.Keyword;
        if (string.IsNullOrEmpty(keyword))
        {
            return;
        }

        bool useRegion =
            (!string.IsNullOrEmpty(vm.RegionId) && vm.RegionId != "global")
            || (!string.IsNullOrEmpty(_extraRegionId) && vm.RegionId != "global");

        if (useRegion)
        {
            _navigationService.SearchInRegion(keyword);
        }
        else
        {
            _ = _searchService.AddSearchHistoryAsync(keyword);
            _navigationService.Search(keyword);
        }
    }
}
