using CommunityToolkit.Mvvm.ComponentModel;
using PhoenixReadCopilot.Contracts.ViewModels;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.Settings;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.ViewModels.Components;

/// <summary>
/// 播放器选集区域详情视图模型（统一支持短剧与视频合集）.
/// </summary>
internal sealed partial class VideoPlayerPartSectionDetailViewModel
    : ViewModelBase,
        IPlayerSectionDetailViewModel
{
    private readonly Action<PlayerPartItem> _partSelectedAction;
    private readonly AppSettings _settings;

    [ObservableProperty]
    public partial List<PlayerPartItem> Parts { get; set; }

    [ObservableProperty]
    public partial PlayerPartItem? SelectedPart { get; set; }

    [ObservableProperty]
    public partial bool OnlyIndex { get; set; }

    public VideoPlayerPartSectionDetailViewModel(
        IReadOnlyList<PlayerPartItem> parts,
        string currentVideoId,
        Action<PlayerPartItem> action,
        ISettingsService settingsService
    )
    {
        _settings = settingsService.Settings;
        _partSelectedAction = action;
        Parts = [.. parts];
        SelectedPart = parts.FirstOrDefault(p => p.VideoId == currentVideoId);
        OnlyIndex = _settings.IsVideoPlayerPartsOnlyIndex;
    }

    /// <summary>
    /// 分集变更事件.
    /// </summary>
    public event EventHandler? PartChanged;

    /// <inheritdoc/>
    public string Title { get; } = Resources.Parts;

    public Task TryFirstLoadAsync() => Task.CompletedTask;

    public void SelectPart(PlayerPartItem part)
    {
        SelectedPart = part;
        _partSelectedAction?.Invoke(part);
        RaisePartChanged();
    }

    /// <summary>
    /// 更新当前选中的分集.
    /// </summary>
    public void UpdateSelectedPart(PlayerPartItem part)
    {
        if (SelectedPart?.VideoId != part.VideoId)
        {
            SelectedPart = Parts.FirstOrDefault(p => p.VideoId == part.VideoId);
            RaisePartChanged();
        }
    }

    private void RaisePartChanged() => PartChanged?.Invoke(this, EventArgs.Empty);

    partial void OnOnlyIndexChanged(bool value) => _settings.IsVideoPlayerPartsOnlyIndex = value;
}
