using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.ViewModels.View;
using PhoenixReadCopilot.Windows;
using Resources = PhoenixReadCopilot.Strings.Resources;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 社区发现页分区项视图模型.
/// </summary>
internal sealed class CommunitySectionItemViewModel(
    CommunitySectionType sectionType,
    string title,
    CommunityPageViewModel pageViewModel
) : ViewModelBase
{
    /// <summary>
    /// 分区类型.
    /// </summary>
    public CommunitySectionType SectionType { get; } = sectionType;

    /// <summary>
    /// 分区标题.
    /// </summary>
    public string Title { get; } = title;

    /// <summary>
    /// 所属社区页视图模型.
    /// </summary>
    public CommunityPageViewModel PageViewModel { get; } = pageViewModel;

    /// <summary>
    /// 图文帖子列表.
    /// </summary>
    public ObservableCollection<CommunityPostItemViewModel> Posts => PageViewModel.Posts;

    /// <summary>
    /// 独立短视频列表.
    /// </summary>
    public ObservableCollection<CommunityShortVideoItemViewModel> ShortVideos =>
        PageViewModel.ShortVideos;
}

/// <summary>
/// 社区发现页：图文帖子卡片视图模型.
/// </summary>
internal sealed partial class CommunityPostItemViewModel(Post post) : ViewModelBase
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
            Ioc.Default.GetRequiredService<ILogger<CommunityPostItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Id, Title, CoverUri, PinType.Post);
}

/// <summary>
/// 社区发现页：独立短视频卡片视图模型.
/// </summary>
internal sealed partial class CommunityShortVideoItemViewModel(
    ShortVideo video,
    Func<CommunityShortVideoItemViewModel, IReadOnlyList<ShortVideo>>? getPlaylistVideos = null
) : ViewModelBase
{
    public ShortVideo Data { get; } = video;
    public string Id => Data.Id;
    public string Title => Data.Title;
    public Uri? CoverUri { get; } = UriHelper.TryCreateAbsolute(video.CoverUrl);
    public string BadgeText { get; } =
        video.Duration > TimeSpan.Zero
            ? (
                video.Duration.TotalHours >= 1
                    ? video.Duration.ToString(@"hh\:mm\:ss")
                    : video.Duration.ToString(@"mm\:ss")
            )
            : Resources.ShortVideo;
    public string AuthorName => Data.Author.Name;
    public string AuthorAvatarUrl => Data.Author.AvatarUrl;
    public long LikeCount => Data.LikeCount;

    [RelayCommand]
    private void Play()
    {
        PlayableMedia? playable = CreatePlayable();
        if (playable is not null)
        {
            ItemServices.Navigation.NavigateToOver(typeof(VideoPlayerPage), playable);
        }
    }

    [RelayCommand]
    private void PlayIncognito()
    {
        PlayableMedia? playable = CreatePlayable();
        if (playable is not null)
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(VideoPlayerPage),
                playable with
                {
                    IsIncognito = true,
                }
            );
        }
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        PlayableMedia? playable = CreatePlayable();
        if (playable is not null)
        {
            new PlayerWindow().OpenPlayable(playable);
        }
    }

    [RelayCommand]
    private Task AddToViewLaterAsync() =>
        ItemServices.AddToViewLaterAsync(
            Data,
            ViewLaterType.ShortVideo,
            Ioc.Default.GetRequiredService<ILogger<CommunityShortVideoItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Id, Title, CoverUri, PinType.ShortVideo);

    private PlayableMedia? CreatePlayable()
    {
        if (string.IsNullOrEmpty(Id))
        {
            return null;
        }

        return getPlaylistVideos?.Invoke(this) is { Count: > 0 } playlist
            ? PlayableMedia.FromShortVideoPlaylist(Data, playlist)
            : PlayableMedia.FromShortVideo(Data);
    }
}
