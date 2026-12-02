using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace PhoenixReadCopilot.Helpers;

internal static class DialogHelper
{
    public static void EnableLightDismiss(ContentDialog dialog)
    {
        void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
        {
            FrameworkElement? root = VisualTreeHelper.GetChild(sender, 0) as FrameworkElement;
            FrameworkElement? smokeLayer =
                root?.FindName("SmokeLayerBackground") as FrameworkElement;
            void OnPressed(object s, PointerRoutedEventArgs a)
            {
                smokeLayer.PointerPressed -= OnPressed;
                sender.Hide();
            }
            smokeLayer?.PointerPressed += OnPressed;
        }

        void OnClosed(ContentDialog sender, ContentDialogClosedEventArgs args)
        {
            sender.Opened -= OnOpened;
            sender.Closed -= OnClosed;
        }

        dialog.Opened += OnOpened;
        dialog.Closed += OnClosed;
    }
}
