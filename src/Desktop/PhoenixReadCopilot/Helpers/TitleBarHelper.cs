using System.Runtime.CompilerServices;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;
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
        private ColumnDefinition? _rightPaddingColumn;
        private Button? _backButton;
        private long _widthCallbackToken;
        private long _backButtonVisibleCallbackToken;
        private RectInt32? _lastAddedBackRect;
        private bool _isAttached;
        private bool _isUpdating;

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
            _backButtonVisibleCallbackToken = titleBar.RegisterPropertyChangedCallback(
                TitleBar.IsBackButtonVisibleProperty,
                OnIsBackButtonVisibleChanged
            );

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
            titleBar.UnregisterPropertyChangedCallback(
                TitleBar.IsBackButtonVisibleProperty,
                _backButtonVisibleCallbackToken
            );
            _backButtonVisibleCallbackToken = 0;
            UnhookWindow();
        }

        private void OnTitleBarLoaded(object sender, RoutedEventArgs e) => HookWindowAndUpdate();

        private void OnTitleBarUnloaded(object sender, RoutedEventArgs e) => UnhookWindow();

        private void OnTitleBarSizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateRightPadding();
            ScheduleBackButtonPassthroughUpdate();
        }

        private void OnXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs args)
        {
            UpdateRightPadding();
            ScheduleBackButtonPassthroughUpdate();
        }

        private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args) =>
            UpdateRightPadding();

        private void OnRightPaddingWidthChanged(DependencyObject sender, DependencyProperty dp)
        {
            if (!_isUpdating)
            {
                UpdateRightPadding();
            }
        }

        private void OnIsBackButtonVisibleChanged(DependencyObject sender, DependencyProperty dp) =>
            ScheduleBackButtonPassthroughUpdate();

        private void OnBackButtonSizeChanged(object sender, SizeChangedEventArgs e) =>
            ScheduleBackButtonPassthroughUpdate();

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

            AppWindow? appWindow = xamlRoot?.ContentIslandEnvironment is { } env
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

            HookTemplateParts();
            UpdateRightPadding();
            ScheduleBackButtonPassthroughUpdate();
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

            UnhookTemplateParts();
        }

        private void HookTemplateParts()
        {
            ColumnDefinition? column = FindTemplatePart<ColumnDefinition>("RightPaddingColumn");
            if (!ReferenceEquals(_rightPaddingColumn, column))
            {
                if (_rightPaddingColumn is not null)
                {
                    _rightPaddingColumn.UnregisterPropertyChangedCallback(
                        ColumnDefinition.WidthProperty,
                        _widthCallbackToken
                    );
                    _widthCallbackToken = 0;
                }

                _rightPaddingColumn = column;
                if (_rightPaddingColumn is not null)
                {
                    _widthCallbackToken = _rightPaddingColumn.RegisterPropertyChangedCallback(
                        ColumnDefinition.WidthProperty,
                        OnRightPaddingWidthChanged
                    );
                }
            }

            Button? backButton = FindTemplatePart<Button>("PART_BackButton");
            if (!ReferenceEquals(_backButton, backButton))
            {
                if (_backButton is not null)
                {
                    _backButton.SizeChanged -= OnBackButtonSizeChanged;
                }

                _backButton = backButton;
                if (_backButton is not null)
                {
                    _backButton.SizeChanged += OnBackButtonSizeChanged;
                }
            }
        }

        private void UnhookTemplateParts()
        {
            if (_rightPaddingColumn is not null)
            {
                _rightPaddingColumn.UnregisterPropertyChangedCallback(
                    ColumnDefinition.WidthProperty,
                    _widthCallbackToken
                );
                _rightPaddingColumn = null;
                _widthCallbackToken = 0;
            }

            if (_backButton is not null)
            {
                _backButton.SizeChanged -= OnBackButtonSizeChanged;
                _backButton = null;
            }

            _lastAddedBackRect = null;
        }

        private void ScheduleBackButtonPassthroughUpdate()
        {
            if (!_isAttached)
            {
                return;
            }

            titleBar.DispatcherQueue?.TryEnqueue(EnsureBackButtonPassthrough);
        }

        private void EnsureBackButtonPassthrough()
        {
            if (!_isAttached || _xamlRoot is not { ContentIslandEnvironment: { } env } xamlRoot)
            {
                return;
            }

            HookTemplateParts();
            InputNonClientPointerSource nonClientInput = InputNonClientPointerSource.GetForWindowId(
                env.AppWindowId
            );
            RectInt32[] existing = nonClientInput.GetRegionRects(NonClientRegionKind.Passthrough)
                ?? [];

            if (
                !titleBar.IsBackButtonVisible
                || titleBar.Visibility != Visibility.Visible
                || _backButton is not { Visibility: Visibility.Visible } backButton
                || backButton.ActualWidth <= 0
                || backButton.ActualHeight <= 0
            )
            {
                if (_lastAddedBackRect is { } addedRect)
                {
                    RectInt32[] filtered = [.. existing.Where(r => r != addedRect)];
                    if (filtered.Length != existing.Length)
                    {
                        nonClientInput.SetRegionRects(NonClientRegionKind.Passthrough, filtered);
                    }
                    _lastAddedBackRect = null;
                }
                return;
            }

            GeneralTransform transform = backButton.TransformToVisual(null);
            Rect bounds = transform.TransformBounds(
                new Rect(0, 0, backButton.ActualWidth, backButton.ActualHeight)
            );
            double scale = xamlRoot.RasterizationScale > 0 ? xamlRoot.RasterizationScale : 1.0;
            RectInt32 backRect = new(
                (int)Math.Floor(bounds.X * scale),
                (int)Math.Floor(bounds.Y * scale),
                (int)Math.Ceiling(bounds.Width * scale),
                (int)Math.Ceiling(bounds.Height * scale)
            );

            bool alreadyCovered = existing.Any(r =>
                r.X <= backRect.X
                && r.Y <= backRect.Y
                && r.X + r.Width >= backRect.X + backRect.Width
                && r.Y + r.Height >= backRect.Y + backRect.Height
            );

            if (!alreadyCovered)
            {
                List<RectInt32> updated = _lastAddedBackRect is { } oldRect
                    ? [.. existing.Where(r => r != oldRect), backRect]
                    : [.. existing, backRect];
                nonClientInput.SetRegionRects(NonClientRegionKind.Passthrough, [.. updated]);
                _lastAddedBackRect = backRect;
            }
        }

        private void UpdateRightPadding()
        {
            if (_isUpdating)
            {
                return;
            }

            HookTemplateParts();
            if (
                _xamlRoot is not { } xamlRoot
                || _appWindow is not { } appWindow
                || appWindow.Presenter
                    is OverlappedPresenter { State: OverlappedPresenterState.Minimized }
                || _rightPaddingColumn is not { } column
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
                _isUpdating = true;
                try
                {
                    column.Width = new GridLength(targetWidth);
                }
                finally
                {
                    _isUpdating = false;
                }
            }
        }

        private T? FindTemplatePart<T>(string name)
            where T : class
        {
            if (
                VisualTreeHelper.GetChildrenCount(titleBar) > 0
                && VisualTreeHelper.GetChild(titleBar, 0) is FrameworkElement layoutRoot
                && layoutRoot.FindName(name) is T part
            )
            {
                return part;
            }

            return null;
        }
    }
}
