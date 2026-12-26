using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.Windows;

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
    public string AuthorName => Author?.Name ?? string.Empty;
    public string AuthorAvatarUrl => Author?.AvatarUrl ?? string.Empty;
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
            Id = sv.Id;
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
    private async Task AddToViewLaterAsync()
    {
        ILogger<SearchVideoItemViewModel> logger = Ioc.Default.GetRequiredService<
            ILogger<SearchVideoItemViewModel>
        >();
        if (IsAlbum && Album is not null)
        {
            await ItemServices.AddToViewLaterAsync(Album, ViewLaterType.VideoAlbum, logger);
        }
        else if (ShortVideo is not null)
        {
            await ItemServices.AddToViewLaterAsync(ShortVideo, ViewLaterType.ShortVideo, logger);
        }
    }

    [RelayCommand]
    private void Pin() =>
        ItemServices.PinItem(
            Id,
            Title,
            CoverUri,
            IsAlbum ? PinType.VideoAlbum : PinType.ShortVideo
        );

    private PlayableMedia? CreatePlayable()
    {
        if (string.IsNullOrEmpty(Id))
        {
            return null;
        }

        return IsAlbum && Album is not null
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
    }
}
