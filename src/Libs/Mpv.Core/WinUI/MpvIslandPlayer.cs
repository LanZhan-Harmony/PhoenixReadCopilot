using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;
using WinRT.Interop;
using ZLogger;

namespace Mpv.Core.WinUI;

/// <summary>
/// 基于 Win32 子窗口与透明 XAML Island 的 MPV 播放器宿主控件.
/// </summary>
public sealed partial class MpvIslandPlayer : Control
{
    private Grid? _rootGrid;
    private MpvIslandHost? _host;
    private AppWindow? _observedAppWindow;
    private Window? _observedWindow;
    private bool _isViewportHooked;

    /// <summary>
    /// 关联的宿主窗口.
    /// </summary>
    public Window? AttachedWindow
    {
        get => (Window?)GetValue(AttachedWindowProperty);
        set => SetValue(AttachedWindowProperty, value);
    }

    public static readonly DependencyProperty AttachedWindowProperty = DependencyProperty.Register(
        nameof(AttachedWindow),
        typeof(Window),
        typeof(MpvIslandPlayer),
        new PropertyMetadata(null, (d, e) =>
            ((MpvIslandPlayer)d).OnAttachedWindowChanged(e.OldValue as Window, e.NewValue as Window)
        )
    );

    /// <summary>
    /// 叠加在视频画面上方的透明 XAML 内容（弹幕、控制栏、手势层等）.
    /// </summary>
    public UIElement? OverlayContent
    {
        get => (UIElement?)GetValue(OverlayContentProperty);
        set => SetValue(OverlayContentProperty, value);
    }

    public static readonly DependencyProperty OverlayContentProperty = DependencyProperty.Register(
        nameof(OverlayContent),
        typeof(UIElement),
        typeof(MpvIslandPlayer),
        new PropertyMetadata(null, (d, e) =>
            ((MpvIslandPlayer)d).OnOverlayContentChanged(e.NewValue as UIElement)
        )
    );

    /// <summary>
    /// 是否显示原生子窗口宿主（用于浮层隐藏复用）.
    /// </summary>
    public bool IsHostVisible
    {
        get => (bool)GetValue(IsHostVisibleProperty);
        set => SetValue(IsHostVisibleProperty, value);
    }

    public static readonly DependencyProperty IsHostVisibleProperty = DependencyProperty.Register(
        nameof(IsHostVisible),
        typeof(bool),
        typeof(MpvIslandPlayer),
        new PropertyMetadata(true, (d, e) =>
            ((MpvIslandPlayer)d).OnIsHostVisibleChanged((bool)e.NewValue)
        )
    );

    public MpvIslandPlayer()
    {
        DefaultStyleKey = typeof(MpvIslandPlayer);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        ActualThemeChanged += OnActualThemeChanged;
    }

    /// <summary>
    /// 底层宿主窗口句柄就绪事件.
    /// </summary>
    public event EventHandler<nint>? HostReady;

    /// <summary>
    /// 当前宿主子窗口句柄.
    /// </summary>
    public nint HostWindowHandle => _host?.WindowHandle ?? 0;

    /// <summary>
    /// 刷新叠加层 XAML 岛的合成状态（仅作用于叠加层窗口）.
    /// </summary>
    public void RefreshOverlay()
    {
        if (_host is { IsCreated: true } && IsLoaded && IsHostVisible)
        {
            _host.RefreshOverlayComposition();
        }
    }

    /// <summary>
    /// 主动释放宿主窗口资源.
    /// </summary>
    public void DisposeHost()
    {
        UnhookWindowAndLayout();
        _host?.Dispose();
        _host = null;
    }

    /// <summary>
    /// 更新宿主子窗口位置与大小.
    /// </summary>
    public void UpdateHostBounds()
    {
        if (
            _host is not { IsCreated: true }
            || !IsLoaded
            || !IsHostVisible
            || XamlRoot is not { } xamlRoot
            || (xamlRoot.Content ?? AttachedWindow?.Content) is not UIElement rootContent
        )
        {
            return;
        }

        double width = _rootGrid?.ActualWidth > 0 ? _rootGrid.ActualWidth : ActualWidth;
        double height = _rootGrid?.ActualHeight > 0 ? _rootGrid.ActualHeight : ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        try
        {
            Point topLeft = TransformToVisual(rootContent).TransformPoint(new Point(0, 0));
            double scale = xamlRoot.RasterizationScale;
            _host.UpdateBounds(
                (int)Math.Round(topLeft.X * scale),
                (int)Math.Round(topLeft.Y * scale),
                (int)Math.Round(width * scale),
                (int)Math.Round(height * scale)
            );
        }
        catch (ArgumentException)
        {
            // 视觉树切换过渡期间可能暂时无法变换坐标
        }
    }

    /// <inheritdoc/>
    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _rootGrid?.SizeChanged -= OnRootGridSizeChanged;

        _rootGrid = GetTemplateChild("RootGrid") as Grid;
        _rootGrid?.SizeChanged += OnRootGridSizeChanged;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        EnsureHostCreated();
        HookWindowAndLayout();
        _host?.SetVisible(IsHostVisible);
        SyncOverlayTheme();
        UpdateHostBounds();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => DisposeHost();

    private void OnActualThemeChanged(FrameworkElement sender, object args) => SyncOverlayTheme();

    private void OnPlayerSizeChanged(object sender, SizeChangedEventArgs e) => UpdateHostBounds();

    private void OnRootGridSizeChanged(object sender, SizeChangedEventArgs e) => UpdateHostBounds();

    private void OnEffectiveViewportChanged(
        FrameworkElement sender,
        EffectiveViewportChangedEventArgs args
    ) => UpdateHostBounds();

    private void OnAttachedWindowChanged(Window? oldValue, Window? newValue)
    {
        if (_observedAppWindow is not null)
        {
            _observedAppWindow.Changed -= OnAppWindowChanged;
            _observedAppWindow.Destroying -= OnAppWindowDestroying;
            _observedAppWindow = null;
        }

        _observedWindow?.Closed -= OnAttachedWindowClosed;
        _observedWindow = null;

        if (IsLoaded && newValue is not null)
        {
            EnsureHostCreated();
            HookWindowAndLayout();
            UpdateHostBounds();
        }
    }

    private void OnOverlayContentChanged(UIElement? newValue)
    {
        SyncOverlayTheme();
        _host?.SetOverlayContent(newValue);
    }

    private void SyncOverlayTheme()
    {
        if (OverlayContent is FrameworkElement overlay && overlay.RequestedTheme != ActualTheme)
        {
            overlay.RequestedTheme = ActualTheme;
        }
    }

    private void OnIsHostVisibleChanged(bool isVisible)
    {
        _host?.SetVisible(isVisible);
        if (isVisible)
        {
            UpdateHostBounds();
            _host?.FocusOverlay();
        }
    }

    private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (args.DidSizeChange || args.DidPresenterChange || args.DidVisibilityChange)
        {
            UpdateHostBounds();
        }
    }

    private void OnAppWindowDestroying(AppWindow sender, object args) => DisposeHost();

    private void OnAttachedWindowClosed(object sender, WindowEventArgs args) => DisposeHost();

    private void HookWindowAndLayout()
    {
        if (!_isViewportHooked)
        {
            SizeChanged += OnPlayerSizeChanged;
            EffectiveViewportChanged += OnEffectiveViewportChanged;
            _isViewportHooked = true;
        }

        AppWindow? targetAppWindow = ResolveAppWindow();
        if (_observedAppWindow is null && targetAppWindow is not null)
        {
            _observedAppWindow = targetAppWindow;
            _observedAppWindow.Changed += OnAppWindowChanged;
            _observedAppWindow.Destroying += OnAppWindowDestroying;
        }

        if (_observedWindow is null && AttachedWindow is { } window)
        {
            _observedWindow = window;
            _observedWindow.Closed += OnAttachedWindowClosed;
        }
    }

    private void UnhookWindowAndLayout()
    {
        if (_isViewportHooked)
        {
            SizeChanged -= OnPlayerSizeChanged;
            EffectiveViewportChanged -= OnEffectiveViewportChanged;
            _isViewportHooked = false;
        }

        if (_observedAppWindow is not null)
        {
            _observedAppWindow.Changed -= OnAppWindowChanged;
            _observedAppWindow.Destroying -= OnAppWindowDestroying;
            _observedAppWindow = null;
        }

        _observedWindow?.Closed -= OnAttachedWindowClosed;
        _observedWindow = null;
    }

    private void EnsureHostCreated()
    {
        if (_host is { IsCreated: true })
        {
            return;
        }

        nint parentHwnd = ResolveParentWindowHandle();
        if (parentHwnd == 0)
        {
            MpvIslandHost.Logger?.ZLogWarning($"Cannot create host parentHwnd=0");
            return;
        }

        double scale = XamlRoot?.RasterizationScale ?? 1.0;
        double width = _rootGrid?.ActualWidth > 0 ? _rootGrid.ActualWidth : ActualWidth;
        double height = _rootGrid?.ActualHeight > 0 ? _rootGrid.ActualHeight : ActualHeight;

        Point topLeft = default;
        if ((XamlRoot?.Content ?? AttachedWindow?.Content) is UIElement rootContent)
        {
            try
            {
                topLeft = TransformToVisual(rootContent).TransformPoint(new Point(0, 0));
            }
            catch (ArgumentException) { }
        }

        MpvIslandHost host = new();
        host.SetVisible(IsHostVisible);
        host.Create(
            parentHwnd,
            (int)Math.Round(topLeft.X * scale),
            (int)Math.Round(topLeft.Y * scale),
            Math.Max(1, (int)Math.Round(width * scale)),
            Math.Max(1, (int)Math.Round(height * scale))
        );
        host.SetOverlayContent(OverlayContent);

        _host = host;
        HostReady?.Invoke(this, host.WindowHandle);
    }

    private nint ResolveParentWindowHandle()
    {
        if (XamlRoot?.ContentIslandEnvironment?.AppWindowId is { Value: not 0 } appWindowId)
        {
            nint hwnd = Win32Interop.GetWindowFromWindowId(appWindowId);
            if (hwnd != 0)
            {
                return hwnd;
            }
        }

        return AttachedWindow is not null ? WindowNative.GetWindowHandle(AttachedWindow) : 0;
    }

    private AppWindow? ResolveAppWindow()
    {
        if (XamlRoot?.ContentIslandEnvironment?.AppWindowId is { Value: not 0 } appWindowId)
        {
            return AppWindow.GetFromWindowId(appWindowId);
        }

        return AttachedWindow?.AppWindow;
    }
}
