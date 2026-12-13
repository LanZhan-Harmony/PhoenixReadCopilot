using Windows.UI;
using Windows.UI.Composition;
using WinUIEx;

namespace PhoenixReadCopilot.Helpers.Backdrops;

/// <summary>
/// 纯色窗口背景材质（支持实时更新颜色）.
/// </summary>
internal sealed partial class SolidColorBackdrop(Color initialColor) : CompositionBrushBackdrop
{
    private CompositionColorBrush? _brush;
    private Color _color = initialColor;

    /// <summary>
    /// 更新纯色背景颜色.
    /// </summary>
    /// <param name="color">目标颜色.</param>
    public void UpdateColor(Color color)
    {
        _color = color;
        _brush?.Color = color;
    }

    protected override CompositionBrush CreateBrush(Compositor compositor)
    {
        _brush = compositor.CreateColorBrush(_color);
        return _brush;
    }
}
