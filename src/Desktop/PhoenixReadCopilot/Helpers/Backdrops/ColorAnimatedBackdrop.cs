using Microsoft.UI;
using Windows.UI;
using Windows.UI.Composition;
using WinUIEx;

namespace PhoenixReadCopilot.Helpers.Backdrops;

/// <summary>
/// 彩色循环渐变动画窗口背景材质.
/// </summary>
internal sealed partial class ColorAnimatedBackdrop : CompositionBrushBackdrop
{
    protected override CompositionBrush CreateBrush(Compositor compositor)
    {
        CompositionColorBrush brush = compositor.CreateColorBrush(Color.FromArgb(255, 255, 0, 0));
        ColorKeyFrameAnimation animation = compositor.CreateColorKeyFrameAnimation();
        LinearEasingFunction easing = compositor.CreateLinearEasingFunction();
        animation.InsertKeyFrame(0f, Colors.Red, easing);
        animation.InsertKeyFrame(0.333f, Colors.Green, easing);
        animation.InsertKeyFrame(0.667f, Colors.Blue, easing);
        animation.InsertKeyFrame(1f, Colors.Red, easing);
        animation.InterpolationColorSpace = CompositionColorSpace.Hsl;
        animation.Duration = TimeSpan.FromSeconds(15);
        animation.IterationBehavior = AnimationIterationBehavior.Forever;
        brush.StartAnimation("Color", animation);
        return brush;
    }
}
