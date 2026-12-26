using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace PhoenixReadCopilot.Helpers.AcrylicHelpers;

/// <summary>
/// 为 <see cref="Flyout"/> 启用亚克力背景的附加属性辅助类.
/// </summary>
public static class FlyoutHelper
{
    public static readonly DependencyProperty AcrylicWorkaroundProperty =
        DependencyProperty.RegisterAttached(
            "AcrylicWorkaround",
            typeof(bool),
            typeof(FlyoutHelper),
            new PropertyMetadata(false, OnAcrylicWorkaroundChanged)
        );

    public static bool GetAcrylicWorkaround(Flyout flyout) =>
        (bool)flyout.GetValue(AcrylicWorkaroundProperty);

    public static void SetAcrylicWorkaround(Flyout flyout, bool value) =>
        flyout.SetValue(AcrylicWorkaroundProperty, value);

    private static void OnAcrylicWorkaroundChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (e.NewValue is not true || d is not Flyout flyout)
        {
            return;
        }

        flyout.ShouldConstrainToRootBounds = false;
        flyout.SystemBackdrop = new DesktopAcrylicBackdrop();
        flyout.Opening += OnFlyoutOpening;
    }

    private static void OnFlyoutOpening(object? sender, object e)
    {
        if (sender is not Flyout flyout)
        {
            return;
        }

        flyout.Opening -= OnFlyoutOpening;

        if (
            !Application.Current.Resources.TryGetValue(
                "DefaultFlyoutPresenterStyle",
                out object? styleObj
            ) || styleObj is not Style defaultStyle
        )
        {
            return;
        }

        Style previousStyle = flyout.FlyoutPresenterStyle;
        Style transparentStyle = new(typeof(FlyoutPresenter))
        {
            BasedOn = previousStyle ?? defaultStyle,
        };
        transparentStyle.Setters.Add(
            new Setter(Control.BackgroundProperty, new SolidColorBrush(Colors.Transparent))
        );

        flyout.FlyoutPresenterStyle = transparentStyle;
    }
}
