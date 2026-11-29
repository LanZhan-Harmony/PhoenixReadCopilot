using CommunityToolkit.Mvvm.Input;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Strings;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 个人库与创作者主页通用内容卡片视图模型（支持 VideoAlbum、ShortVideo、Post、Novel、Audiobook）.
/// </summary>
internal sealed partial class UserContentCardItemViewModel : ViewModelBase
{
    public HistoryContentType ContentType { get; }
    public string Id { get; }
    public string Title { get; }
    public Uri? CoverUri { get; }
    public string BadgeText { get; }
    public string SecondaryText { get; }
    public string? ResumeVideoId { get; }
    public long? ResumePositionMs { get; }

    public VideoAlbum? VideoAlbum { get; }
    public ShortVideo? ShortVideo { get; }
    public Post? Post { get; }
    public Novel? Novel { get; }
    public Audiobook? Audiobook { get; }

    public UserContentCardItemViewModel(
        VideoAlbum album,
        string? resumeVideoId = null,
        long? resumePositionMs = null,
        int? episodeNumber = null
    )
    {
        ContentType = HistoryContentType.VideoAlbum;
        VideoAlbum = album;
        Id = album.Id;
        Title = album.Title;
        CoverUri = UriHelper.TryCreateAbsolute(album.CoverUrl);
        ResumeVideoId = resumeVideoId;
        ResumePositionMs = resumePositionMs;
        BadgeText = album.VideoCount > 0 ? $"合集 · {album.VideoCount}集" : Resources.VideoAlbum;
        SecondaryText =
            episodeNumber is > 0
                ? $"看到第 {episodeNumber} 集"
                : (!string.IsNullOrWhiteSpace(album.Description) ? album.Description : Resources.VideoAlbum);
    }

    public UserContentCardItemViewModel(ShortVideo video, long? resumePositionMs = null)
    {
        ContentType = HistoryContentType.ShortVideo;
        ShortVideo = video;
        Id = !string.IsNullOrEmpty(video.VideoId) ? video.VideoId : video.Id;
        Title = video.Title;
        CoverUri = UriHelper.TryCreateAbsolute(video.CoverUrl);
        ResumeVideoId = Id;
        ResumePositionMs = resumePositionMs;
        BadgeText =
            video.DurationSeconds > 0
                ? TimeSpan.FromSeconds(video.DurationSeconds).ToString(@"mm\:ss")
                : Resources.ShortVideo;
        SecondaryText = !string.IsNullOrWhiteSpace(video.Author.Name)
            ? video.Author.Name
            : Resources.ShortVideo;
    }

    public UserContentCardItemViewModel(Post post)
    {
        ContentType = HistoryContentType.Post;
        Post = post;
        Id = post.Id;
        Title = !string.IsNullOrWhiteSpace(post.Title) ? post.Title : post.PureText;
        CoverUri = UriHelper.TryCreateAbsolute(post.Images.FirstOrDefault()?.Url);
        BadgeText = Resources.Post;
        SecondaryText = !string.IsNullOrWhiteSpace(post.Author.Name)
            ? post.Author.Name
            : Resources.Post;
    }

    public UserContentCardItemViewModel(Novel novel)
    {
        ContentType = HistoryContentType.Novel;
        Novel = novel;
        Id = novel.Id;
        Title = !string.IsNullOrWhiteSpace(novel.Title) ? novel.Title : novel.ShortTitle;
        CoverUri = UriHelper.TryCreateAbsolute(novel.CoverUrl);
        BadgeText = Resources.Novel;
        SecondaryText = !string.IsNullOrWhiteSpace(novel.Author)
            ? novel.Author
            : novel.StatusText;
    }

    public UserContentCardItemViewModel(Audiobook audiobook)
    {
        ContentType = HistoryContentType.Audiobook;
        Audiobook = audiobook;
        Id = audiobook.Id;
        Title = audiobook.Title;
        CoverUri = UriHelper.TryCreateAbsolute(audiobook.CoverUrl);
        BadgeText = Resources.Audiobook;
        SecondaryText = !string.IsNullOrWhiteSpace(audiobook.Author)
            ? audiobook.Author
            : audiobook.Category;
    }

    [RelayCommand]
    private void Open()
    {
        switch (ContentType)
        {
            case HistoryContentType.VideoAlbum when VideoAlbum is not null:
                ItemServices.Navigation.NavigateToOver(
                    typeof(VideoPlayerPage),
                    new PlayableMedia(
                        VideoAlbum.Id,
                        VideoAlbum.Title,
                        CoverUri,
                        MediaType.VideoAlbum,
                        InitialEpisodeId: ResumeVideoId,
                        InitialPositionMs: ResumePositionMs,
                        VideoAlbum: VideoAlbum
                    )
                );
                break;

            case HistoryContentType.ShortVideo when ShortVideo is not null:
                ItemServices.Navigation.NavigateToOver(
                    typeof(VideoPlayerPage),
                    new PlayableMedia(
                        Id,
                        ShortVideo.Title,
                        CoverUri,
                        MediaType.Video,
                        InitialEpisodeId: Id,
                        InitialPositionMs: ResumePositionMs,
                        ShortVideo: ShortVideo
                    )
                );
                break;

            case HistoryContentType.Post when Post is not null:
                ItemServices.Navigation.NavigateToOver(typeof(ArticlePage), Post);
                break;

            case HistoryContentType.Novel:
            case HistoryContentType.Audiobook:
                ItemServices.Notification.ShowInAppNotification(
                    Resources.UnsupportedContentTip,
                    NotificationType.Information
                );
                break;
        }
    }
}
