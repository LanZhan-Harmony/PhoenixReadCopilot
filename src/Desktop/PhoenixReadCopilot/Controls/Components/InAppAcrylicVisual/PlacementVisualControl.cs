using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;

namespace PhoenixReadCopilot.Controls.Components;

public abstract partial class PlacementVisualControl : Control
{
    private RectangleClip? _clip;
    private long _cornerRadiusCallbackToken;

    protected Visual? PlacementVisual { get; set; }

    protected void BindPlacementVisual()
    {
        if (PlacementVisual is null)
        {
            return;
        }

        if (_cornerRadiusCallbackToken == 0)
        {
            _cornerRadiusCallbackToken = RegisterPropertyChangedCallback(
                CornerRadiusProperty,
                OnCornerRadiusChanged
            );
        }

        Visual hostVisual = ElementCompositionPreview.GetElementVisual(this);
        ExpressionAnimation sizeAnimation = hostVisual.Compositor.CreateExpressionAnimation(
            "host.Size"
        );
        sizeAnimation.SetReferenceParameter("host", hostVisual);
        PlacementVisual.StartAnimation("Size", sizeAnimation);

        if (HasNonZeroCornerRadius(CornerRadius) || _clip is not null)
        {
            ApplyCornerRadiusClip();
        }
    }

    protected void UnbindPlacementVisual()
    {
        if (_cornerRadiusCallbackToken != 0)
        {
            UnregisterPropertyChangedCallback(CornerRadiusProperty, _cornerRadiusCallbackToken);
            _cornerRadiusCallbackToken = 0;
        }

        if (PlacementVisual is not null)
        {
            PlacementVisual.StopAnimation("Size");
            PlacementVisual.Clip = null;
        }

        if (_clip is not null)
        {
            _clip.StopAnimation("Right");
            _clip.StopAnimation("Bottom");
            _clip.Dispose();
            _clip = null;
        }

        PlacementVisual = null;
    }

    private void OnCornerRadiusChanged(DependencyObject sender, DependencyProperty dp)
    {
        if (PlacementVisual is null)
        {
            return;
        }

        if (_clip is not null || HasNonZeroCornerRadius(CornerRadius))
        {
            ApplyCornerRadiusClip();
        }
    }

    private void ApplyCornerRadiusClip()
    {
        if (_clip is null)
        {
            Visual hostVisual = ElementCompositionPreview.GetElementVisual(this);
            Compositor compositor = hostVisual.Compositor;
            _clip = compositor.CreateRectangleClip();

            ExpressionAnimation rightAnimation = compositor.CreateExpressionAnimation(
                "host.Size.X"
            );
            rightAnimation.SetReferenceParameter("host", hostVisual);
            _clip.StartAnimation("Right", rightAnimation);

            ExpressionAnimation bottomAnimation = compositor.CreateExpressionAnimation(
                "host.Size.Y"
            );
            bottomAnimation.SetReferenceParameter("host", hostVisual);
            _clip.StartAnimation("Bottom", bottomAnimation);
        }

        PlacementVisual?.Clip = _clip;

        CornerRadius radius = CornerRadius;
        _clip.TopLeftRadius = new Vector2((float)radius.TopLeft);
        _clip.TopRightRadius = new Vector2((float)radius.TopRight);
        _clip.BottomLeftRadius = new Vector2((float)radius.BottomLeft);
        _clip.BottomRightRadius = new Vector2((float)radius.BottomRight);
    }

    private static bool HasNonZeroCornerRadius(CornerRadius radius)
    {
        return radius.TopLeft > 0
            || radius.TopRight > 0
            || radius.BottomLeft > 0
            || radius.BottomRight > 0;
    }
}
