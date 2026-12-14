using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace PhoenixReadCopilot.Controls.Components;

internal partial class AmbLight : XamlLight
{
    private static readonly string Id = typeof(AmbLight).FullName!;

    /// <summary>
    /// 是否在 OnConnected 时自动将宿主元素设为光照目标；共享模式（挂在父面板上）应设为 false.
    /// </summary>
    public bool AutoTargetConnectedElement { get; init; } = true;

    /// <summary>
    /// 将指定子元素加入环境光照射目标.
    /// </summary>
    public void AttachTarget(UIElement element)
    {
        AddTargetElement(GetId(), element);
    }

    /// <summary>
    /// 将指定子元素从环境光照射目标移除.
    /// </summary>
    public void DetachTarget(UIElement element)
    {
        RemoveTargetElement(GetId(), element);
    }

    protected override void OnConnected(UIElement newElement)
    {
        if (CompositionLight is null)
        {
            Compositor compositor = CompositionTarget.GetCompositorForCurrentThread();

            // Create AmbientLight and set its properties
            AmbientLight ambientLight = compositor.CreateAmbientLight();
            ambientLight.Color = Colors.White;

            // Associate CompositionLight with XamlLight
            CompositionLight = ambientLight;
        }

        if (AutoTargetConnectedElement)
        {
            AddTargetElement(GetId(), newElement);
        }
    }

    protected override void OnDisconnected(UIElement oldElement)
    {
        if (AutoTargetConnectedElement)
        {
            RemoveTargetElement(GetId(), oldElement);
        }

        CompositionLight?.Dispose();
        CompositionLight = null;
    }

    protected override string GetId()
    {
        return Id;
    }
}
