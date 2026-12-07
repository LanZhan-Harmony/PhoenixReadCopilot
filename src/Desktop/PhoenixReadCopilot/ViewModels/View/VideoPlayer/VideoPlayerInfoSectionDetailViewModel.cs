using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhoenixReadCopilot.Contracts.ViewModels;
using PhoenixReadCopilot.Strings;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 视频播放页信息区块详情视图模型.
/// </summary>
internal sealed partial class VideoPlayerInfoSectionDetailViewModel(
    VideoPlayerMetadataViewModel metadata,
    VideoInteractionViewModel interaction,
    VideoPlayerDownloadViewModel download,
    Func<Task>? switchToOnlinePlayback = null
) : ViewModelBase, IPlayerSectionDetailViewModel
{
    private readonly Func<Task>? _switchToOnlinePlayback = switchToOnlinePlayback;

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

    /// <summary>
    /// 是否可从本地模式切换至在线播放.
    /// </summary>
    public bool CanSwitchToOnlinePlayback =>
        Metadata.IsLocalMode && !string.IsNullOrWhiteSpace(Metadata.DramaId);

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SwitchToOnlinePlaybackCommand))]
    public partial bool IsCheckingOnlinePlayback { get; set; }

    /// <inheritdoc/>
    public string Title { get; } = Resources.Information;

    public Task TryFirstLoadAsync() => Task.CompletedTask;

    private bool CanExecuteSwitchToOnlinePlayback() =>
        !IsCheckingOnlinePlayback && CanSwitchToOnlinePlayback;

    [RelayCommand(CanExecute = nameof(CanExecuteSwitchToOnlinePlayback))]
    private async Task SwitchToOnlinePlaybackAsync()
    {
        if (_switchToOnlinePlayback is null || IsCheckingOnlinePlayback)
        {
            return;
        }

        IsCheckingOnlinePlayback = true;
        try
        {
            await _switchToOnlinePlayback();
        }
        finally
        {
            IsCheckingOnlinePlayback = false;
        }
    }
}
