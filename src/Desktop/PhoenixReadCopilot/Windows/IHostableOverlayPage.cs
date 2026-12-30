using PhoenixReadCopilot.Core.Enums;

namespace PhoenixReadCopilot.Windows;

/// <summary>
/// 支持在主窗口独占模式或独立窗口中承载的浮层页面契约.
/// </summary>
internal interface IHostableOverlayPage
{
    /// <summary>
    /// 宿主标题栏显示的标题.
    /// </summary>
    string HostTitle { get; }

    /// <summary>
    /// 宿主标题发生变化时触发.
    /// </summary>
    event EventHandler? HostTitleChanged;

    /// <summary>
    /// 是否运行在独立窗口中.
    /// </summary>
    bool IsSeparateWindow { get; set; }

    /// <summary>
    /// 进入独占窗口模式展示态（全屏 / 全窗口 / 小窗）.
    /// </summary>
    void EnterHostModeState(PlayerDisplayMode mode);

    /// <summary>
    /// 退出独占窗口模式展示态.
    /// </summary>
    void ExitHostModeState();

    /// <summary>
    /// 退出当前独占窗口模式并恢复窗口 Presenter.
    /// </summary>
    void ExitCurrentWindowMode();

    /// <summary>
    /// 宿主窗口关闭时执行页面清理.
    /// </summary>
    void CleanOnHostClose();
}
