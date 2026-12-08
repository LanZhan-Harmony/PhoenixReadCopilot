using CommunityToolkit.Mvvm.Input;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Strings;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 视频搜索结果卡片视图模型（同时承载 VideoAlbum 合集与 ShortVideo 独立短视频）.
/// </summary>
internal sealed partial class SearchVideoItemViewModel : ViewModelBase
{
    private readonly Func<SearchVideoItemViewModel, IReadOnlyList<ShortVideo>>? _getPlaylistVideos;

    public VideoAlbum? Album { get; }
    public ShortVideo? ShortVideo { get; }

    public bool IsAlbum { get; }
    public string Id { get; }
    public string Title { get; }
    public Uri? CoverUri { get; }
    public string BadgeText { get; }
    public User? Author { get; }
    public long LikeCount { get; }

    public SearchVideoItemViewModel(
        VideoSearchItem item,
        Func<SearchVideoItemViewModel, IReadOnlyList<ShortVideo>>? getPlaylistVideos = null
    )
    {
        _getPlaylistVideos = getPlaylistVideos;
        if (item.Value is VideoAlbum album)
        {
            IsAlbum = true;
            Album = album;
            Id = album.Id;
            Title = album.Title;
            CoverUri = UriHelper.TryCreateAbsolute(album.CoverUrl);
            BadgeText =
                album.VideoCount > 0
                    ? FormatHelper.FormatPlural(
                        album.VideoCount,
                        Resources.AlbumEpisodeCountSingularFormat,
                        Resources.AlbumEpisodeCountFormat
                    )
                    : Resources.VideoAlbum;
            Author = album.Author;
            LikeCount = album.LikeCount;
        }
        else if (item.Value is ShortVideo sv)
        {
            IsAlbum = false;
            ShortVideo = sv;
            Id = !string.IsNullOrEmpty(sv.VideoId) ? sv.VideoId : sv.Id;
            Title = sv.Title;
            CoverUri = UriHelper.TryCreateAbsolute(sv.CoverUrl);
            BadgeText =
                sv.Duration > TimeSpan.Zero
                    ? sv.Duration.ToString(@"mm\:ss")
                    : Resources.ShortVideo;
            Author = sv.Author;
            LikeCount = sv.LikeCount;
        }
        else
        {
            Id = string.Empty;
            Title = string.Empty;
            BadgeText = string.Empty;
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
                ? PlayableMedia.FromVideoAlbum(Album)
                : (
                    ShortVideo is not null
                        ? (
                            _getPlaylistVideos?.Invoke(this) is { Count: > 0 } playlist
                                ? PlayableMedia.FromShortVideoPlaylist(ShortVideo, playlist)
                                : PlayableMedia.FromShortVideo(ShortVideo)
                        )
                        : new PlayableMedia(
                            Id,
                            Title,
                            CoverUri,
                            MediaType.ShortVideo,
                            InitialEpisodeId: Id
                        )
                );

        ItemServices.Navigation.NavigateToOver(typeof(VideoPlayerPage), playable);
    }
}
