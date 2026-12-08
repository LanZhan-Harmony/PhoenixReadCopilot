using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Download;

namespace PhoenixReadCopilot.Core.Models.Media;

/// <summary>
/// 通用可播放媒体导航参数（统一作为播放器入口 DTO）.
/// </summary>
public sealed record PlayableMedia(
    string MediaId,
    string Title = "",
    Uri? CoverUri = null,
    MediaType Type = MediaType.Drama,
    string? InitialEpisodeId = null,
    long? InitialPositionMs = null,
    Drama? Drama = null,
    VideoAlbum? VideoAlbum = null,
    ShortVideo? ShortVideo = null,
    LocalLibraryEntry? LocalEntry = null,
    IReadOnlyList<ShortVideo>? ShortVideoPlaylist = null,
    IReadOnlyList<string>? TrailerVideoIds = null
)
{
    /// <summary>
    /// 是否为本地离线下载播放模式.
    /// </summary>
    public bool IsLocal => LocalEntry is not null;

    private static Uri? ParseUri(string? url) =>
        !string.IsNullOrWhiteSpace(url) && Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
            ? uri
            : null;

    /// <summary>
    /// 从短剧实体构造可播放导航参数.
    /// </summary>
    public static PlayableMedia FromDrama(
        Drama drama,
        string? initialEpisodeId = null,
        long? initialPositionMs = null
    ) =>
        new(
            drama.Id,
            drama.Title,
            ParseUri(drama.CoverUrl),
            MediaType.Drama,
            initialEpisodeId,
            initialPositionMs,
            Drama: drama
        );

    /// <summary>
    /// 从视频合集实体构造可播放导航参数.
    /// </summary>
    public static PlayableMedia FromVideoAlbum(
        VideoAlbum album,
        string? initialEpisodeId = null,
        long? initialPositionMs = null
    ) =>
        new(
            album.Id,
            album.Title,
            ParseUri(album.CoverUrl),
            MediaType.VideoAlbum,
            initialEpisodeId,
            initialPositionMs,
            VideoAlbum: album
        );

    /// <summary>
    /// 从独立短视频实体构造可播放导航参数.
    /// </summary>
    public static PlayableMedia FromShortVideo(ShortVideo video, long? initialPositionMs = null)
    {
        string vid = !string.IsNullOrEmpty(video.VideoId) ? video.VideoId : video.Id;
        return new(
            vid,
            video.Title,
            ParseUri(video.CoverUrl),
            MediaType.ShortVideo,
            InitialEpisodeId: vid,
            InitialPositionMs: initialPositionMs,
            ShortVideo: video
        );
    }

    /// <summary>
    /// 从独立短视频播放列表构造可播放导航参数（首项应为当前起播短视频）.
    /// </summary>
    public static PlayableMedia FromShortVideoPlaylist(
        ShortVideo current,
        IReadOnlyList<ShortVideo> playlist,
        long? initialPositionMs = null
    )
    {
        string vid = !string.IsNullOrEmpty(current.VideoId) ? current.VideoId : current.Id;
        return new(
            vid,
            current.Title,
            ParseUri(current.CoverUrl),
            MediaType.ShortVideo,
            InitialEpisodeId: vid,
            InitialPositionMs: initialPositionMs,
            ShortVideo: current,
            ShortVideoPlaylist: playlist
        );
    }

    /// <summary>
    /// 从短剧的预告短视频 ID 列表构造可播放导航参数.
    /// </summary>
    public static PlayableMedia FromTrailers(Drama drama)
    {
        string firstId = drama.TrailerVideoIds.Count > 0 ? drama.TrailerVideoIds[0] : string.Empty;
        return new(
            firstId,
            drama.Title,
            ParseUri(drama.CoverUrl),
            MediaType.ShortVideo,
            InitialEpisodeId: firstId,
            Drama: drama,
            TrailerVideoIds: drama.TrailerVideoIds
        );
    }

    /// <summary>
    /// 从本地已下载条目构造离线播放导航参数.
    /// </summary>
    public static PlayableMedia FromLocalEntry(
        LocalLibraryEntry entry,
        string? initialEpisodeId = null,
        long? initialPositionMs = null
    )
    {
        Uri? coverUri =
            !string.IsNullOrWhiteSpace(entry.CoverPath) && File.Exists(entry.CoverPath)
                ? new Uri(Path.GetFullPath(entry.CoverPath))
                : null;

        return new(
            entry.Metadata.MediaId,
            entry.Metadata.Title,
            coverUri,
            entry.Metadata.MediaType,
            initialEpisodeId,
            initialPositionMs,
            LocalEntry: entry
        );
    }
}
