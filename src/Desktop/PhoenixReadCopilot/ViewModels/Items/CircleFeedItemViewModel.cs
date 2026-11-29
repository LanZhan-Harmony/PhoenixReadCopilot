using CommunityToolkit.Mvvm.Input;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Pages.Overlay;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 红果圈动态条目模型（适配 CircleItem 联合类型：Post 或 ShortVideo）.
/// </summary>
internal sealed partial class CircleFeedItemViewModel : ViewModelBase
{
    public CircleItem Data { get; }
    public Post? Post { get; }
    public ShortVideo? ShortVideo { get; }

    public string Id { get; }
    public bool IsVideo { get; }
    public string Title { get; }
    public string Text { get; }
    public Uri? CoverUri { get; }
    public string AuthorName { get; }
    public string AuthorAvatarUrl { get; }
    public long LikeCount { get; }
    public long CommentCount { get; }
    public long ViewCount { get; }
    public string PublishTime { get; }

    public CircleFeedItemViewModel(CircleItem item)
    {
        Data = item;
        long createdAt = 0;

        if (item.Value is ShortVideo sv)
        {
            ShortVideo = sv;
            IsVideo = true;
            Id = !string.IsNullOrEmpty(sv.VideoId) ? sv.VideoId : sv.Id;
            Title = sv.Title;
            Text = sv.Description;
            CoverUri = UriHelper.TryCreateAbsolute(sv.CoverUrl);
            AuthorName = sv.Author.Name;
            AuthorAvatarUrl = sv.Author.AvatarUrl;
            LikeCount = sv.LikeCount;
            CommentCount = sv.CommentCount;
            ViewCount = sv.ViewCount;
            createdAt = sv.CreatedAtUnixSeconds;
        }
        else if (item.Value is Post post)
        {
            Post = post;
            IsVideo = false;
            Id = post.Id;
            Title = !string.IsNullOrWhiteSpace(post.Title) ? post.Title : post.PureText;
            Text = post.PureText;
            CoverUri = UriHelper.TryCreateAbsolute(post.Images.FirstOrDefault()?.Url);
            AuthorName = post.Author.Name;
            AuthorAvatarUrl = post.Author.AvatarUrl;
            LikeCount = post.LikeCount;
            CommentCount = post.CommentCount;
            ViewCount = 0;
            createdAt = post.CreatedAtUnixSeconds;
        }
        else
        {
            Id = string.Empty;
            Title = string.Empty;
            Text = string.Empty;
            AuthorName = string.Empty;
            AuthorAvatarUrl = string.Empty;
        }

        PublishTime =
            createdAt > 0
                ? DateTimeOffset.FromUnixTimeSeconds(createdAt).ToLocalTime().ToString("yyyy-MM-dd HH:mm")
                : string.Empty;
    }

    [RelayCommand]
    private void Open()
    {
        if (IsVideo && ShortVideo is not null && !string.IsNullOrEmpty(Id))
        {
            PlayableMedia playable = new(
                Id,
                Title,
                CoverUri,
                MediaType.Video,
                InitialEpisodeId: Id,
                ShortVideo: ShortVideo
            );
            ItemServices.Navigation.NavigateToOver(typeof(VideoPlayerPage), playable);
        }
        else if (Post is not null && !string.IsNullOrEmpty(Id))
        {
            ItemServices.Navigation.NavigateToOver(typeof(ArticlePage), Post);
        }
    }
}
