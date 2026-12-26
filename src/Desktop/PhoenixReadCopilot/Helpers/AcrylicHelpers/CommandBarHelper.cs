using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace PhoenixReadCopilot.Helpers.AcrylicHelpers;

/// <summary>
/// 为 <see cref="CommandBar"/> 溢出弹窗启用亚克力背景的附加属性辅助类.
/// </summary>
public static class CommandBarHelper
{
    public static readonly DependencyProperty AcrylicWorkaroundProperty =
        DependencyProperty.RegisterAttached(
            "AcrylicWorkaround",
            typeof(bool),
            typeof(CommandBarHelper),
            new PropertyMetadata(false, OnAcrylicWorkaroundChanged)
        );

    public static bool GetAcrylicWorkaround(CommandBar commandBar) =>
        (bool)commandBar.GetValue(AcrylicWorkaroundProperty);

    public static void SetAcrylicWorkaround(CommandBar commandBar, bool value) =>
        commandBar.SetValue(AcrylicWorkaroundProperty, value);

    private static void OnAcrylicWorkaroundChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (e.NewValue is not true || d is not CommandBar commandBar)
        {
            return;
        }

        void onLoaded(object sender, RoutedEventArgs _)
        {
            if (sender is not CommandBar bar)
            {
                return;
            }

            bar.Loaded -= onLoaded;
            Popup? overflowPopup = bar.GetFirstDescendantOfType<Popup>("OverflowPopup");
            if (overflowPopup is null)
            {
                return;
            }

            WeakReference<CommandBar> barRef = new(bar);
            void onOpened(object? popupSender, object _)
            {
                if (popupSender is not Popup popup)
                {
                    return;
                }

                popup.Opened -= onOpened;
                if (
                    popup.FindName("SecondaryItemsControl")
                        is not CommandBarOverflowPresenter secondaryItemsControl
                    || popup.FindName("SecondaryItemsControlShadowWrapper")
                        is not Grid overflowContentRoot
                )
                {
                    return;
                }

                if (
                    overflowContentRoot.Children.Count > 0
                    && overflowContentRoot.Children[0] is AcrylicVisual
                )
                {
                    return;
                }

                AcrylicVisual acrylicVisual = new();
                acrylicVisual.BindCornerRadius(secondaryItemsControl);
                if (barRef.TryGetTarget(out CommandBar? targetBar))
                {
                    acrylicVisual.AttachThemeOwner(targetBar);
                }

                overflowContentRoot.Children.Insert(0, acrylicVisual);
                secondaryItemsControl.Background = new SolidColorBrush(Colors.Transparent);
            }

            overflowPopup.Opened += onOpened;
        }

        commandBar.Loaded += onLoaded;
    }
}
