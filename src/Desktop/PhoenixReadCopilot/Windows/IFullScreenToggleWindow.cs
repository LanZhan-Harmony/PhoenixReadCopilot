using PhoenixReadCopilot.Core.Enums;

namespace PhoenixReadCopilot.Windows;

/// <summary>
/// 支持全屏切换的窗口.
/// </summary>
public interface IPlayerHostWindow
{
    /// <summary>
    /// 进入全屏.
    /// </summary>
    void EnterPlayerHostMode(PlayerDisplayMode mode);

    /// <summary>
    /// 退出全屏.
    /// </summary>
    void ExitPlayerHostMode();
}
