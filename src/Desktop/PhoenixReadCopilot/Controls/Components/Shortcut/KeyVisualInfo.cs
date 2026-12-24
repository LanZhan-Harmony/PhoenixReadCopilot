using Windows.System;

namespace PhoenixReadCopilot.Controls.Components;

public partial class KeyVisualInfo
{
    public VirtualKey? Key { get; set; }
    public string KeyName { get; set; } = null!;

    public override string ToString()
    {
        return KeyName;
    }
}
