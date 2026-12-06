using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 播放器下载按钮专用视图模型.
/// </summary>
internal sealed class VideoPlayerDownloadViewModel(
    VideoPlayerMetadataViewModel metadata,
    VideoPlayerPlaylistViewModel playlist
)
{
    private readonly VideoPlayerMetadataViewModel _metadata = metadata;
    private readonly VideoPlayerPlaylistViewModel _playlist = playlist;

    public MediaType CurrentMediaType => _metadata.CurrentMediaType;
    public string DramaId => _metadata.DramaId;
    public string DramaTitle => _metadata.DramaTitle;
    public string AuthorName => _metadata.AuthorName;
    public string Description => _metadata.Description;
    public Uri? CoverUri => _metadata.CoverUri;
    public IReadOnlyList<PlayerPartItem>? Parts => _playlist.Parts;
    public PlayerPartItem? CurrentPart => _playlist.CurrentPart;
}
