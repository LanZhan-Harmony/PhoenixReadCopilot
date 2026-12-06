using CommunityToolkit.Mvvm.Input;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Helpers;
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
    public string AuthorAvatarUrl => Data.Author.AvatarUrl;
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
/// 书籍（小说与漫画）搜索结果卡片视图模型（仅展示，点击弹出不支持提示）.
/// </summary>
internal sealed partial class SearchBookItemViewModel : ViewModelBase
{
    public string Id { get; }
    public bool IsComic { get; }
    public string Title { get; }
    public Uri? CoverUri { get; }
    public string Author { get; }
    public string BadgeText { get; }
    public string StatusText { get; }

    public SearchBookItemViewModel(Novel novel)
    {
        Id = novel.Id;
        IsComic = false;
        Title = !string.IsNullOrWhiteSpace(novel.Title) ? novel.Title : novel.ShortTitle;
        CoverUri = UriHelper.TryCreateAbsolute(novel.CoverUrl);
        Author = novel.Author;
        BadgeText = Resources.Novel;
        StatusText = !string.IsNullOrWhiteSpace(novel.StatusText)
            ? novel.StatusText
            : (
                novel.SerialCount > 0
                    ? FormatHelper.FormatPlural(
                        novel.SerialCount,
                        Resources.ChapterCountSingularFormat,
                        Resources.ChapterCountFormat
                    )
                    : Resources.Novel
            );
    }

    public SearchBookItemViewModel(Comic comic)
    {
        Id = comic.Id;
        IsComic = true;
        Title = !string.IsNullOrWhiteSpace(comic.Title) ? comic.Title : comic.ShortTitle;
        CoverUri = UriHelper.TryCreateAbsolute(comic.CoverUrl);
        Author = comic.Author;
        BadgeText = Resources.Comic;
        StatusText = !string.IsNullOrWhiteSpace(comic.StatusText)
            ? comic.StatusText
            : (
                comic.SerialCount > 0
                    ? FormatHelper.FormatPlural(
                        comic.SerialCount,
                        Resources.ComicEpisodeCountSingularFormat,
                        Resources.ComicEpisodeCountFormat
                    )
                    : Resources.Comic
            );
    }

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
/// 有声听书搜索结果卡片视图模型（仅展示，点击弹出不支持提示）.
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
            : (
                Data.SerialCount > 0
                    ? FormatHelper.FormatPlural(
                        Data.SerialCount,
                        Resources.EpisodeCountCompactSingularFormat,
                        Resources.EpisodeCountCompactFormat
                    )
                    : Resources.Audiobook
            );

    [RelayCommand]
    private void Open()
    {
        ItemServices.Notification.ShowInAppNotification(
            Resources.UnsupportedContentTip,
            NotificationType.Information
        );
    }
}
