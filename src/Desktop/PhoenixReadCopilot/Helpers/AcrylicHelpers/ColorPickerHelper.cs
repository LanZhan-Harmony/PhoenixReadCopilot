using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Shapes;

namespace PhoenixReadCopilot.Helpers.AcrylicHelpers;

/// <summary>
/// 为 <see cref="ColorPicker"/> 内部控件启用亚克力背景与提示关闭修复的附加属性辅助类.
/// </summary>
public static class ColorPickerHelper
{
    public static readonly DependencyProperty AcrylicWorkaroundProperty =
        DependencyProperty.RegisterAttached(
            "AcrylicWorkaround",
            typeof(bool),
            typeof(ColorPickerHelper),
            new PropertyMetadata(false, OnAcrylicWorkaroundChanged)
        );

    public static readonly DependencyProperty ToolTipDismissWorkaroundProperty =
        DependencyProperty.RegisterAttached(
            "ToolTipDismissWorkaround",
            typeof(bool),
            typeof(ColorPickerHelper),
            new PropertyMetadata(false, OnToolTipDismissWorkaroundChanged)
        );

    public static bool GetAcrylicWorkaround(ColorPicker colorPicker) =>
        (bool)colorPicker.GetValue(AcrylicWorkaroundProperty);

    public static void SetAcrylicWorkaround(ColorPicker colorPicker, bool value) =>
        colorPicker.SetValue(AcrylicWorkaroundProperty, value);

    public static bool GetToolTipDismissWorkaround(ColorPicker colorPicker) =>
        (bool)colorPicker.GetValue(ToolTipDismissWorkaroundProperty);

    public static void SetToolTipDismissWorkaround(ColorPicker colorPicker, bool value) =>
        colorPicker.SetValue(ToolTipDismissWorkaroundProperty, value);

    private static void OnAcrylicWorkaroundChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (e.NewValue is not true || d is not ColorPicker colorPicker)
        {
            return;
        }

        static void onLoaded(object sender, RoutedEventArgs _)
        {
            if (sender is not ColorPicker picker)
            {
                return;
            }

            picker.Loaded -= onLoaded;
            picker.ApplyTemplate();

            if (picker.GetFirstDescendantOfType<ColorSpectrum>("ColorSpectrum") is { } spectrum)
            {
                ApplyAcrylic(spectrum);
            }

            if (picker.GetFirstDescendantOfType<Slider>("ThirdDimensionSlider") is { } thirdSlider)
            {
                ApplyAcrylic(thirdSlider);
            }

            if (picker.GetFirstDescendantOfType<Slider>("AlphaSlider") is { } alphaSlider)
            {
                ApplyAcrylic(alphaSlider);
            }

            if (
                picker.GetFirstDescendantOfType<ComboBox>("ColorRepresentationComboBox") is
                { } comboBox
            )
            {
                ComboBoxHelper.SetAcrylicWorkaround(comboBox, true);
            }
        }

        colorPicker.Loaded += onLoaded;
    }

    private static void OnToolTipDismissWorkaroundChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (e.NewValue is not true || d is not ColorPicker colorPicker)
        {
            return;
        }

        void onLoaded(object sender, RoutedEventArgs _)
        {
            if (sender is not ColorPicker picker)
            {
                return;
            }

            picker.Loaded -= onLoaded;
            picker.ApplyTemplate();

            if (
                picker.GetFirstDescendantOfType<ColorSpectrum>("ColorSpectrum")
                is not { } colorSpectrum
            )
            {
                return;
            }

            colorSpectrum.ApplyTemplate();
            if (
                colorSpectrum.GetFirstDescendantOfType<Ellipse>("SelectionEllipse")
                is not { } ellipse
            )
            {
                return;
            }

            if (ToolTipService.GetToolTip(ellipse) is not ToolTip tooltip)
            {
                return;
            }

            if (
                colorSpectrum.GetFirstDescendantOfType<Canvas>("InputTarget") is not { } inputTarget
            )
            {
                return;
            }

            WeakReference<ToolTip> tooltipRef = new(tooltip);
            void SetOpen(bool isOpen)
            {
                if (tooltipRef.TryGetTarget(out ToolTip? target))
                {
                    target.IsOpen = isOpen;
                }
            }

            inputTarget.AddHandler(
                UIElement.PointerPressedEvent,
                new PointerEventHandler((_, _) => SetOpen(true)),
                true
            );

            PointerEventHandler closeHandler = new((_, _) => SetOpen(false));
            inputTarget.AddHandler(UIElement.PointerReleasedEvent, closeHandler, true);
            inputTarget.AddHandler(UIElement.PointerCaptureLostEvent, closeHandler, true);
        }

        colorPicker.Loaded += onLoaded;
    }

    private static void ApplyAcrylic(ColorSpectrum colorSpectrum)
    {
        colorSpectrum.ApplyTemplate();
        Ellipse? ellipse = colorSpectrum.GetFirstDescendantOfType<Ellipse>("SelectionEllipse");
        ApplyAcrylicToOwnedToolTip(ellipse);
    }

    private static void ApplyAcrylic(Slider slider)
    {
        slider.ApplyTemplate();
        ApplyAcrylicToOwnedToolTip(slider.GetFirstDescendantOfType<Thumb>("HorizontalThumb"));
        ApplyAcrylicToOwnedToolTip(slider.GetFirstDescendantOfType<Thumb>("VerticalThumb"));
    }

    private static void ApplyAcrylicToOwnedToolTip(DependencyObject? tooltipOwner)
    {
        if (tooltipOwner is not null && ToolTipService.GetToolTip(tooltipOwner) is ToolTip tooltip)
        {
            ToolTipHelper.SetAcrylicWorkaround(tooltip, true);
        }
    }
}
