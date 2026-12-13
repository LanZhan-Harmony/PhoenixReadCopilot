using Windows.UI.Composition;
using WinUIEx;

namespace PhoenixReadCopilot.Helpers.Backdrops;

/// <summary>
/// 窗口背景模糊材质.
/// </summary>
internal sealed partial class BlurredBackdrop : CompositionBrushBackdrop
{
    protected override CompositionBrush CreateBrush(Compositor compositor) =>
        compositor.CreateHostBackdropBrush();
}
