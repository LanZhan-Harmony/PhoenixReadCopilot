using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Windows;
using Resources = PhoenixReadCopilot.Strings.Resources;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 播放器侧栏推荐小说卡片视图模型.
/// </summary>
internal sealed partial class PlayerRecommendedNovelItemViewModel : ViewModelBase
{
    public Novel Data { get; }
    public bool IsComic => false;
    public string Id => Data.Id;
    public string Title => !string.IsNullOrWhiteSpace(Data.Title) ? Data.Title : Data.ShortTitle;
    public string Tag { get; }
    public Uri? CoverUri { get; }
    public string BadgeText { get; }

    public PlayerRecommendedNovelItemViewModel(Novel novel)
    {
        Data = novel;
        Tag = novel.Tags.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? string.Empty;
        CoverUri = UriHelper.TryCreateAbsolute(novel.CoverUrl);
        BadgeText = HistoryProgressFormatter.FormatBookCountBadge(
            novel.ChapterCount,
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
            Ioc.Default.GetRequiredService<ILogger<PlayerRecommendedNovelItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Id, Title, CoverUri, PinType.Book);
}

/// <summary>
/// 播放器侧栏推荐图文帖子卡片视图模型.
/// </summary>
internal sealed partial class PlayerRecommendedPostItemViewModel(Post post) : ViewModelBase
{
    public Post Data { get; } = post;
    public string Id => Data.Id;
    public string Title => !string.IsNullOrWhiteSpace(Data.Title) ? Data.Title : Data.Text;
    public Uri? CoverUri { get; } = UriHelper.TryCreateAbsolute(post.Images.FirstOrDefault()?.Url);
    public string AuthorName => Data.Author.Name;
    public string AuthorAvatarUrl => Data.Author.AvatarUrl;

    [RelayCommand]
    private void Open()
    {
        if (!string.IsNullOrEmpty(Data.Id))
        {
            ItemServices.Navigation.NavigateToOver(typeof(PostPage), Data);
        }
    }

    [RelayCommand]
    private void ViewIncognito()
    {
        if (!string.IsNullOrEmpty(Data.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(PostPage),
                PostNavigationArgs.FromPost(Data, isIncognito: true)
            );
        }
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (!string.IsNullOrEmpty(Data.Id))
        {
            StandaloneWindow.OpenPost(PostNavigationArgs.FromPost(Data));
        }
    }

    [RelayCommand]
    private Task AddToViewLaterAsync() =>
        ItemServices.AddToViewLaterAsync(
            Data,
            ViewLaterType.Post,
            Ioc.Default.GetRequiredService<ILogger<PlayerRecommendedPostItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Id, Title, CoverUri, PinType.Post);
}
