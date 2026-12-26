using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace PhoenixReadCopilot.Helpers.AcrylicHelpers;

/// <summary>
/// 为 <see cref="ComboBox"/> 下拉弹窗启用亚克力背景的附加属性辅助类.
/// </summary>
public static class ComboBoxHelper
{
    public static readonly DependencyProperty AcrylicWorkaroundProperty =
        DependencyProperty.RegisterAttached(
            "AcrylicWorkaround",
            typeof(bool),
            typeof(ComboBoxHelper),
            new PropertyMetadata(false, OnAcrylicWorkaroundChanged)
        );

    public static bool GetAcrylicWorkaround(ComboBox comboBox) =>
        (bool)comboBox.GetValue(AcrylicWorkaroundProperty);

    public static void SetAcrylicWorkaround(ComboBox comboBox, bool value) =>
        comboBox.SetValue(AcrylicWorkaroundProperty, value);

    private static void OnAcrylicWorkaroundChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (e.NewValue is not true || d is not ComboBox comboBox)
        {
            return;
        }

        // 不能使用 Loaded，因为控件初始为 Collapsed 时找不到 Popup，转为 Visible 时 Loaded 不会再次触发.
        WeakReference<ComboBox> comboBoxRef = new(comboBox);
        void onLayoutUpdated(object? _1, object _2)
        {
            if (!comboBoxRef.TryGetTarget(out ComboBox? target))
            {
                return;
            }

            Popup? popup = target.GetFirstDescendantOfType<Popup>("Popup");
            if (popup?.FindName("PopupBorder") is not Border border)
            {
                return;
            }

            target.LayoutUpdated -= onLayoutUpdated;
            if (
                border.Child is Grid existingGrid
                && existingGrid.Children.Count > 0
                && existingGrid.Children[0] is AcrylicVisual
            )
            {
                return;
            }

            UIElement? oldBorderChild = border.Child;
            border.Child = null;

            AcrylicVisual acrylicVisual = new();
            acrylicVisual.BindCornerRadius(border);
            // 修复原版漏绑主题的问题：跟随 ComboBox 深浅色切换.
            acrylicVisual.AttachThemeOwner(target);

            Grid newChild = new();
            newChild.Children.Add(acrylicVisual);
            if (oldBorderChild is not null)
            {
                newChild.Children.Add(oldBorderChild);
            }

            border.Child = newChild;
        }

        comboBox.LayoutUpdated += onLayoutUpdated;
    }
}
