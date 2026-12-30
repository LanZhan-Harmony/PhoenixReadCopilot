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
/// 小说发现页侧边栏分区项视图模型（固定“推荐”项或动态排行榜一级分类）.
/// </summary>
internal sealed class NovelDiscoverSectionItemViewModel(
    string id,
    string title,
    NovelLeaderboardCategory? category = null,
    bool isRecommend = false,
    NovelDiscoverPageViewModel? pageViewModel = null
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
    /// 小说排行榜一级分类（推荐分区时为 null）.
    /// </summary>
    public NovelLeaderboardCategory? Category { get; } = category;

    /// <summary>
    /// 是否为推荐分区.
    /// </summary>
    public bool IsRecommend { get; } = isRecommend;

    /// <summary>
    /// 所属页面视图模型.
    /// </summary>
    public NovelDiscoverPageViewModel? PageViewModel { get; set; } = pageViewModel;

    /// <inheritdoc/>
    public override bool Equals(object? obj) =>
        obj is NovelDiscoverSectionItemViewModel other
        && IsRecommend == other.IsRecommend
        && string.Equals(Id, other.Id, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override int GetHashCode() =>
        HashCode.Combine(IsRecommend, StringComparer.Ordinal.GetHashCode(Id));
}

/// <summary>
/// 小说发现页与排行榜卡片视图模型.
/// </summary>
internal sealed partial class NovelDiscoverItemViewModel : ViewModelBase
{
    public Novel Data { get; }
    public string Id { get; }
    public string Title { get; }
    public Uri? CoverUri { get; }
    public string AuthorName { get; }
    public string BadgeText { get; }
    public string Tag { get; }
    public double Score { get; }
    public int Rank { get; }
    public string? RankText => Rank > 0 ? $"TOP {Rank}" : null;

    public NovelDiscoverItemViewModel(Novel novel, int rank = 0)
    {
        Data = novel;
        Id = novel.Id;
        Rank = rank;
        Title = !string.IsNullOrWhiteSpace(novel.Title) ? novel.Title : novel.ShortTitle;
        CoverUri = UriHelper.TryCreateAbsolute(novel.CoverUrl);
        AuthorName = novel.Author.Name;
        Score = novel.Score;
        Tag = !string.IsNullOrWhiteSpace(novel.Category)
            ? novel.Category
            : (novel.Tags.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? string.Empty);
        BadgeText = HistoryProgressFormatter.FormatBookStatusBadge(
            novel.SerialCount,
            novel.StatusText,
            isComic: false,
            fallback: Resources.Novel
        );
    }

    [RelayCommand]
    private void Open()
    {
        if (!string.IsNullOrWhiteSpace(Data.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(Pages.Overlay.NovelPage),
                NovelNavigationArgs.FromNovel(Data)
            );
        }
    }

    [RelayCommand]
    private void ReadIncognito()
    {
        if (!string.IsNullOrWhiteSpace(Data.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(Pages.Overlay.NovelPage),
                NovelNavigationArgs.FromNovel(Data, isIncognito: true)
            );
        }
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (!string.IsNullOrWhiteSpace(Data.Id))
        {
            StandaloneWindow.OpenNovel(NovelNavigationArgs.FromNovel(Data));
        }
    }

    [RelayCommand]
    private Task AddToViewLaterAsync() =>
        ItemServices.AddToViewLaterAsync(
            new BookHistoryItem(Data),
            ViewLaterType.Book,
            Ioc.Default.GetRequiredService<ILogger<NovelDiscoverItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Id, Title, CoverUri, PinType.Book);
}
