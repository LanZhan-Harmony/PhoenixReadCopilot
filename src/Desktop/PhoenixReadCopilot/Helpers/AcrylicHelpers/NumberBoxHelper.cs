using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace PhoenixReadCopilot.Helpers.AcrylicHelpers;

/// <summary>
/// 为 <see cref="NumberBox"/> 增减弹窗启用亚克力背景的附加属性辅助类.
/// </summary>
public static class NumberBoxHelper
{
    public static readonly DependencyProperty AcrylicWorkaroundProperty =
        DependencyProperty.RegisterAttached(
            "AcrylicWorkaround",
            typeof(bool),
            typeof(NumberBoxHelper),
            new PropertyMetadata(false, OnAcrylicWorkaroundChanged)
        );

    public static bool GetAcrylicWorkaround(NumberBox numberBox) =>
        (bool)numberBox.GetValue(AcrylicWorkaroundProperty);

    public static void SetAcrylicWorkaround(NumberBox numberBox, bool value) =>
        numberBox.SetValue(AcrylicWorkaroundProperty, value);

    private static void OnAcrylicWorkaroundChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (e.NewValue is not true || d is not NumberBox numberBox)
        {
            return;
        }

        static void onLoaded(object sender, RoutedEventArgs _)
        {
            if (sender is not NumberBox box)
            {
                return;
            }

            box.Loaded -= onLoaded;
            if (
                VisualTreeHelper.GetChildrenCount(box) == 0
                || VisualTreeHelper.GetChild(box, 0) is not FrameworkElement templateRoot
                || templateRoot.FindName("PopupContentRoot") is not Grid popupContentRoot
            )
            {
                return;
            }

            if (
                popupContentRoot.Children.Count > 0
                && popupContentRoot.Children[0] is AcrylicVisual
            )
            {
                return;
            }

            AcrylicVisual acrylicVisual = new();
            acrylicVisual.BindCornerRadius(popupContentRoot);
            AcrylicGridHelper.SpanGrid(
                acrylicVisual,
                popupContentRoot,
                spanRows: true,
                spanColumns: false
            );

            Thickness padding = popupContentRoot.Padding;
            acrylicVisual.Margin = new Thickness(
                -padding.Left,
                -padding.Top,
                -padding.Right,
                -padding.Bottom
            );
            acrylicVisual.AttachThemeOwner(box);

            popupContentRoot.Children.Insert(0, acrylicVisual);
        }

        numberBox.Loaded += onLoaded;
    }
}
