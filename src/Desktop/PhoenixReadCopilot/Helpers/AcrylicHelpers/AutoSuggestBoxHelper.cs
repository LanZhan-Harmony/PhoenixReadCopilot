using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace PhoenixReadCopilot.Helpers.AcrylicHelpers;

/// <summary>
/// 为 <see cref="AutoSuggestBox"/> 建议弹窗启用亚克力背景的附加属性辅助类.
/// </summary>
public static class AutoSuggestBoxHelper
{
    public static readonly DependencyProperty AcrylicWorkaroundProperty =
        DependencyProperty.RegisterAttached(
            "AcrylicWorkaround",
            typeof(bool),
            typeof(AutoSuggestBoxHelper),
            new PropertyMetadata(false, OnAcrylicWorkaroundChanged)
        );

    public static bool GetAcrylicWorkaround(AutoSuggestBox autoSuggestBox) =>
        (bool)autoSuggestBox.GetValue(AcrylicWorkaroundProperty);

    public static void SetAcrylicWorkaround(AutoSuggestBox autoSuggestBox, bool value) =>
        autoSuggestBox.SetValue(AcrylicWorkaroundProperty, value);

    private static void OnAcrylicWorkaroundChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (e.NewValue is not true || d is not AutoSuggestBox autoSuggestBox)
        {
            return;
        }

        WeakReference<AutoSuggestBox> boxRef = new(autoSuggestBox);

        void onLayoutUpdated(object? _1, object _2)
        {
            if (!boxRef.TryGetTarget(out AutoSuggestBox? box))
            {
                return;
            }

            Popup? popup = box.GetFirstDescendantOfType<Popup>("SuggestionsPopup");
            if (popup?.FindName("SuggestionsContainer") is not Border border)
            {
                return;
            }

            box.LayoutUpdated -= onLayoutUpdated;
            border.Padding = new Thickness(0);
            border.Background = new SolidColorBrush(Colors.Transparent);

            void onBorderLoaded(object sender, RoutedEventArgs _)
            {
                if (sender is not Border loadedBorder)
                {
                    return;
                }

                loadedBorder.Loaded -= onBorderLoaded;
                if (
                    loadedBorder.Child is Grid existingGrid
                    && existingGrid.Children.Count > 0
                    && existingGrid.Children[0] is AcrylicVisual
                )
                {
                    return;
                }

                UIElement? originalChild = loadedBorder.Child;
                Grid scrollGrid = new();
                loadedBorder.Child = scrollGrid;

                AcrylicVisual acrylicVisual = new();
                acrylicVisual.BindCornerRadius(loadedBorder);
                if (boxRef.TryGetTarget(out AutoSuggestBox? targetBox))
                {
                    acrylicVisual.AttachThemeOwner(targetBox);
                }

                scrollGrid.Children.Add(acrylicVisual);
                if (originalChild is not null)
                {
                    scrollGrid.Children.Add(originalChild);
                }
            }

            border.Loaded += onBorderLoaded;
        }

        autoSuggestBox.LayoutUpdated += onLayoutUpdated;
    }
}
