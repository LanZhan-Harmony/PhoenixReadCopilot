using PhoenixReadApi;
using PhoenixReadCopilot.Contracts.ViewModels;
using PhoenixReadCopilot.ViewModels.View;
using Symbol = FluentIcons.Common.Symbol;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 榜单区块项视图模型（动态一级分类或演员榜）.
/// </summary>
internal sealed class RankSectionItemViewModel(
    Symbol symbol,
    string title,
    string id,
    ShortDramaLeaderboardCategory? category = null,
    bool isActorLeaderboard = false,
    RankPageViewModel? pageViewModel = null
) : ViewModelBase, IRankSectionItemViewModel
{
    /// <summary>
    /// 图标.
    /// </summary>
    public Symbol Icon { get; init; } = symbol;

    /// <summary>
    /// 标题.
    /// </summary>
    public string Title { get; init; } = title;

    /// <summary>
    /// 分类或固定区块唯一标识.
    /// </summary>
    public string Id { get; init; } = id;

    /// <summary>
    /// 短剧排行榜一级分类（如果是短剧榜单）.
    /// </summary>
    public ShortDramaLeaderboardCategory? Category { get; init; } = category;

    /// <summary>
    /// 是否为演员榜单.
    /// </summary>
    public bool IsActorLeaderboard { get; init; } = isActorLeaderboard;

    /// <summary>
    /// 所属榜单页面视图模型.
    /// </summary>
    public RankPageViewModel? PageViewModel { get; set; } = pageViewModel;

    /// <inheritdoc/>
    public override bool Equals(object? obj) =>
        obj is RankSectionItemViewModel model
        && IsActorLeaderboard == model.IsActorLeaderboard
        && string.Equals(Id, model.Id, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override int GetHashCode() =>
        HashCode.Combine(IsActorLeaderboard, StringComparer.Ordinal.GetHashCode(Id));
}
