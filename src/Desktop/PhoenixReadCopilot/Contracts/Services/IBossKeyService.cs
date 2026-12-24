using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Windows;

namespace PhoenixReadCopilot.Contracts.Services;

/// <summary>
/// 全局老板键服务契约.
/// </summary>
internal interface IBossKeyService
{
    /// <summary>
    /// 绑定主窗口消息循环并按当前配置注册热键.
    /// </summary>
    void Initialize(MainWindow mainWindow);

    /// <summary>
    /// 临时挂起全局热键（例如正在录制新快捷键时）.
    /// </summary>
    void Suspend();

    /// <summary>
    /// 恢复全局热键监听.
    /// </summary>
    void Resume();

    /// <summary>
    /// 将快捷键字符串解析为 Shortcut 控件可用的按键列表.
    /// </summary>
    List<object> ParseShortcutKeys(string? hotKey);

    /// <summary>
    /// 将 Shortcut 控件捕获的按键信息格式化为配置字符串.
    /// </summary>
    string FormatShortcutKeys(IEnumerable<KeyVisualInfo> keys);

    /// <summary>
    /// 校验按键组合是否满足老板键要求（至少 1 个修饰键 + 1 个主键）.
    /// </summary>
    bool IsValidKeys(IReadOnlyList<KeyVisualInfo> keys);
}
