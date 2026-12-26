using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace PhoenixReadCopilot.Helpers.AcrylicHelpers;

/// <summary>
/// 为 <see cref="Slider"/> 滑块数值提示启用亚克力背景的附加属性辅助类.
/// </summary>
public static class SliderHelper
{
    public static readonly DependencyProperty AcrylicWorkaroundProperty =
        DependencyProperty.RegisterAttached(
            "AcrylicWorkaround",
            typeof(bool),
            typeof(SliderHelper),
            new PropertyMetadata(false, OnAcrylicWorkaroundChanged)
        );

    public static bool GetAcrylicWorkaround(Slider slider) =>
        (bool)slider.GetValue(AcrylicWorkaroundProperty);

    public static void SetAcrylicWorkaround(Slider slider, bool value) =>
        slider.SetValue(AcrylicWorkaroundProperty, value);

    private static void OnAcrylicWorkaroundChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (e.NewValue is not true || d is not Slider slider)
        {
            return;
        }

        static void onLoaded(object sender, RoutedEventArgs _)
        {
            if (sender is not Slider target)
            {
                return;
            }

            target.Loaded -= onLoaded;
            if (target.GetFirstDescendantOfType<Thumb>("HorizontalThumb") is { } horizontalThumb)
            {
                ApplyThumbAcrylic(horizontalThumb);
            }

            if (target.GetFirstDescendantOfType<Thumb>("VerticalThumb") is { } verticalThumb)
            {
                ApplyThumbAcrylic(verticalThumb);
            }
        }

        slider.Loaded += onLoaded;
    }

    private static void ApplyThumbAcrylic(Thumb thumb)
    {
        if (ToolTipService.GetToolTip(thumb) is ToolTip tooltip)
        {
            ToolTipHelper.SetAcrylicWorkaround(tooltip, true);
        }
    }
}
