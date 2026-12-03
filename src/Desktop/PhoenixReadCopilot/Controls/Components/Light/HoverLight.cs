using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace PhoenixReadCopilot.Controls.Components;

internal partial class HoverLight : XamlLight
{
    private static readonly string Id = typeof(HoverLight).FullName!;

    private ScalarKeyFrameAnimation? _intensityForwardAnimation;
    private ScalarKeyFrameAnimation? _intensityBackwardAnimation;
    private PointerEventHandler? _onPointerEntered;
    private PointerEventHandler? _onPointerMoved;
    private PointerEventHandler? _onPointerExited;
    private bool _isPointerInside;
    private int _fadeVersion;

    protected override void OnConnected(UIElement targetElement)
    {
        Compositor compositor = CompositionTarget.GetCompositorForCurrentThread();

        // Create SpotLight and bind its coordinate space to the target element
        SpotLight spotLight = compositor.CreateSpotLight();
        spotLight.CoordinateSpace = ElementCompositionPreview.GetElementVisual(targetElement);
        spotLight.InnerConeAngleInDegrees = 50f;
        spotLight.InnerConeColor = Colors.FloralWhite;
        spotLight.OuterConeAngleInDegrees = 20f;
        spotLight.ConstantAttenuation = 1f;
        spotLight.LinearAttenuation = 0.253f;
        spotLight.QuadraticAttenuation = 0.58f;
        spotLight.InnerConeIntensity = 0f;
        spotLight.OuterConeIntensity = 0f;
        spotLight.IsEnabled = false;

        CompositionLight = spotLight;

        _intensityForwardAnimation = compositor.CreateScalarKeyFrameAnimation();
        _intensityForwardAnimation.InsertKeyFrame(1f, 1f);
        _intensityForwardAnimation.Duration = TimeSpan.FromMilliseconds(150);

        _intensityBackwardAnimation = compositor.CreateScalarKeyFrameAnimation();
        _intensityBackwardAnimation.InsertKeyFrame(1f, 0f);
        _intensityBackwardAnimation.Duration = TimeSpan.FromMilliseconds(300);

        _onPointerEntered = OnPointerEntered;
        _onPointerMoved = OnPointerMoved;
        _onPointerExited = OnPointerExited;

        targetElement.AddHandler(
            UIElement.PointerEnteredEvent,
            _onPointerEntered,
            handledEventsToo: true
        );
        targetElement.AddHandler(
            UIElement.PointerMovedEvent,
            _onPointerMoved,
            handledEventsToo: true
        );
        targetElement.AddHandler(
            UIElement.PointerExitedEvent,
            _onPointerExited,
            handledEventsToo: true
        );

        AddTargetElement(GetId(), targetElement);
    }

    private void UpdateLightPosition(UIElement element, PointerRoutedEventArgs e)
    {
        if (CompositionLight is not SpotLight spotLight)
        {
            return;
        }

        Point position = e.GetCurrentPoint(element).Position;
        float height = e.Pointer.PointerDeviceType == PointerDeviceType.Touch ? 15.0f : 100.0f;
        spotLight.Offset = new Vector3((float)position.X, (float)position.Y, height);
    }

    private void ShowLight(UIElement element, PointerRoutedEventArgs e)
    {
        if (CompositionLight is not SpotLight spotLight)
        {
            return;
        }

        _isPointerInside = true;
        _fadeVersion++;
        UpdateLightPosition(element, e);
        spotLight.IsEnabled = true;

        if (_intensityForwardAnimation is not null)
        {
            spotLight.StartAnimation("InnerConeIntensity", _intensityForwardAnimation);
            spotLight.StartAnimation("OuterConeIntensity", _intensityForwardAnimation);
        }
    }

    private void OnPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (sender is UIElement element)
        {
            ShowLight(element, e);
        }
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (sender is not UIElement element)
        {
            return;
        }

        if (!_isPointerInside)
        {
            ShowLight(element, e);
        }
        else
        {
            UpdateLightPosition(element, e);
        }
    }

    private void OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (!_isPointerInside || CompositionLight is not SpotLight spotLight)
        {
            return;
        }

        _isPointerInside = false;
        int currentVersion = ++_fadeVersion;

        if (_intensityBackwardAnimation is null)
        {
            spotLight.InnerConeIntensity = 0f;
            spotLight.OuterConeIntensity = 0f;
            spotLight.IsEnabled = false;
            return;
        }

        CompositionScopedBatch batch = spotLight.Compositor.CreateScopedBatch(
            CompositionBatchTypes.Animation
        );
        spotLight.StartAnimation("InnerConeIntensity", _intensityBackwardAnimation);
        spotLight.StartAnimation("OuterConeIntensity", _intensityBackwardAnimation);
        batch.End();

        batch.Completed += (object batchSender, CompositionBatchCompletedEventArgs batchArgs) =>
        {
            if (_fadeVersion == currentVersion && CompositionLight is SpotLight activeSpotLight)
            {
                activeSpotLight.IsEnabled = false;
            }

            batch.Dispose();
        };
    }

    protected override void OnDisconnected(UIElement oldElement)
    {
        _isPointerInside = false;
        _fadeVersion++;

        if (_onPointerEntered is not null)
        {
            oldElement.RemoveHandler(UIElement.PointerEnteredEvent, _onPointerEntered);
        }

        if (_onPointerMoved is not null)
        {
            oldElement.RemoveHandler(UIElement.PointerMovedEvent, _onPointerMoved);
        }

        if (_onPointerExited is not null)
        {
            oldElement.RemoveHandler(UIElement.PointerExitedEvent, _onPointerExited);
        }

        RemoveTargetElement(GetId(), oldElement);
        CompositionLight?.Dispose();
        CompositionLight = null;

        _intensityForwardAnimation?.Dispose();
        _intensityForwardAnimation = null;
        _intensityBackwardAnimation?.Dispose();
        _intensityBackwardAnimation = null;
    }

    protected override string GetId()
    {
        return Id;
    }
}
