using Microsoft.Graphics.Canvas.Effects;
using Microsoft.UI;
using Microsoft.UI.Content;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using LiftedComposition = Microsoft.UI.Composition;
using SystemComposition = Windows.UI.Composition;

namespace PhoenixReadCopilot.Controls.Components;

public partial class InAppAcrylicVisual : PlacementVisualControl
{
    private const double DefaultLightLuminosityOpacity = 217.0 / 255.0;
    private const double DefaultDarkLuminosityOpacity = 245.0 / 255.0;
    private const double DefaultLightTintOpacity = 0.0;
    private const double DefaultDarkTintOpacity = 38.0 / 255.0;

    private ContentExternalBackdropLink? _backdropLink;
    private SystemComposition.Compositor? _systemCompositor;
    private SystemComposition.CompositionEffectFactory? _effectFactory;
    private SystemComposition.CompositionEffectBrush? _effectBrush;
    private SystemComposition.CompositionBackdropBrush? _backdropBrush;
    private SystemComposition.CompositionColorBrush? _tintBrush;
    private SystemComposition.CompositionColorBrush? _luminosityBrush;
    private SystemComposition.ColorKeyFrameAnimation? _colorAnimation;
    private SystemComposition.ImplicitAnimationCollection? _implicitAnimations;
    private static readonly string[] _blurAnimatableProperties = ["Blur.BlurAmount"];

    /// <summary>
    /// 高斯模糊半径（标准差，单位 DIP），默认 30.0。
    /// </summary>
    public double BlurAmount
    {
        get => (double)GetValue(BlurAmountProperty);
        set => SetValue(BlurAmountProperty, value);
    }

    public static readonly DependencyProperty BlurAmountProperty = DependencyProperty.Register(
        nameof(BlurAmount),
        typeof(double),
        typeof(InAppAcrylicVisual),
        new PropertyMetadata(30.0, OnBlurAmountChanged)
    );

    /// <summary>
    /// 光度层不透明度（0.0 ~ 1.0）。设为 NaN 时跟随主题默认值（浅色约 0.85，深色约 0.96）。
    /// 调低此值可让亚克力更通透。
    /// </summary>
    public double LuminosityOpacity
    {
        get => (double)GetValue(LuminosityOpacityProperty);
        set => SetValue(LuminosityOpacityProperty, value);
    }

    public static readonly DependencyProperty LuminosityOpacityProperty =
        DependencyProperty.Register(
            nameof(LuminosityOpacity),
            typeof(double),
            typeof(InAppAcrylicVisual),
            new PropertyMetadata(double.NaN, OnAppearanceChanged)
        );

    /// <summary>
    /// 着色层不透明度（0.0 ~ 1.0）。设为 NaN 时跟随主题默认值（浅色 0.0，深色约 0.15）。
    /// </summary>
    public double TintOpacity
    {
        get => (double)GetValue(TintOpacityProperty);
        set => SetValue(TintOpacityProperty, value);
    }

    public static readonly DependencyProperty TintOpacityProperty = DependencyProperty.Register(
        nameof(TintOpacity),
        typeof(double),
        typeof(InAppAcrylicVisual),
        new PropertyMetadata(double.NaN, OnAppearanceChanged)
    );

    /// <summary>
    /// 自定义基色（仅使用 RGB 通道）。为 Transparent 时跟随主题默认色（浅色 #FCFCFC，深色 #2C2C2C）。
    /// </summary>
    public Color TintColor
    {
        get => (Color)GetValue(TintColorProperty);
        set => SetValue(TintColorProperty, value);
    }

    public static readonly DependencyProperty TintColorProperty = DependencyProperty.Register(
        nameof(TintColor),
        typeof(Color),
        typeof(InAppAcrylicVisual),
        new PropertyMetadata(Colors.Transparent, OnAppearanceChanged)
    );

    public InAppAcrylicVisual()
    {
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SizeChanged += OnSizeChanged;
        ActualThemeChanged += OnActualThemeChanged;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        TryInitializeBackdrop();
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        TryInitializeBackdrop();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ReleaseBackdrop();
    }

    private void OnActualThemeChanged(FrameworkElement sender, object args)
    {
        UpdateBrushColors();
    }

    private static void OnBlurAmountChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is InAppAcrylicVisual control)
        {
            control.UpdateBlurAmount();
        }
    }

    private static void OnAppearanceChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is InAppAcrylicVisual control)
        {
            control.UpdateBrushColors();
        }
    }

    private void TryInitializeBackdrop()
    {
        if (!IsLoaded || ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        InitializeBackdrop();
    }

    private void InitializeBackdrop()
    {
        if (_backdropLink is not null)
        {
            return;
        }

        _backdropLink = ContentExternalBackdropLink.Create(
            CompositionTarget.GetCompositorForCurrentThread()
        );
        _backdropLink.ExternalBackdropBorderMode = LiftedComposition.CompositionBorderMode.Soft;
        _backdropLink.SystemBackdrop = CreateAcrylicBrush();

        PlacementVisual = _backdropLink.PlacementVisual;
        BindPlacementVisual();
        PlacementVisual.BorderMode = LiftedComposition.CompositionBorderMode.Soft;
        ElementCompositionPreview.SetElementChildVisual(this, PlacementVisual);
    }

    private void ReleaseBackdrop()
    {
        ElementCompositionPreview.SetElementChildVisual(this, null);
        UnbindPlacementVisual();

        if (_backdropLink is not null)
        {
            _backdropLink.SystemBackdrop = null;
            _backdropLink.Dispose();
            _backdropLink = null;
        }

        _effectBrush?.Dispose();
        _effectBrush = null;

        _backdropBrush?.Dispose();
        _backdropBrush = null;

        _effectFactory?.Dispose();
        _effectFactory = null;

        _tintBrush?.Dispose();
        _tintBrush = null;

        _luminosityBrush?.Dispose();
        _luminosityBrush = null;

        _implicitAnimations?.Dispose();
        _implicitAnimations = null;

        _colorAnimation?.Dispose();
        _colorAnimation = null;

        _systemCompositor?.Dispose();
        _systemCompositor = null;
    }

    private SystemComposition.CompositionEffectBrush CreateAcrylicBrush()
    {
        DispatcherQueue.GetForCurrentThread()?.EnsureSystemDispatcherQueue();

        _systemCompositor = new SystemComposition.Compositor();
        _tintBrush = _systemCompositor.CreateColorBrush(ResolveTintColor());
        _luminosityBrush = _systemCompositor.CreateColorBrush(ResolveLuminosityColor());

        _colorAnimation = _systemCompositor.CreateColorKeyFrameAnimation();
        _colorAnimation.Target = "Color";
        _colorAnimation.InsertExpressionKeyFrame(1.0f, "this.FinalValue");
        _colorAnimation.Duration = TimeSpan.FromMilliseconds(250);

        _implicitAnimations = _systemCompositor.CreateImplicitAnimationCollection();
        _implicitAnimations["Color"] = _colorAnimation;
        _tintBrush.ImplicitAnimations = _implicitAnimations;
        _luminosityBrush.ImplicitAnimations = _implicitAnimations;

        using GaussianBlurEffect blurEffect = new()
        {
            Name = "Blur",
            BlurAmount = GetClampedBlurAmount(),
            Optimization = EffectOptimization.Balanced,
            BorderMode = EffectBorderMode.Hard,
            Source = new SystemComposition.CompositionEffectSourceParameter("Backdrop"),
        };

        using BlendEffect luminosityEffect = new()
        {
            Mode = BlendEffectMode.Color,
            Background = blurEffect,
            Foreground = new SystemComposition.CompositionEffectSourceParameter("Luminosity"),
        };

        using BlendEffect tintEffect = new()
        {
            Mode = BlendEffectMode.Luminosity,
            Background = luminosityEffect,
            Foreground = new SystemComposition.CompositionEffectSourceParameter("Tint"),
        };

        _effectFactory = _systemCompositor.CreateEffectFactory(
            tintEffect,
            _blurAnimatableProperties
        );
        _effectBrush = _effectFactory.CreateBrush();
        _backdropBrush = _systemCompositor.CreateBackdropBrush();

        _effectBrush.SetSourceParameter("Backdrop", _backdropBrush);
        _effectBrush.SetSourceParameter("Luminosity", _luminosityBrush);
        _effectBrush.SetSourceParameter("Tint", _tintBrush);
        return _effectBrush;
    }

    private void UpdateBlurAmount()
    {
        _effectBrush?.Properties.InsertScalar("Blur.BlurAmount", GetClampedBlurAmount());
    }

    private void UpdateBrushColors()
    {
        _luminosityBrush?.Color = ResolveLuminosityColor();
        _tintBrush?.Color = ResolveTintColor();
    }

    private float GetClampedBlurAmount()
    {
        double value = BlurAmount;
        return double.IsNaN(value) || value < 0.0 ? 0.0f : (float)value;
    }

    private Color ResolveBaseRgb()
    {
        Color customColor = TintColor;
        if (customColor.A != 0)
        {
            return customColor;
        }

        return ActualTheme == ElementTheme.Light
            ? Color.FromArgb(255, 0xFC, 0xFC, 0xFC)
            : Color.FromArgb(255, 0x2C, 0x2C, 0x2C);
    }

    private Color ResolveLuminosityColor()
    {
        Color baseColor = ResolveBaseRgb();
        double opacity = double.IsNaN(LuminosityOpacity)
            ? (
                ActualTheme == ElementTheme.Light
                    ? DefaultLightLuminosityOpacity
                    : DefaultDarkLuminosityOpacity
            )
            : LuminosityOpacity;

        return Color.FromArgb(OpacityToByte(opacity), baseColor.R, baseColor.G, baseColor.B);
    }

    private Color ResolveTintColor()
    {
        Color baseColor = ResolveBaseRgb();
        double opacity = double.IsNaN(TintOpacity)
            ? (ActualTheme == ElementTheme.Light ? DefaultLightTintOpacity : DefaultDarkTintOpacity)
            : TintOpacity;

        return Color.FromArgb(OpacityToByte(opacity), baseColor.R, baseColor.G, baseColor.B);
    }

    private static byte OpacityToByte(double opacity)
    {
        return (byte)Math.Round(Math.Clamp(opacity, 0.0, 1.0) * 255.0);
    }
}
