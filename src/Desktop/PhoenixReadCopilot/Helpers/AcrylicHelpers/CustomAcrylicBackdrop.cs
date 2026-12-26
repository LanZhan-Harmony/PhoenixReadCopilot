using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace PhoenixReadCopilot.Helpers.AcrylicHelpers;

/// <summary>
/// 支持实时切换主题与自定义参数的桌面亚克力背景.
/// </summary>
public sealed partial class CustomAcrylicBackdrop : SystemBackdrop
{
    private DesktopAcrylicController? _controller;
    private SystemBackdropConfiguration? _configuration;

    /// <summary>
    /// 请求的主题.
    /// </summary>
    public ElementTheme RequestedTheme
    {
        get => (ElementTheme)GetValue(RequestedThemeProperty);
        set => SetValue(RequestedThemeProperty, value);
    }

    public static readonly DependencyProperty RequestedThemeProperty = DependencyProperty.Register(
        nameof(RequestedTheme),
        typeof(ElementTheme),
        typeof(CustomAcrylicBackdrop),
        new PropertyMetadata(ElementTheme.Default, OnRequestedThemeChanged)
    );

    /// <summary>
    /// 亚克力种类.
    /// </summary>
    public DesktopAcrylicKind Kind
    {
        get => (DesktopAcrylicKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind),
        typeof(DesktopAcrylicKind),
        typeof(CustomAcrylicBackdrop),
        new PropertyMetadata(DesktopAcrylicKind.Default, OnKindChanged)
    );

    /// <summary>
    /// 着色颜色.
    /// </summary>
    public Color TintColor
    {
        get => (Color)GetValue(TintColorProperty);
        set => SetValue(TintColorProperty, value);
    }

    public static readonly DependencyProperty TintColorProperty = DependencyProperty.Register(
        nameof(TintColor),
        typeof(Color),
        typeof(CustomAcrylicBackdrop),
        new PropertyMetadata(default(Color), OnTintColorChanged)
    );

    /// <summary>
    /// 着色不透明度.
    /// </summary>
    public float TintOpacity
    {
        get => (float)GetValue(TintOpacityProperty);
        set => SetValue(TintOpacityProperty, value);
    }

    public static readonly DependencyProperty TintOpacityProperty = DependencyProperty.Register(
        nameof(TintOpacity),
        typeof(float),
        typeof(CustomAcrylicBackdrop),
        new PropertyMetadata(0f, OnTintOpacityChanged)
    );

    /// <summary>
    /// 亮度不透明度.
    /// </summary>
    public float LuminosityOpacity
    {
        get => (float)GetValue(LuminosityOpacityProperty);
        set => SetValue(LuminosityOpacityProperty, value);
    }

    public static readonly DependencyProperty LuminosityOpacityProperty =
        DependencyProperty.Register(
            nameof(LuminosityOpacity),
            typeof(float),
            typeof(CustomAcrylicBackdrop),
            new PropertyMetadata(0f, OnLuminosityOpacityChanged)
        );

    /// <summary>
    /// 回退颜色.
    /// </summary>
    public Color FallbackColor
    {
        get => (Color)GetValue(FallbackColorProperty);
        set => SetValue(FallbackColorProperty, value);
    }

    public static readonly DependencyProperty FallbackColorProperty = DependencyProperty.Register(
        nameof(FallbackColor),
        typeof(Color),
        typeof(CustomAcrylicBackdrop),
        new PropertyMetadata(default(Color), OnFallbackColorChanged)
    );

    /// <inheritdoc/>
    protected override void OnTargetConnected(
        ICompositionSupportsSystemBackdrop connectedTarget,
        XamlRoot xamlRoot
    )
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);

        if (!DesktopAcrylicController.IsSupported())
        {
            return;
        }

        _configuration = GetDefaultSystemBackdropConfiguration(connectedTarget, xamlRoot);
        if (RequestedTheme != ElementTheme.Default)
        {
            _configuration.Theme = AcrylicVisual.ToBackdropTheme(RequestedTheme);
        }

        _controller = new DesktopAcrylicController();
        _controller.AddSystemBackdropTarget(connectedTarget);
        _controller.SetSystemBackdropConfiguration(_configuration);

        object unsetValue = DependencyProperty.UnsetValue;
        if (ReadLocalValue(FallbackColorProperty) != unsetValue)
        {
            _controller.FallbackColor = FallbackColor;
        }

        if (ReadLocalValue(KindProperty) != unsetValue)
        {
            _controller.Kind = Kind;
        }

        if (ReadLocalValue(LuminosityOpacityProperty) != unsetValue)
        {
            _controller.LuminosityOpacity = LuminosityOpacity;
        }

        if (ReadLocalValue(TintColorProperty) != unsetValue)
        {
            _controller.TintColor = TintColor;
        }

        if (ReadLocalValue(TintOpacityProperty) != unsetValue)
        {
            _controller.TintOpacity = TintOpacity;
        }
    }

    /// <inheritdoc/>
    protected override void OnTargetDisconnected(
        ICompositionSupportsSystemBackdrop disconnectedTarget
    )
    {
        base.OnTargetDisconnected(disconnectedTarget);

        if (_controller is not null)
        {
            _controller.RemoveSystemBackdropTarget(disconnectedTarget);
            _controller.Dispose();
            _controller = null;
        }

        _configuration = null;
    }

    private static void OnRequestedThemeChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        CustomAcrylicBackdrop self = (CustomAcrylicBackdrop)d;
        if (self._controller is not null && self._configuration is not null)
        {
            self._configuration.Theme = AcrylicVisual.ToBackdropTheme((ElementTheme)e.NewValue);
            self._controller.SetSystemBackdropConfiguration(self._configuration);
        }
    }

    private static void OnKindChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        CustomAcrylicBackdrop self = (CustomAcrylicBackdrop)d;
        if (self._controller is not null)
        {
            self._controller.Kind = (DesktopAcrylicKind)e.NewValue;
        }
    }

    private static void OnTintColorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        CustomAcrylicBackdrop self = (CustomAcrylicBackdrop)d;
        if (self._controller is not null)
        {
            self._controller.TintColor = (Color)e.NewValue;
        }
    }

    private static void OnTintOpacityChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        CustomAcrylicBackdrop self = (CustomAcrylicBackdrop)d;
        if (self._controller is not null)
        {
            // WinUI 问题：修改 TintOpacity 时需重新触发 TintColor 才会生效.
            Color currentColor = self.TintColor;
            self._controller.TintColor = default;
            self._controller.TintOpacity = (float)e.NewValue;
            self._controller.TintColor = currentColor;
        }
    }

    private static void OnLuminosityOpacityChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        CustomAcrylicBackdrop self = (CustomAcrylicBackdrop)d;
        if (self._controller is not null)
        {
            self._controller.LuminosityOpacity = (float)e.NewValue;
        }
    }

    private static void OnFallbackColorChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        CustomAcrylicBackdrop self = (CustomAcrylicBackdrop)d;
        if (self._controller is not null)
        {
            self._controller.FallbackColor = (Color)e.NewValue;
        }
    }
}
