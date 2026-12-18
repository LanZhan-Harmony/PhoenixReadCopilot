using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.ViewModels.Core;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 播放器页面视图模型基类.
/// </summary>
internal abstract partial class PlayerPageViewModelBase : LayoutPageViewModelBase
{
    [ObservableProperty]
    public partial PlayerViewModelBase Player { get; set; }

    [ObservableProperty]
    public partial bool IsSeparatorWindowPlayer { get; set; }

    protected PlayerPageViewModelBase(
        ISettingsService settingsService,
        IWindowService windowService
    )
        : base(settingsService)
    {
        PlayerType playerType = _settings.PlayerType;

        Player = playerType switch
        {
            // PlayerType.FFmpeg => Ioc.Default.GetRequiredService<FFmpegPlayerViewModel>(),
            PlayerType.Mpv => Ioc.Default.GetRequiredService<MpvPlayerViewModel>(),
            _ => Ioc.Default.GetRequiredService<MpvPlayerViewModel>(),
        };

        Player.AttachedWindow = windowService.ActiveWindow;
    }

    /// <summary>
    /// 检查当前播放器实例是否匹配设置中的首选内核.
    /// </summary>
    public bool MatchesPreferredPlayerType() =>
        _settings.PlayerType switch
        {
            PlayerType.Mpv => Player is MpvPlayerViewModel,
            // PlayerType.FFmpeg => Player is FFmpegPlayerViewModel,
            _ => Player is MpvPlayerViewModel,
        };
}
