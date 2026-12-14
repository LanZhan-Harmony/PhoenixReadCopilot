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

    private UIElement? _coordinateElement;
    private ScalarKeyFrameAnimation? _intensityForwardAnimation;
    private ScalarKeyFrameAnimation? _intensityBackwardAnimation;
    private PointerEventHandler? _onPointerEntered;
    private PointerEventHandler? _onPointerMoved;
    private PointerEventHandler? _onPointerExited;
    private bool _isPointerInside;
    private int _fadeVersion;

    /// <summary>
    /// 是否在 OnConnected 时自动将宿主元素设为光照目标；共享模式（挂在父面板上）应设为 false.
    /// </summary>
    public bool AutoTargetConnectedElement { get; init; } = true;

    /// <summary>
    /// 共享光照模式下的坐标系与指针事件宿主元素；为 null 时使用连接元素.
    /// </summary>
    public UIElement? CoordinateSource { get; init; }

    /// <summary>
    /// 将指定子元素加入聚光灯照射目标.
    /// </summary>
    public void AttachTarget(UIElement element)
    {
        AddTargetElement(GetId(), element);
    }

    /// <summary>
    /// 将指定子元素从聚光灯照射目标移除.
    /// </summary>
    public void DetachTarget(UIElement element)
    {
        RemoveTargetElement(GetId(), element);
    }

    protected override void OnConnected(UIElement targetElement)
    {
        if (CompositionLight is null)
        {
            Compositor compositor = CompositionTarget.GetCompositorForCurrentThread();
            UIElement coordinateElement = CoordinateSource ?? targetElement;
            _coordinateElement = coordinateElement;

            // Create SpotLight and bind its coordinate space to the coordinate element
            SpotLight spotLight = compositor.CreateSpotLight();
            spotLight.CoordinateSpace = ElementCompositionPreview.GetElementVisual(
                coordinateElement
            );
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

            coordinateElement.AddHandler(
                UIElement.PointerEnteredEvent,
                _onPointerEntered,
                handledEventsToo: true
            );
            coordinateElement.AddHandler(
                UIElement.PointerMovedEvent,
                _onPointerMoved,
                handledEventsToo: true
            );
            coordinateElement.AddHandler(
                UIElement.PointerExitedEvent,
                _onPointerExited,
                handledEventsToo: true
            );
        }

        if (AutoTargetConnectedElement)
        {
            AddTargetElement(GetId(), targetElement);
        }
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

        batch.Completed += (_, _) =>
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
        if (AutoTargetConnectedElement)
        {
            RemoveTargetElement(GetId(), oldElement);
        }

        _isPointerInside = false;
        _fadeVersion++;

        if (_coordinateElement is not null)
        {
            if (_onPointerEntered is not null)
            {
                _coordinateElement.RemoveHandler(UIElement.PointerEnteredEvent, _onPointerEntered);
            }

            if (_onPointerMoved is not null)
            {
                _coordinateElement.RemoveHandler(UIElement.PointerMovedEvent, _onPointerMoved);
            }

            if (_onPointerExited is not null)
            {
                _coordinateElement.RemoveHandler(UIElement.PointerExitedEvent, _onPointerExited);
            }

            _coordinateElement = null;
        }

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
