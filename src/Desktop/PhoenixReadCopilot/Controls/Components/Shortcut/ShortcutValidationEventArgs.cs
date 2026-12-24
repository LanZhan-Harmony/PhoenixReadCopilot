using Microsoft.UI.Xaml.Controls;

namespace PhoenixReadCopilot.Controls.Components;

public sealed class ShortcutValidationEventArgs : EventArgs
{
    public IReadOnlyList<KeyVisualInfo> KeysInfo { get; set; } = null!;
    public ContentDialog ContentDialog { get; set; } = null!;
}
