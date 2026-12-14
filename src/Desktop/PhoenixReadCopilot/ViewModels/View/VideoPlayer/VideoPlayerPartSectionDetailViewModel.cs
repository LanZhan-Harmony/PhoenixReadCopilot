using CommunityToolkit.Mvvm.ComponentModel;
using PhoenixReadCopilot.Contracts.ViewModels;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.Settings;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 播放器选集区域详情视图模型（统一支持短剧与视频合集）.
/// </summary>
internal sealed partial class VideoPlayerPartSectionDetailViewModel(
    IReadOnlyList<PlayerPartItem> parts,
    string currentVideoId,
    Action<PlayerPartItem> action,
    ISettingsService settingsService
) : ViewModelBase, IPlayerSectionDetailViewModel
{
    private readonly Action<PlayerPartItem> _partSelectedAction = action;
    private readonly AppSettings _settings = settingsService.Settings;

    [ObservableProperty]
    public partial List<PlayerPartItem> Parts { get; set; } = [.. parts];

    [ObservableProperty]
    public partial PlayerPartItem? SelectedPart { get; set; } =
        parts.FirstOrDefault(p => p.VideoId == currentVideoId);

    /// <summary>
    /// 分集变更事件.
    /// </summary>
    public event EventHandler? PartChanged;

    /// <inheritdoc/>
    public string Title { get; } = Resources.Parts;

    public Task TryFirstLoadAsync()
    {
        SyncPartSelection();
        return Task.CompletedTask;
    }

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

    partial void OnSelectedPartChanged(PlayerPartItem? oldValue, PlayerPartItem? newValue)
    {
        oldValue?.IsSelected = false;
        newValue?.IsSelected = true;
    }

    internal void SyncPartSelection()
    {
        foreach (PlayerPartItem item in Parts)
        {
            item.IsSelected = ReferenceEquals(item, SelectedPart);
        }
    }

    private void RaisePartChanged() => PartChanged?.Invoke(this, EventArgs.Empty);
}
