using System.Runtime.CompilerServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.ViewManagement;
using Windows.Win32;
using Windows.Win32.Foundation;
using WinRT.Interop;

namespace PhoenixReadCopilot.Helpers;

internal static class TitleBarHelper
{
    private const nuint WAINACTIVE = 0x00;
    private const nuint WAACTIVE = 0x01;
    private const uint WMACTIVATE = 0x0006;

    private static readonly ConditionalWeakTable<TitleBar, RightPaddingDpiTracker> _trackers = [];

    /// <summary>
    /// 是否启用自定义右侧系统按钮留白 DPI 修正.
    /// </summary>
    public static readonly DependencyProperty EnableRightPaddingDpiFixProperty =
        DependencyProperty.RegisterAttached(
            "EnableRightPaddingDpiFix",
            typeof(bool),
            typeof(TitleBarHelper),
            new PropertyMetadata(false, OnEnableRightPaddingDpiFixChanged)
        );

    /// <summary>
    /// 获取是否启用自定义右侧系统按钮留白 DPI 修正.
    /// </summary>
    public static bool GetEnableRightPaddingDpiFix(DependencyObject obj) =>
        (bool)obj.GetValue(EnableRightPaddingDpiFixProperty);

    /// <summary>
    /// 设置是否启用自定义右侧系统按钮留白 DPI 修正.
    /// </summary>
    public static void SetEnableRightPaddingDpiFix(DependencyObject obj, bool value) =>
        obj.SetValue(EnableRightPaddingDpiFixProperty, value);

    private static void OnEnableRightPaddingDpiFixChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is not TitleBar titleBar)
        {
            return;
        }

        if (e.NewValue is true)
        {
            RightPaddingDpiTracker tracker = _trackers.GetValue(
                titleBar,
                static tb => new RightPaddingDpiTracker(tb)
            );
            tracker.Attach();
        }
        else if (_trackers.TryGetValue(titleBar, out RightPaddingDpiTracker? tracker))
        {
            tracker.Detach();
            _trackers.Remove(titleBar);
        }
    }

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

    private sealed class RightPaddingDpiTracker(TitleBar titleBar)
    {
        private XamlRoot? _xamlRoot;
        private AppWindow? _appWindow;
        private bool _isAttached;

        public void Attach()
        {
            if (_isAttached)
            {
                return;
            }

            _isAttached = true;
            titleBar.Loaded += OnTitleBarLoaded;
            titleBar.Unloaded += OnTitleBarUnloaded;
            titleBar.SizeChanged += OnTitleBarSizeChanged;

            if (titleBar.IsLoaded)
            {
                HookWindowAndUpdate();
            }
        }

        public void Detach()
        {
            if (!_isAttached)
            {
                return;
            }

            _isAttached = false;
            titleBar.Loaded -= OnTitleBarLoaded;
            titleBar.Unloaded -= OnTitleBarUnloaded;
            titleBar.SizeChanged -= OnTitleBarSizeChanged;
            UnhookWindow();
        }

        private void OnTitleBarLoaded(object sender, RoutedEventArgs e) => HookWindowAndUpdate();

        private void OnTitleBarUnloaded(object sender, RoutedEventArgs e) => UnhookWindow();

        private void OnTitleBarSizeChanged(object sender, SizeChangedEventArgs e) =>
            UpdateRightPadding();

        private void OnXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) =>
            UpdateRightPadding();

        private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args) =>
            UpdateRightPadding();

        private void HookWindowAndUpdate()
        {
            XamlRoot? xamlRoot = titleBar.XamlRoot;
            if (!ReferenceEquals(_xamlRoot, xamlRoot))
            {
                if (_xamlRoot is not null)
                {
                    _xamlRoot.Changed -= OnXamlRootChanged;
                }

                _xamlRoot = xamlRoot;
                if (_xamlRoot is not null)
                {
                    _xamlRoot.Changed += OnXamlRootChanged;
                }
            }

            AppWindow? appWindow =
                xamlRoot?.ContentIslandEnvironment is { } env
                    ? AppWindow.GetFromWindowId(env.AppWindowId)
                    : null;
            if (!ReferenceEquals(_appWindow, appWindow))
            {
                if (_appWindow is not null)
                {
                    _appWindow.Changed -= OnAppWindowChanged;
                }

                _appWindow = appWindow;
                if (_appWindow is not null)
                {
                    _appWindow.Changed += OnAppWindowChanged;
                }
            }

            UpdateRightPadding();
        }

        private void UnhookWindow()
        {
            if (_xamlRoot is not null)
            {
                _xamlRoot.Changed -= OnXamlRootChanged;
                _xamlRoot = null;
            }

            if (_appWindow is not null)
            {
                _appWindow.Changed -= OnAppWindowChanged;
                _appWindow = null;
            }
        }

        private void UpdateRightPadding()
        {
            if (
                _xamlRoot is not { } xamlRoot
                || _appWindow is not { } appWindow
                || appWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized }
                || FindRightPaddingColumn() is not { } column
            )
            {
                return;
            }

            int rightInset = appWindow.TitleBar.RightInset;
            double scale = xamlRoot.RasterizationScale;
            if (rightInset < 0 || !double.IsFinite(scale) || scale <= 0)
            {
                return;
            }

            double targetWidth = rightInset / scale;
            if (!double.IsFinite(targetWidth) || targetWidth < 0)
            {
                return;
            }

            if (
                column.Width.GridUnitType != GridUnitType.Pixel
                || Math.Abs(column.Width.Value - targetWidth) > 0.1
            )
            {
                column.Width = new GridLength(targetWidth);
            }
        }

        private ColumnDefinition? FindRightPaddingColumn()
        {
            if (
                VisualTreeHelper.GetChildrenCount(titleBar) > 0
                && VisualTreeHelper.GetChild(titleBar, 0) is FrameworkElement layoutRoot
                && layoutRoot.FindName("CustomRightPaddingColumn") is ColumnDefinition column
            )
            {
                return column;
            }

            return null;
        }
    }
}
