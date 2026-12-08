using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhoenixReadCopilot.Contracts.ViewModels;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 短视频关联视频播放列表单项视图模型.
/// </summary>
internal sealed partial class ShortVideoPlaylistItemViewModel : ViewModelBase
{
    private readonly Action<PlayerPartItem> _selectAction;

    public PlayerPartItem Part { get; }
    public string VideoId => Part.VideoId;
    public string Title => Part.Title;
    public Uri? CoverUri { get; }
    public string DurationText =>
        Part.Duration > TimeSpan.Zero ? Part.Duration.ToString(@"mm\:ss") : string.Empty;
    public string AvatarUrl => Part.ShortVideo?.Author?.AvatarUrl ?? string.Empty;
    public string AuthorName => Part.ShortVideo?.Author?.Name ?? string.Empty;

    [ObservableProperty]
    public partial bool IsPlaying { get; set; }

    public ShortVideoPlaylistItemViewModel(
        PlayerPartItem part,
        bool isPlaying,
        Action<PlayerPartItem> selectAction
    )
    {
        Part = part;
        IsPlaying = isPlaying;
        _selectAction = selectAction;
        CoverUri = UriHelper.TryCreateAbsolute(part.ShortVideo?.CoverUrl);
    }

    [RelayCommand]
    private void Select() => _selectAction(Part);
}

/// <summary>
/// 播放器短视频“关联视频”播放列表分区视图模型.
/// </summary>
internal sealed partial class VideoPlayerPlaylistSectionViewModel
    : ViewModelBase,
        IPlayerSectionDetailViewModel
{
    private readonly Action<PlayerPartItem> _partSelectedAction;

    public List<ShortVideoPlaylistItemViewModel> Items { get; }

    public string Title { get; } = Resources.RelatedVideos;

    public VideoPlayerPlaylistSectionViewModel(
        IReadOnlyList<PlayerPartItem> parts,
        string currentVideoId,
        Action<PlayerPartItem> onPartSelected
    )
    {
        _partSelectedAction = onPartSelected;
        Items =
        [
            .. parts.Select(p => new ShortVideoPlaylistItemViewModel(
                p,
                string.Equals(p.VideoId, currentVideoId, StringComparison.Ordinal),
                SelectPart
            )),
        ];
    }

    public Task TryFirstLoadAsync() => Task.CompletedTask;

    public void SelectPart(PlayerPartItem part)
    {
        UpdateSelectedPart(part);
        _partSelectedAction(part);
    }

    public void UpdateSelectedPart(PlayerPartItem part)
    {
        foreach (ShortVideoPlaylistItemViewModel item in Items)
        {
            item.IsPlaying = string.Equals(item.VideoId, part.VideoId, StringComparison.Ordinal);
        }
    }
}
