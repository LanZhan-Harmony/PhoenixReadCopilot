using Windows.System;

namespace PhoenixReadCopilot.Contracts.Services;

/// <summary>
/// 全局键盘钩子服务契约.
/// </summary>
internal interface IGlobalKeyboardHookService
{
    /// <summary>
    /// 全局按键按下时触发.
    /// </summary>
    event EventHandler<PlayerKeyboardEventArgs>? KeyDown;

    /// <summary>
    /// 全局按键抬起时触发.
    /// </summary>
    event EventHandler<PlayerKeyboardEventArgs>? KeyUp;

    /// <summary>
    /// 启动全局键盘钩子.
    /// </summary>
    void Start();

    /// <summary>
    /// 停止全局键盘钩子.
    /// </summary>
    void Stop();
}

/// <summary>
/// 播放器全局键盘事件参数.
/// </summary>
internal sealed class PlayerKeyboardEventArgs(int keyCode, bool isControlPressed)
{
    /// <summary>
    /// 按下的虚拟按键.
    /// </summary>
    internal VirtualKey Key { get; } = (VirtualKey)keyCode;

    /// <summary>
    /// 是否按住了 Ctrl 键.
    /// </summary>
    internal bool IsControlPressed { get; } = isControlPressed;

    /// <summary>
    /// 是否已处理该按键事件.
    /// </summary>
    internal bool Handled { get; set; }
}
