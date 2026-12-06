using PhoenixReadCopilot.Contracts.ViewModels;
using PhoenixReadCopilot.Strings;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 视频播放页信息区块详情视图模型.
/// </summary>
internal sealed partial class VideoPlayerInfoSectionDetailViewModel(
    VideoPlayerMetadataViewModel metadata,
    VideoInteractionViewModel interaction,
    VideoPlayerDownloadViewModel download
) : ViewModelBase, IPlayerSectionDetailViewModel
{
    /// <summary>
    /// 媒体元数据与统计视图模型.
    /// </summary>
    public VideoPlayerMetadataViewModel Metadata { get; } = metadata;

    /// <summary>
    /// 社交互动视图模型.
    /// </summary>
    public VideoInteractionViewModel Interaction { get; } = interaction;

    /// <summary>
    /// 下载按钮视图模型.
    /// </summary>
    public VideoPlayerDownloadViewModel Download { get; } = download;

    /// <inheritdoc/>
    public string Title { get; } = Resources.Information;

    public Task TryFirstLoadAsync() => Task.CompletedTask;
}
