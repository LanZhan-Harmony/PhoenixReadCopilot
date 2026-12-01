using System.Numerics;
using Microsoft.UI.Composition;
using Windows.UI;

namespace PhoenixReadCopilot.Controls.Components;

internal sealed class RevealBrush
{
    public static readonly Vector2 NormalRevealRadius = new(75f, 75f);

    public CompositionRadialGradientBrush Brush { get; }

    public RevealBrush(Compositor compositor)
    {
        Brush = compositor.CreateRadialGradientBrush();

        Brush.ColorStops.Add(
            compositor.CreateColorGradientStop(0.0f, Color.FromArgb(255, 0xb9, 0xb9, 0xb9))
        );
        Brush.ColorStops.Add(
            compositor.CreateColorGradientStop(1.0f, Color.FromArgb(0, 0xb9, 0xb9, 0xb9))
        );

        Brush.EllipseRadius = NormalRevealRadius;
        Brush.MappingMode = CompositionMappingMode.Absolute;
    }

    public void StartAnimation(string propertyName, CompositionAnimation animation)
    {
        Brush.StartAnimation(propertyName, animation);
    }
}
