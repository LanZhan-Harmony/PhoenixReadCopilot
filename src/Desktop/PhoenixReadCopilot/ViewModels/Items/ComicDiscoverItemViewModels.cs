using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.ViewModels.View;
using PhoenixReadCopilot.Windows;
using Resources = PhoenixReadCopilot.Strings.Resources;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 漫画发现页侧边栏分区项视图模型（固定“榜单”项或动态热门推荐分类）.
/// </summary>
internal sealed class ComicDiscoverSectionItemViewModel(
    string id,
    string title,
    ComicHotCategory? category = null,
    bool isLeaderboard = false,
    ComicDiscoverPageViewModel? pageViewModel = null
) : ViewModelBase
{
    /// <summary>
    /// 分区唯一标识.
    /// </summary>
    public string Id { get; } = id;

    /// <summary>
    /// 分区显示名称.
    /// </summary>
    public string Title { get; } = title;

    /// <summary>
    /// 漫画热门推荐分类（榜单分区时为 null）.
    /// </summary>
    public ComicHotCategory? Category { get; } = category;

    /// <summary>
    /// 是否为排行榜分区.
    /// </summary>
    public bool IsLeaderboard { get; } = isLeaderboard;

    /// <summary>
    /// 所属页面视图模型.
    /// </summary>
    public ComicDiscoverPageViewModel? PageViewModel { get; set; } = pageViewModel;

    /// <inheritdoc/>
    public override bool Equals(object? obj) =>
        obj is ComicDiscoverSectionItemViewModel other
        && IsLeaderboard == other.IsLeaderboard
        && string.Equals(Id, other.Id, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override int GetHashCode() =>
        HashCode.Combine(IsLeaderboard, StringComparer.Ordinal.GetHashCode(Id));
}

/// <summary>
/// 漫画发现页与排行榜卡片视图模型.
/// </summary>
internal sealed partial class ComicDiscoverItemViewModel : ViewModelBase
{
    public Comic Data { get; }
    public string Id { get; }
    public string Title { get; }
    public Uri? CoverUri { get; }
    public string AuthorName { get; }
    public string BadgeText { get; }
    public string Tag { get; }
    public double Score { get; }
    public int Rank { get; }
    public string? RankText => Rank > 0 ? $"TOP {Rank}" : null;

    public ComicDiscoverItemViewModel(Comic comic, int rank = 0)
    {
        Data = comic;
        Id = comic.Id;
        Rank = rank;
        Title = !string.IsNullOrWhiteSpace(comic.Title) ? comic.Title : comic.ShortTitle;
        CoverUri = UriHelper.TryCreateAbsolute(comic.CoverUrl);
        AuthorName = comic.Author.Name;
        Score = comic.Score;
        Tag = !string.IsNullOrWhiteSpace(comic.Category)
            ? comic.Category
            : (comic.Tags.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? string.Empty);
        BadgeText = HistoryProgressFormatter.FormatBookStatusBadge(
            comic.ChapterCount,
            comic.StatusText,
            isComic: true,
            fallback: Resources.Comic
        );
    }

    [RelayCommand]
    private void Open()
    {
        if (!string.IsNullOrWhiteSpace(Data.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(ComicPage),
                ComicNavigationArgs.FromComic(Data)
            );
        }
    }

    [RelayCommand]
    private void ReadIncognito()
    {
        if (!string.IsNullOrWhiteSpace(Data.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(ComicPage),
                ComicNavigationArgs.FromComic(Data, isIncognito: true)
            );
        }
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (!string.IsNullOrWhiteSpace(Data.Id))
        {
            StandaloneWindow.OpenComic(ComicNavigationArgs.FromComic(Data));
        }
    }

    [RelayCommand]
    private Task AddToViewLaterAsync() =>
        ItemServices.AddToViewLaterAsync(
            new BookHistoryItem(Data),
            ViewLaterType.Book,
            Ioc.Default.GetRequiredService<ILogger<ComicDiscoverItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Id, Title, CoverUri, PinType.Book);
}
