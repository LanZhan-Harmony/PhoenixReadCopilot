using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.UI;
using Windows.UI.ViewManagement;
using Windows.Win32;
using Windows.Win32.Foundation;
using WinRT.Interop;

namespace PhoenixReadCopilot.Helpers;

internal sealed partial class TitleBarHelper
{
    private const nuint WAINACTIVE = 0x00;
    private const nuint WAACTIVE = 0x01;
    private const uint WMACTIVATE = 0x0006;

    public static void UpdateTitleBar(Window window, AppWindowTitleBar titleBar, ElementTheme theme)
    {
        if (!AppWindowTitleBar.IsCustomizationSupported())
        {
            return;
        }

        if (theme == ElementTheme.Default)
        {
            UISettings uiSettings = new();
            Color background = uiSettings.GetColorValue(UIColorType.Background);
            theme = background == Colors.White ? ElementTheme.Light : ElementTheme.Dark;
        }

        titleBar.ButtonForegroundColor = theme switch
        {
            ElementTheme.Dark => Colors.White,
            ElementTheme.Light => Colors.Black,
            _ => Colors.Transparent,
        };

        titleBar.ButtonHoverForegroundColor = theme switch
        {
            ElementTheme.Dark => Colors.White,
            ElementTheme.Light => Colors.Black,
            _ => Colors.Transparent,
        };

        titleBar.ButtonHoverBackgroundColor = theme switch
        {
            ElementTheme.Dark => Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF),
            ElementTheme.Light => Color.FromArgb(0x33, 0x00, 0x00, 0x00),
            _ => Colors.Transparent,
        };

        titleBar.ButtonPressedBackgroundColor = theme switch
        {
            ElementTheme.Dark => Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF),
            ElementTheme.Light => Color.FromArgb(0x66, 0x00, 0x00, 0x00),
            _ => Colors.Transparent,
        };

        titleBar.BackgroundColor = Colors.Transparent;

        HWND hwnd = new(WindowNative.GetWindowHandle(window));
        if (hwnd == PInvoke.GetActiveWindow())
        {
            PInvoke.SendMessage(hwnd, WMACTIVATE, WAINACTIVE, nint.Zero);
            PInvoke.SendMessage(hwnd, WMACTIVATE, WAACTIVE, nint.Zero);
        }
        else
        {
            PInvoke.SendMessage(hwnd, WMACTIVATE, WAACTIVE, nint.Zero);
            PInvoke.SendMessage(hwnd, WMACTIVATE, WAINACTIVE, nint.Zero);
        }
    }
}
