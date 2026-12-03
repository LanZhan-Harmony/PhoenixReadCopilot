using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.Helpers;

/// <summary>
/// 卡片悬停状态追踪附加属性（用于悬停时显示多选框）.
/// </summary>
public static class HoverSelectionHelper
{
    public static bool GetEnable(DependencyObject obj) => (bool)obj.GetValue(EnableProperty);

    public static void SetEnable(DependencyObject obj, bool value) =>
        obj.SetValue(EnableProperty, value);

    public static readonly DependencyProperty EnableProperty = DependencyProperty.RegisterAttached(
        "Enable",
        typeof(bool),
        typeof(HoverSelectionHelper),
        new PropertyMetadata(false, OnEnableChanged)
    );

    private static void OnEnableChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
        {
            return;
        }

        element.PointerEntered -= OnPointerEntered;
        element.PointerExited -= OnPointerExited;

        if (e.NewValue is true)
        {
            element.PointerEntered += OnPointerEntered;
            element.PointerExited += OnPointerExited;
        }
    }

    private static void OnPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: UserSpaceManageableItemViewModel vm })
        {
            vm.IsPointerOver = true;
        }
    }

    private static void OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: UserSpaceManageableItemViewModel vm })
        {
            vm.IsPointerOver = false;
        }
    }
}
