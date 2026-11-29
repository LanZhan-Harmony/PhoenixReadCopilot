using CommunityToolkit.Mvvm.Input;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Strings;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 视频搜索结果卡片视图模型（同时承载 VideoAlbum 合集与 ShortVideo 独立短视频）.
/// </summary>
internal sealed partial class SearchVideoItemViewModel : ViewModelBase
{
    public VideoAlbum? Album { get; }
    public ShortVideo? ShortVideo { get; }

    public bool IsAlbum { get; }
    public string Id { get; }
    public string Title { get; }
    public Uri? CoverUri { get; }
    public string BadgeText { get; }
    public string SecondaryText { get; }

    public SearchVideoItemViewModel(VideoSearchItem item)
    {
        if (item.Value is VideoAlbum album)
        {
            IsAlbum = true;
            Album = album;
            Id = album.Id;
            Title = album.Title;
            CoverUri = UriHelper.TryCreateAbsolute(album.CoverUrl);
            BadgeText =
                album.VideoCount > 0 ? $"合集 · {album.VideoCount}集" : Resources.VideoAlbum;
            SecondaryText = !string.IsNullOrWhiteSpace(album.Description)
                ? album.Description
                : Resources.VideoAlbum;
        }
        else if (item.Value is ShortVideo sv)
        {
            IsAlbum = false;
            ShortVideo = sv;
            Id = !string.IsNullOrEmpty(sv.VideoId) ? sv.VideoId : sv.Id;
            Title = sv.Title;
            CoverUri = UriHelper.TryCreateAbsolute(sv.CoverUrl);
            BadgeText =
                sv.DurationSeconds > 0
                    ? TimeSpan.FromSeconds(sv.DurationSeconds).ToString(@"mm\:ss")
                    : Resources.ShortVideo;
            SecondaryText = !string.IsNullOrWhiteSpace(sv.Author.Name)
                ? sv.Author.Name
                : (sv.ViewCount > 0 ? $"{sv.ViewCount} 次播放" : Resources.ShortVideo);
        }
        else
        {
            Id = string.Empty;
            Title = string.Empty;
            BadgeText = string.Empty;
            SecondaryText = string.Empty;
        }
    }

    [RelayCommand]
    private void Play()
    {
        if (string.IsNullOrEmpty(Id))
        {
            return;
        }

        PlayableMedia playable =
            IsAlbum && Album is not null
                ? new PlayableMedia(
                    Album.Id,
                    Album.Title,
                    CoverUri,
                    MediaType.VideoAlbum,
                    VideoAlbum: Album
                )
                : new PlayableMedia(
                    Id,
                    Title,
                    CoverUri,
                    MediaType.Video,
                    InitialEpisodeId: Id,
                    ShortVideo: ShortVideo
                );

        ItemServices.Navigation.NavigateToOver(typeof(VideoPlayerPage), playable);
    }
}
