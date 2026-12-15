using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace PhoenixReadCopilot.Helpers;

internal static class DialogHelper
{
    public static void EnableLightDismiss(ContentDialog dialog)
    {
        dialog.Opened += OnOpened;
        dialog.Closed += OnClosed;
        return;

        void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
        {
            FrameworkElement? root = VisualTreeHelper.GetChild(sender, 0) as FrameworkElement;
            FrameworkElement? smokeLayer =
                root?.FindName("SmokeLayerBackground") as FrameworkElement;
            smokeLayer?.PointerPressed += OnPressed;
            return;

            void OnPressed(object s, PointerRoutedEventArgs a)
            {
                smokeLayer.PointerPressed -= OnPressed;
                sender.Hide();
            }
        }

        void OnClosed(ContentDialog sender, ContentDialogClosedEventArgs args)
        {
            sender.Opened -= OnOpened;
            sender.Closed -= OnClosed;
        }
    }
}
