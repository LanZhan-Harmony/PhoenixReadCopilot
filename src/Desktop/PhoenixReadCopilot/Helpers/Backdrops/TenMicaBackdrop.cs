using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using ZLogger;

namespace PhoenixReadCopilot.Helpers.Backdrops;

public sealed class TenMicaBackdrop : SystemBackdrop
{
    private const nuint SubclassId = 0x22002;
    private static uint _taskbarCreatedMessage;

    public static readonly DependencyProperty EnableWhenInactiveProperty =
        DependencyProperty.Register(
            nameof(EnableWhenInactive),
            typeof(bool),
            typeof(TenMicaBackdrop),
            new PropertyMetadata(false, OnEnableWhenInactiveChanged)
        );

    public static readonly DependencyProperty LuminosityOpacityProperty =
        DependencyProperty.Register(
            nameof(LuminosityOpacity),
            typeof(double),
            typeof(TenMicaBackdrop),
            new PropertyMetadata(double.NaN, OnAppearancePropertyChanged)
        );

    public static readonly DependencyProperty TintOpacityProperty = DependencyProperty.Register(
        nameof(TintOpacity),
        typeof(double),
        typeof(TenMicaBackdrop),
        new PropertyMetadata(double.NaN, OnAppearancePropertyChanged)
    );

    public static readonly DependencyProperty TintColorProperty = DependencyProperty.Register(
        nameof(TintColor),
        typeof(Color),
        typeof(TenMicaBackdrop),
        new PropertyMetadata(Colors.Transparent, OnAppearancePropertyChanged)
    );

    public static readonly DependencyProperty FallbackColorProperty = DependencyProperty.Register(
        nameof(FallbackColor),
        typeof(Color),
        typeof(TenMicaBackdrop),
        new PropertyMetadata(Colors.Transparent, OnFallbackColorChanged)
    );

    private readonly DispatcherQueue _dispatcherQueue;
    private readonly TenMicaEffectFactory _factory;
    private readonly ILogger<TenMicaBackdrop>? _logger;

    private ICompositionSupportsSystemBackdrop? _target;
    private WeakReference<FrameworkElement>? _explicitThemeElementRef;
    private WeakReference<FrameworkElement>? _subscribedThemeElementRef;
    private TenMicaRegistryWatcher? _registryWatcher;
    private TenMicaEffect? _effect;
    private GCHandle _selfHandle;
    private HWND _hwnd;
    private bool _isSubclassed;
    private bool _enableWhenInactive;
    private ElementTheme _currentTheme = ElementTheme.Dark;
    private uint _dpi = 96;
    private int _borderPadding;
    private int _virtualScreenX;
    private int _virtualScreenY;

    public TenMicaBackdrop()
    {
        _logger = TenMicaLogHelper.TryGetLogger<TenMicaBackdrop>();
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _dispatcherQueue?.EnsureSystemDispatcherQueue();
        _factory = TenMicaEffectFactory.GetForCurrentThread();
    }

    public TenMicaBackdrop(FrameworkElement bindThemeTo)
        : this()
    {
        BindThemeTo = bindThemeTo;
    }

    public bool EnableWhenInactive
    {
        get => _enableWhenInactive;
        set
        {
            _enableWhenInactive = value;
            SetValue(EnableWhenInactiveProperty, value);
        }
    }

    /// <summary>
    /// 光度层不透明度（0.0 ~ 1.0）。设为 NaN 时使用默认值（1.0）。
    /// </summary>
    public double LuminosityOpacity
    {
        get => (double)GetValue(LuminosityOpacityProperty);
        set => SetValue(LuminosityOpacityProperty, value);
    }

    /// <summary>
    /// 着色层不透明度（0.0 ~ 1.0）。设为 NaN 时跟随主题默认值（浅色 0.5，深色 0.8）。
    /// </summary>
    public double TintOpacity
    {
        get => (double)GetValue(TintOpacityProperty);
        set => SetValue(TintOpacityProperty, value);
    }

    /// <summary>
    /// 自定义基色（使用 RGB 通道）。为 Transparent 时跟随主题默认色（浅色 #F3F3F3，深色 #202020）。
    /// </summary>
    public Color TintColor
    {
        get => (Color)GetValue(TintColorProperty);
        set => SetValue(TintColorProperty, value);
    }

    /// <summary>
    /// 窗口失焦或回退时显示的纯色。为 Transparent 时跟随主题默认色。
    /// </summary>
    public Color FallbackColor
    {
        get => (Color)GetValue(FallbackColorProperty);
        set => SetValue(FallbackColorProperty, value);
    }

    public FrameworkElement? BindThemeTo
    {
        get =>
            _explicitThemeElementRef is not null
            && _explicitThemeElementRef.TryGetTarget(out FrameworkElement? element)
                ? element
                : null;
        set
        {
            _explicitThemeElementRef = value is not null
                ? new WeakReference<FrameworkElement>(value)
                : null;
            AttachThemeElement(value);
        }
    }

    protected override unsafe void OnTargetConnected(
        ICompositionSupportsSystemBackdrop connectedTarget,
        XamlRoot xamlRoot
    )
    {
        _target = connectedTarget;

        try
        {
            UpdateVirtualScreenOrigin();

            _logger?.ZLogInformation(
                $"[TenMicaBackdrop] OnTargetConnected: BindThemeTo={BindThemeTo is not null}, XamlRootContent={xamlRoot.Content is not null}, AppWindowId=0x{xamlRoot.ContentIslandEnvironment.AppWindowId.Value:X}, VirtualOrigin=({_virtualScreenX},{_virtualScreenY})."
            );

            bool hadEffect = _effect is not null;
            TenMicaEffect effect = GetOrCreateEffect();
            if (effect.IsFallback)
            {
                _logger?.ZLogWarning(
                    $"[TenMicaBackdrop] Effect is in fallback state during OnTargetConnected, falling back to InactiveBrush."
                );
                FallbackToInactiveBrush();
                return;
            }

            if (hadEffect)
            {
                OnWallpaperChanged();
            }

            FrameworkElement? themeElement = BindThemeTo ?? xamlRoot.Content as FrameworkElement;
            if (themeElement is not null)
            {
                AttachThemeElement(themeElement);
            }
            else
            {
                ApplyThemeAndFallback();
            }

            connectedTarget.SystemBackdrop = effect.FinalCrossFadeBrush;

            HWND hwnd = new(
                unchecked((void*)(nuint)xamlRoot.ContentIslandEnvironment.AppWindowId.Value)
            );
            InstallSubclass(hwnd);

            RECT windowRect = default;
            if (PInvoke.GetWindowRect(hwnd, &windowRect))
            {
                UpdateBrushOffset(
                    windowRect.left + _borderPadding,
                    windowRect.top + (PInvoke.IsZoomed(hwnd) ? _borderPadding : 0)
                );
            }

            bool isWindows11OrLater = Environment.OSVersion.Version.Build >= 22000;
            _registryWatcher?.Dispose();
            _registryWatcher = new TenMicaRegistryWatcher(
                OnWallpaperChanged,
                OnWatcherError,
                new TenMicaRegistryWatchOptions(
                    Wallpaper: isWindows11OrLater,
                    Background: true,
                    TranscodedImageCache: true
                )
            );

            _logger?.ZLogInformation(
                $"[TenMicaBackdrop] Connected successfully: HWND=0x{(nuint)hwnd.Value:X}, Subclassed={_isSubclassed}, DPI={_dpi}, BorderPadding={_borderPadding}, WindowRect=({windowRect.left},{windowRect.top},{windowRect.right},{windowRect.bottom}), Theme={_currentTheme}, EnableWhenInactive={_enableWhenInactive}."
            );
        }
        catch (Exception ex)
        {
            _logger?.ZLogError(
                ex,
                $"[TenMicaBackdrop] OnTargetConnected failed, falling back to InactiveBrush."
            );
            FallbackToInactiveBrush();
        }
    }

    protected override unsafe void OnTargetDisconnected(ICompositionSupportsSystemBackdrop connectedTarget)
    {
        _logger?.ZLogInformation(
            $"[TenMicaBackdrop] OnTargetDisconnected: HWND=0x{(nuint)_hwnd.Value:X}."
        );
        RemoveSubclass();
        _registryWatcher?.Dispose();
        _registryWatcher = null;

        if (BindThemeTo is null)
        {
            AttachThemeElement(null);
        }

        _target = null;
        connectedTarget.SystemBackdrop = null;
    }

    private static void OnEnableWhenInactiveChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is TenMicaBackdrop backdrop && e.NewValue is bool value)
        {
            backdrop._enableWhenInactive = value;
            if (value)
            {
                backdrop._effect?.SetActive(true);
            }
        }
    }

    private static void OnAppearancePropertyChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is TenMicaBackdrop backdrop)
        {
            backdrop.RefreshAppearance();
        }
    }

    private static void OnFallbackColorChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is TenMicaBackdrop backdrop)
        {
            backdrop.ApplyThemeAndFallback();
        }
    }

    private TenMicaAppearanceOptions GetAppearanceOptions()
    {
        Color tint = TintColor;
        double luminosityOpacity = LuminosityOpacity;
        double tintOpacity = TintOpacity;

        return new TenMicaAppearanceOptions(
            CustomTintColor: tint.A != 0 ? tint : null,
            CustomLuminosityOpacity: double.IsNaN(luminosityOpacity) ? null : luminosityOpacity,
            CustomTintOpacity: double.IsNaN(tintOpacity) ? null : tintOpacity
        );
    }

    private Color? ResolveCustomFallbackColor()
    {
        Color fallback = FallbackColor;
        return fallback.A != 0 ? fallback : null;
    }

    private void RefreshAppearance()
    {
        if (_effect is null)
        {
            return;
        }

        if (_effect.IsFallback || _target is null)
        {
            _logger?.ZLogWarning(
                $"[TenMicaBackdrop] RefreshAppearance skipped: IsFallback={_effect.IsFallback}, HasTarget={_target is not null}."
            );
            return;
        }

        try
        {
            _factory.RedrawThemeOnly(GetAppearanceOptions());
        }
        catch (TenMicaDeviceLostException ex)
        {
            _logger?.ZLogWarning(
                ex,
                $"[TenMicaBackdrop] Device lost during RefreshAppearance, resetting display."
            );
            OnDisplayChanged();
        }
        catch (Exception ex)
        {
            _logger?.ZLogError(
                ex,
                $"[TenMicaBackdrop] RefreshAppearance failed, falling back to InactiveBrush."
            );
            FallbackToInactiveBrush();
        }
    }

    private void ApplyThemeAndFallback()
    {
        _effect?.SetTheme(_currentTheme, ResolveCustomFallbackColor());
    }

    private void AttachThemeElement(FrameworkElement? element)
    {
        if (
            _subscribedThemeElementRef is not null
            && _subscribedThemeElementRef.TryGetTarget(out FrameworkElement? previous)
        )
        {
            if (ReferenceEquals(previous, element))
            {
                _currentTheme = previous.ActualTheme;
                ApplyThemeAndFallback();
                return;
            }

            previous.ActualThemeChanged -= OnThemeElementActualThemeChanged;
        }

        _subscribedThemeElementRef = null;
        if (element is not null)
        {
            _subscribedThemeElementRef = new WeakReference<FrameworkElement>(element);
            element.ActualThemeChanged += OnThemeElementActualThemeChanged;
            _currentTheme = element.ActualTheme;
            ApplyThemeAndFallback();
        }
    }

    private void OnThemeElementActualThemeChanged(FrameworkElement sender, object args)
    {
        _currentTheme = sender.ActualTheme;
        ApplyThemeAndFallback();
    }

    private TenMicaEffect GetOrCreateEffect()
    {
        _effect ??= _factory.CreateEffect(GetAppearanceOptions(), ResolveCustomFallbackColor());
        return _effect;
    }

    private void UpdateVirtualScreenOrigin()
    {
        _virtualScreenX = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_XVIRTUALSCREEN);
        _virtualScreenY = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_YVIRTUALSCREEN);
    }

    private void UpdateBorderPadding()
    {
        _borderPadding =
            PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXFRAME, _dpi)
            + PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXPADDEDBORDER, _dpi);
    }

    private void UpdateBrushOffset(int windowX, int windowY)
    {
        float offsetX = _virtualScreenX - windowX;
        float offsetY = _virtualScreenY - windowY;
        GetOrCreateEffect().SetBrushOffset(offsetX, offsetY);
    }

    private void OnWindowActivated(bool isActive)
    {
        if (_enableWhenInactive)
        {
            return;
        }

        GetOrCreateEffect().SetActive(isActive);
    }

    private void OnWallpaperChanged()
    {
        WeakReference<TenMicaBackdrop> weakSelf = new(this);
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (!weakSelf.TryGetTarget(out TenMicaBackdrop? self))
            {
                return;
            }

            if (self._target is null || (self._effect is not null && self._effect.IsFallback))
            {
                return;
            }

            try
            {
                if (!self._factory.WallpaperManager.CheckUpdateNeeded())
                {
                    return;
                }

                self._logger?.ZLogInformation(
                    $"[TenMicaBackdrop] Wallpaper changed, redrawing TenMica surfaces."
                );
                self._factory.Redraw(self.GetAppearanceOptions());
            }
            catch (TenMicaDeviceLostException ex)
            {
                self._logger?.ZLogWarning(
                    ex,
                    $"[TenMicaBackdrop] Device lost during OnWallpaperChanged, waiting for display reset."
                );
            }
            catch (Exception ex)
            {
                self._logger?.ZLogError(
                    ex,
                    $"[TenMicaBackdrop] OnWallpaperChanged failed, falling back to InactiveBrush."
                );
                self.FallbackToInactiveBrush();
            }
        });
    }

    private void OnDisplayChanged()
    {
        UpdateVirtualScreenOrigin();

        WeakReference<TenMicaBackdrop> weakSelf = new(this);
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (!weakSelf.TryGetTarget(out TenMicaBackdrop? self))
            {
                return;
            }

            if (self._target is null || (self._effect is not null && self._effect.IsFallback))
            {
                return;
            }

            try
            {
                self._logger?.ZLogInformation(
                    $"[TenMicaBackdrop] Display changed, resetting device surfaces."
                );
                try
                {
                    self.ResetAfterDeviceChange();
                }
                catch (TenMicaDeviceLostException)
                {
                    _ = self._factory.WallpaperManager.CheckUpdateNeeded();
                    self.ResetAfterDeviceChange();
                }
            }
            catch (Exception ex)
            {
                self._logger?.ZLogError(
                    ex,
                    $"[TenMicaBackdrop] OnDisplayChanged failed, falling back to InactiveBrush."
                );
                self.FallbackToInactiveBrush();
            }
        });
    }

    private void OnWatcherError()
    {
        _logger?.ZLogWarning(
            $"[TenMicaBackdrop] Registry watcher reported an error, falling back to InactiveBrush."
        );
        WeakReference<TenMicaBackdrop> weakSelf = new(this);
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (weakSelf.TryGetTarget(out TenMicaBackdrop? self))
            {
                self.FallbackToInactiveBrush();
            }
        });
    }

    private unsafe void ResetAfterDeviceChange()
    {
        _factory.OnDeviceLost(GetOrCreateEffect(), GetAppearanceOptions());

        if (!_hwnd.IsNull)
        {
            RECT windowRect = default;
            if (PInvoke.GetWindowRect(_hwnd, &windowRect))
            {
                UpdateBrushOffset(
                    windowRect.left + _borderPadding,
                    windowRect.top + (PInvoke.IsZoomed(_hwnd) ? _borderPadding : 0)
                );
            }
        }
    }

    private void FallbackToInactiveBrush()
    {
        _logger?.ZLogWarning(
            $"[TenMicaBackdrop] FallbackToInactiveBrush invoked. Theme={_currentTheme}, CustomFallback={ResolveCustomFallbackColor()}, HasTarget={_target is not null}."
        );

        RemoveSubclass();
        _registryWatcher?.Dispose();
        _registryWatcher = null;

        try
        {
            if (_effect is null)
            {
                _effect = _factory.CreateFallbackEffect(ResolveCustomFallbackColor());
            }
            else
            {
                _effect.FallbackToInactiveBrush();
            }

            if (
                _subscribedThemeElementRef is not null
                && _subscribedThemeElementRef.TryGetTarget(out FrameworkElement? themeElement)
            )
            {
                _currentTheme = themeElement.ActualTheme;
            }

            ApplyThemeAndFallback();

            if (_target is not null)
            {
                _target.SystemBackdrop = _effect.InactiveBrush;
            }
        }
        catch (Exception ex)
        {
            _logger?.ZLogError(ex, $"[TenMicaBackdrop] FallbackToInactiveBrush failed.");
        }
    }

    private unsafe void InstallSubclass(HWND hwnd)
    {
        RemoveSubclass();

        _hwnd = hwnd;
        _dpi = PInvoke.GetDpiForWindow(hwnd);
        if (_dpi == 0)
        {
            _dpi = 96;
        }

        UpdateBorderPadding();
        PInvoke.ChangeWindowMessageFilterEx(
            _hwnd,
            GetTaskbarCreatedMessage(),
            WINDOW_MESSAGE_FILTER_ACTION.MSGFLT_ALLOW,
            null
        );

        _selfHandle = GCHandle.Alloc(this, GCHandleType.Normal);
        _isSubclassed = PInvoke.SetWindowSubclass(
            _hwnd,
            &WindowSubclassProc,
            SubclassId,
            unchecked((nuint)GCHandle.ToIntPtr(_selfHandle))
        );

        if (!_isSubclassed)
        {
            _logger?.ZLogWarning(
                $"[TenMicaBackdrop] SetWindowSubclass failed for HWND=0x{(nuint)_hwnd.Value:X}, Win32Error={Marshal.GetLastWin32Error()}."
            );
            _selfHandle.Free();
            _selfHandle = default;
        }
    }

    private unsafe void RemoveSubclass()
    {
        if (_isSubclassed && !_hwnd.IsNull)
        {
            _isSubclassed = false;
            PInvoke.RemoveWindowSubclass(_hwnd, &WindowSubclassProc, SubclassId);
        }

        _hwnd = HWND.Null;

        if (_selfHandle.IsAllocated)
        {
            _selfHandle.Free();
            _selfHandle = default;
        }
    }

    private static unsafe uint GetTaskbarCreatedMessage()
    {
        if (_taskbarCreatedMessage == 0)
        {
            fixed (char* messageName = "TaskbarCreated")
            {
                _taskbarCreatedMessage = PInvoke.RegisterWindowMessage(new PCWSTR(messageName));
            }
        }

        return _taskbarCreatedMessage;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static unsafe LRESULT WindowSubclassProc(
        HWND hWnd,
        uint msg,
        WPARAM wParam,
        LPARAM lParam,
        nuint uIdSubclass,
        nuint dwRefData
    )
    {
        if (
            dwRefData != 0
            && GCHandle.FromIntPtr(unchecked((nint)dwRefData)).Target is TenMicaBackdrop self
        )
        {
            switch (msg)
            {
                case PInvoke.WM_WINDOWPOSCHANGING:
                    if (lParam.Value != 0)
                    {
                        WINDOWPOS* windowPos = (WINDOWPOS*)lParam.Value;
                        if ((windowPos->flags & SET_WINDOW_POS_FLAGS.SWP_NOMOVE) == 0)
                        {
                            self.UpdateBrushOffset(
                                windowPos->x + self._borderPadding,
                                windowPos->y + (PInvoke.IsZoomed(hWnd) ? self._borderPadding : 0)
                            );
                        }
                    }
                    break;

                case PInvoke.WM_DPICHANGED:
                    if (lParam.Value != 0)
                    {
                        RECT* suggestedRect = (RECT*)lParam.Value;
                        self._dpi = (uint)((wParam.Value >> 16) & 0xFFFF);
                        if (self._dpi == 0)
                        {
                            self._dpi = 96;
                        }

                        self.UpdateBorderPadding();
                        self.UpdateBrushOffset(
                            suggestedRect->left + self._borderPadding,
                            suggestedRect->top + (PInvoke.IsZoomed(hWnd) ? self._borderPadding : 0)
                        );
                    }
                    break;

                case PInvoke.WM_ACTIVATE:
                    bool isActive = (wParam.Value & 0xFFFF) != PInvoke.WA_INACTIVE;
                    self.OnWindowActivated(isActive);
                    break;

                case PInvoke.WM_SETTINGCHANGE:
                    if (wParam.Value == (uint)SYSTEM_PARAMETERS_INFO_ACTION.SPI_SETDESKWALLPAPER)
                    {
                        self.OnWallpaperChanged();
                    }
                    break;

                case PInvoke.WM_DISPLAYCHANGE:
                    self.OnDisplayChanged();
                    break;

                case PInvoke.WM_NCDESTROY:
                    self.RemoveSubclass();
                    break;

                default:
                    if (msg >= 0xC000 && msg == GetTaskbarCreatedMessage())
                    {
                        self.OnWallpaperChanged();
                    }
                    break;
            }
        }

        return PInvoke.DefSubclassProc(hWnd, msg, wParam, lParam);
    }
}
