using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.Windows;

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

    [RelayCommand]
    private void ViewIncognito()
    {
        if (!string.IsNullOrEmpty(Data.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(ArticlePage),
                ArticleNavigationArgs.FromPost(Data, isIncognito: true)
            );
        }
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (!string.IsNullOrEmpty(Data.Id))
        {
            StandaloneWindow.OpenArticle(ArticleNavigationArgs.FromPost(Data));
        }
    }

    [RelayCommand]
    private Task AddToViewLaterAsync() =>
        ItemServices.AddToViewLaterAsync(
            Data,
            ViewLaterType.Post,
            Ioc.Default.GetRequiredService<ILogger<SearchDiscussionItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Id, Title, CoverUri, PinType.Post);
}

/// <summary>
/// 书籍（小说与漫画）搜索结果卡片视图模型（仅展示，点击弹出不支持提示）.
/// </summary>
internal sealed partial class SearchBookItemViewModel : ViewModelBase
{
    public BookHistoryItem Data { get; }
    public string Id { get; }
    public bool IsComic { get; }
    public string Title { get; }
    public Uri? CoverUri { get; }
    public string AuthorName { get; }
    public string BadgeText { get; }
    public string Tag { get; }
    public double Score { get; }

    public SearchBookItemViewModel(Novel novel)
    {
        Data = new BookHistoryItem(novel);
        Id = novel.Id;
        IsComic = false;
        Title = !string.IsNullOrWhiteSpace(novel.Title) ? novel.Title : novel.ShortTitle;
        CoverUri = UriHelper.TryCreateAbsolute(novel.CoverUrl);
        AuthorName = novel.Author.Name;
        Score = novel.Score;
        Tag = novel.Tags.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? string.Empty;
        BadgeText = HistoryProgressFormatter.FormatBookStatusBadge(
            novel.SerialCount,
            novel.StatusText,
            isComic: false,
            fallback: Resources.Novel
        );
    }

    public SearchBookItemViewModel(Comic comic)
    {
        Data = new BookHistoryItem(comic);
        Id = comic.Id;
        IsComic = true;
        Title = !string.IsNullOrWhiteSpace(comic.Title) ? comic.Title : comic.ShortTitle;
        CoverUri = UriHelper.TryCreateAbsolute(comic.CoverUrl);
        AuthorName = comic.Author.Name;
        Score = comic.Score;
        Tag = comic.Tags.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? string.Empty;
        BadgeText = HistoryProgressFormatter.FormatBookStatusBadge(
            comic.SerialCount,
            comic.StatusText,
            isComic: true,
            fallback: Resources.Comic
        );
    }

    [RelayCommand]
    private void Open()
    {
        if (Data.Value is Novel novel && !string.IsNullOrWhiteSpace(novel.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(Pages.Overlay.NovelPage),
                NovelNavigationArgs.FromNovel(novel)
            );
            return;
        }

        if (Data.Value is Comic comic && !string.IsNullOrWhiteSpace(comic.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(ComicPage),
                ComicNavigationArgs.FromComic(comic)
            );
            return;
        }

        ItemServices.Notification.ShowInAppNotification(
            Resources.UnsupportedContentTip,
            NotificationType.Information
        );
    }

    [RelayCommand]
    private void ReadIncognito()
    {
        if (Data.Value is Novel novel && !string.IsNullOrWhiteSpace(novel.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(Pages.Overlay.NovelPage),
                NovelNavigationArgs.FromNovel(novel, isIncognito: true)
            );
            return;
        }

        if (Data.Value is Comic comic && !string.IsNullOrWhiteSpace(comic.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(ComicPage),
                ComicNavigationArgs.FromComic(comic, isIncognito: true)
            );
            return;
        }

        ItemServices.Notification.ShowInAppNotification(
            Resources.UnsupportedContentTip,
            NotificationType.Information
        );
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (Data.Value is Novel novel && !string.IsNullOrWhiteSpace(novel.Id))
        {
            StandaloneWindow.OpenNovel(NovelNavigationArgs.FromNovel(novel));
            return;
        }

        if (Data.Value is Comic comic && !string.IsNullOrWhiteSpace(comic.Id))
        {
            StandaloneWindow.OpenComic(ComicNavigationArgs.FromComic(comic));
            return;
        }

        ItemServices.Notification.ShowInAppNotification(
            Resources.UnsupportedContentTip,
            NotificationType.Information
        );
    }

    [RelayCommand]
    private Task AddToViewLaterAsync() =>
        ItemServices.AddToViewLaterAsync(
            Data,
            ViewLaterType.Book,
            Ioc.Default.GetRequiredService<ILogger<SearchBookItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Id, Title, CoverUri, PinType.Book);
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
    public string AuthorName => Data.Author.Name;
    public double Score => Data.Score;
    public string Tag =>
        !string.IsNullOrWhiteSpace(Data.Category)
            ? Data.Category
            : (Data.Tags.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? string.Empty);
    public string BadgeText =>
        HistoryProgressFormatter.FormatBookStatusBadge(
            Data.SerialCount,
            Data.StatusText,
            isComic: false,
            fallback: Resources.Audiobook
        );

    [RelayCommand]
    private void Open()
    {
        if (!string.IsNullOrWhiteSpace(Data.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(AudiobookPage),
                AudiobookNavigationArgs.FromAudiobook(Data)
            );
        }
    }

    [RelayCommand]
    private void ListenIncognito()
    {
        if (!string.IsNullOrWhiteSpace(Data.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(AudiobookPage),
                AudiobookNavigationArgs.FromAudiobook(Data, isIncognito: true)
            );
        }
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (!string.IsNullOrWhiteSpace(Data.Id))
        {
            StandaloneWindow.OpenAudiobook(AudiobookNavigationArgs.FromAudiobook(Data));
        }
    }

    [RelayCommand]
    private Task AddToViewLaterAsync() =>
        ItemServices.AddToViewLaterAsync(
            Data,
            ViewLaterType.Audiobook,
            Ioc.Default.GetRequiredService<ILogger<SearchAudiobookItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Id, Title, CoverUri, PinType.Audiobook);
}
