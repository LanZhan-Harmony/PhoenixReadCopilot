using CommunityToolkit.Mvvm.Input;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Strings;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 讨论/图文搜索结果卡片视图模型.
/// </summary>
internal sealed partial class SearchDiscussionItemViewModel(Post post) : ViewModelBase
{
    public Post Data { get; } = post;
    public string Id => Data.Id;
    public string Title => !string.IsNullOrWhiteSpace(Data.Title) ? Data.Title : Data.PureText;
    public Uri? CoverUri { get; } = UriHelper.TryCreateAbsolute(post.Images.FirstOrDefault()?.Url);
    public string AuthorName => Data.Author.Name;
    public long LikeCount => Data.LikeCount;

    [RelayCommand]
    private void Open()
    {
        if (!string.IsNullOrEmpty(Data.Id))
        {
            ItemServices.Navigation.NavigateToOver(typeof(ArticlePage), Data);
        }
    }
}

/// <summary>
/// 小说搜索与库条目卡片视图模型（仅展示，点击弹出不支持提示）.
/// </summary>
internal sealed partial class SearchNovelItemViewModel(Novel novel) : ViewModelBase
{
    public Novel Data { get; } = novel;
    public string Id => Data.Id;
    public string Title => !string.IsNullOrWhiteSpace(Data.Title) ? Data.Title : Data.ShortTitle;
    public Uri? CoverUri { get; } = UriHelper.TryCreateAbsolute(novel.CoverUrl);
    public string Author => Data.Author;
    public string StatusText =>
        !string.IsNullOrWhiteSpace(Data.StatusText)
            ? Data.StatusText
            : (Data.SerialCount > 0 ? $"{Data.SerialCount}章" : Resources.Novel);

    [RelayCommand]
    private void Open()
    {
        ItemServices.Notification.ShowInAppNotification(
            Resources.UnsupportedContentTip,
            NotificationType.Information
        );
    }
}

/// <summary>
/// 有声听书搜索与库条目卡片视图模型（仅展示，点击弹出不支持提示）.
/// </summary>
internal sealed partial class SearchAudiobookItemViewModel(Audiobook audiobook) : ViewModelBase
{
    public Audiobook Data { get; } = audiobook;
    public string Id => Data.Id;
    public string Title => Data.Title;
    public Uri? CoverUri { get; } = UriHelper.TryCreateAbsolute(audiobook.CoverUrl);
    public string Author => Data.Author;
    public string CategoryOrCount =>
        !string.IsNullOrWhiteSpace(Data.Category)
            ? Data.Category
            : (Data.SerialCount > 0 ? $"{Data.SerialCount}集" : Resources.Audiobook);

    [RelayCommand]
    private void Open()
    {
        ItemServices.Notification.ShowInAppNotification(
            Resources.UnsupportedContentTip,
            NotificationType.Information
        );
    }
}
