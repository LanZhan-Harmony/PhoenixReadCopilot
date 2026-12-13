using System.Numerics;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.UI.Xaml;
using Windows.UI;
using ZLogger;
using SystemComposition = Windows.UI.Composition;

namespace PhoenixReadCopilot.Helpers.Backdrops;

/// <summary>
/// TenMica 模块日志辅助类（安全获取可选 DI 日志器）.
/// </summary>
internal static class TenMicaLogHelper
{
    internal static ILogger<T>? TryGetLogger<T>()
    {
        try
        {
            return Ioc.Default.GetService<ILogger<T>>();
        }
        catch
        {
            return null;
        }
    }
}

internal readonly record struct TenMicaAppearanceOptions(
    Color? CustomTintColor,
    double? CustomLuminosityOpacity,
    double? CustomTintOpacity
);

internal static class TenMicaConstants
{
    internal static readonly Color LuminosityColorLight = Color.FromArgb(255, 243, 243, 243);
    internal static readonly Color LuminosityColorDark = Color.FromArgb(255, 32, 32, 32);
    internal const double DefaultLuminosityOpacity = 1.0;
    internal const double TintOpacityLight = 0.5;
    internal const double TintOpacityDark = 0.8;
    internal const float BlurRadius = 120.0f;
    internal static readonly TimeSpan AnimationDuration = TimeSpan.FromMilliseconds(250);
}

internal sealed class TenMicaDeviceLostException : Exception;

internal sealed class TenMicaEffect
{
    private readonly TenMicaEffectFactory _factory;

    internal SystemComposition.CompositionEffectBrush? ThemeCrossFadeBrush { get; private set; }
    internal SystemComposition.CompositionEffectBrush? FinalCrossFadeBrush { get; private set; }
    internal SystemComposition.CompositionColorBrush InactiveBrush { get; }
    internal SystemComposition.CompositionSurfaceBrush? LightBrush { get; private set; }
    internal SystemComposition.CompositionSurfaceBrush? DarkBrush { get; private set; }

    internal bool IsFallback => FinalCrossFadeBrush is null;

    internal TenMicaEffect(
        TenMicaEffectFactory factory,
        SystemComposition.CompositionColorBrush inactiveBrush,
        SystemComposition.CompositionEffectBrush? themeCrossFadeBrush = null,
        SystemComposition.CompositionEffectBrush? finalCrossFadeBrush = null,
        SystemComposition.CompositionSurfaceBrush? lightBrush = null,
        SystemComposition.CompositionSurfaceBrush? darkBrush = null
    )
    {
        _factory = factory;
        InactiveBrush = inactiveBrush;
        ThemeCrossFadeBrush = themeCrossFadeBrush;
        FinalCrossFadeBrush = finalCrossFadeBrush;
        LightBrush = lightBrush;
        DarkBrush = darkBrush;
    }

    internal void SetBrushOffset(float offsetX, float offsetY)
    {
        if (IsFallback || LightBrush is null || DarkBrush is null)
        {
            return;
        }

        Vector2 offset = new(offsetX, offsetY);
        LightBrush.Offset = offset;
        DarkBrush.Offset = offset;
    }

    internal void SetTheme(ElementTheme theme, Color? customFallbackColor)
    {
        bool isLight = theme == ElementTheme.Light;
        ThemeCrossFadeBrush?.StartAnimation(
            "ThemeFade.CrossFade",
            isLight ? _factory.CrossFadeForwardAnimation : _factory.CrossFadeBackwardAnimation
        );

        InactiveBrush.Color = customFallbackColor
            ?? (
                isLight
                    ? TenMicaConstants.LuminosityColorLight
                    : TenMicaConstants.LuminosityColorDark
            );
    }

    internal void SetActive(bool isActive)
    {
        FinalCrossFadeBrush?.StartAnimation(
            "CrossFade.CrossFade",
            isActive ? _factory.CrossFadeForwardAnimation : _factory.CrossFadeBackwardAnimation
        );
    }

    internal void FallbackToInactiveBrush()
    {
        ThemeCrossFadeBrush = null;
        FinalCrossFadeBrush = null;
        LightBrush = null;
        DarkBrush = null;
    }
}

internal sealed class TenMicaEffectFactory
{
    [ThreadStatic]
    private static WeakReference<TenMicaEffectFactory>? _threadFactory;

    private readonly SystemComposition.Compositor _compositor;
    private readonly SystemComposition.ImplicitAnimationCollection _implicitInactiveBrushAnimation;
    private readonly TenMicaWallpaperSurfaces _wallpaperSurfaces = new();
    private readonly ILogger<TenMicaEffectFactory>? _logger =
        TenMicaLogHelper.TryGetLogger<TenMicaEffectFactory>();

    private SystemComposition.CompositionEffectFactory? _themeCrossFadeEffectFactory;
    private SystemComposition.CompositionEffectFactory? _finalEffectFactory;
    private TenMicaWallpaperManager? _wallpaperManager;

    internal SystemComposition.ScalarKeyFrameAnimation CrossFadeForwardAnimation { get; }
    internal SystemComposition.ScalarKeyFrameAnimation CrossFadeBackwardAnimation { get; }

    internal TenMicaWallpaperManager WallpaperManager => _wallpaperManager ??= new();

    private TenMicaEffectFactory()
    {
        _compositor = new SystemComposition.Compositor();

        SystemComposition.LinearEasingFunction linearEase =
            _compositor.CreateLinearEasingFunction();

        CrossFadeForwardAnimation = _compositor.CreateScalarKeyFrameAnimation();
        CrossFadeForwardAnimation.InsertKeyFrame(1.0f, 0.0f, linearEase);
        CrossFadeForwardAnimation.Duration = TenMicaConstants.AnimationDuration;

        CrossFadeBackwardAnimation = _compositor.CreateScalarKeyFrameAnimation();
        CrossFadeBackwardAnimation.InsertKeyFrame(1.0f, 1.0f, linearEase);
        CrossFadeBackwardAnimation.Duration = TenMicaConstants.AnimationDuration;

        SystemComposition.ColorKeyFrameAnimation colorAnimation =
            _compositor.CreateColorKeyFrameAnimation();
        colorAnimation.InsertExpressionKeyFrame(1.0f, "this.FinalValue");
        colorAnimation.Target = "Color";

        _implicitInactiveBrushAnimation = _compositor.CreateImplicitAnimationCollection();
        _implicitInactiveBrushAnimation["Color"] = colorAnimation;
    }

    internal static TenMicaEffectFactory GetForCurrentThread()
    {
        if (
            _threadFactory is not null
            && _threadFactory.TryGetTarget(out TenMicaEffectFactory? existing)
        )
        {
            return existing;
        }

        TenMicaEffectFactory created = new();
        _threadFactory = new WeakReference<TenMicaEffectFactory>(created);
        return created;
    }

    internal TenMicaEffect CreateEffect(
        TenMicaAppearanceOptions appearance,
        Color? customFallbackColor
    )
    {
        EnsureEffectFactories();

        TenMicaWallpaperManager wallpaperManager = WallpaperManager;
        bool updated = wallpaperManager.CheckUpdateNeeded();
        _logger?.ZLogInformation(
            $"[TenMicaEffectFactory] CreateEffect: WallpaperUpdated={updated}, MonitorCount={wallpaperManager.Wallpapers.Count}, CustomTint={appearance.CustomTintColor}, CustomLuminosityOpacity={appearance.CustomLuminosityOpacity}, CustomTintOpacity={appearance.CustomTintOpacity}, CustomFallback={customFallbackColor}."
        );

        SystemComposition.CompositionEffectBrush themeCrossFadeBrush =
            _themeCrossFadeEffectFactory!.CreateBrush();
        SystemComposition.CompositionEffectBrush finalCrossFadeBrush =
            _finalEffectFactory!.CreateBrush();
        SystemComposition.CompositionColorBrush inactiveBrush = _compositor.CreateColorBrush(
            customFallbackColor ?? TenMicaConstants.LuminosityColorDark
        );
        inactiveBrush.ImplicitAnimations = _implicitInactiveBrushAnimation;

        SystemComposition.CompositionSurfaceBrush lightBrush =
            _wallpaperSurfaces.DrawToSurfaceWithNewBrush(
                _compositor,
                wallpaperManager,
                isLight: true,
                appearance,
                rebuildBlur: true
            );
        SystemComposition.CompositionSurfaceBrush darkBrush =
            _wallpaperSurfaces.DrawToSurfaceWithNewBrush(
                _compositor,
                wallpaperManager,
                isLight: false,
                appearance,
                rebuildBlur: false
            );

        themeCrossFadeBrush.SetSourceParameter("Light", lightBrush);
        themeCrossFadeBrush.SetSourceParameter("Dark", darkBrush);

        finalCrossFadeBrush.SetSourceParameter("Source1", themeCrossFadeBrush);
        finalCrossFadeBrush.SetSourceParameter("Source2", inactiveBrush);

        return new TenMicaEffect(
            this,
            inactiveBrush,
            themeCrossFadeBrush,
            finalCrossFadeBrush,
            lightBrush,
            darkBrush
        );
    }

    internal TenMicaEffect CreateFallbackEffect(Color? customFallbackColor)
    {
        _logger?.ZLogWarning(
            $"[TenMicaEffectFactory] CreateFallbackEffect: CustomFallback={customFallbackColor}."
        );

        SystemComposition.CompositionColorBrush inactiveBrush = _compositor.CreateColorBrush(
            customFallbackColor ?? TenMicaConstants.LuminosityColorDark
        );
        inactiveBrush.ImplicitAnimations = _implicitInactiveBrushAnimation;
        return new TenMicaEffect(this, inactiveBrush);
    }

    internal void Redraw(TenMicaAppearanceOptions appearance)
    {
        TenMicaWallpaperManager wallpaperManager = WallpaperManager;
        _wallpaperSurfaces.DrawToSurface(
            _compositor,
            wallpaperManager,
            isLight: true,
            appearance,
            rebuildBlur: true
        );
        _wallpaperSurfaces.DrawToSurface(
            _compositor,
            wallpaperManager,
            isLight: false,
            appearance,
            rebuildBlur: false
        );
    }

    internal void RedrawThemeOnly(TenMicaAppearanceOptions appearance)
    {
        TenMicaWallpaperManager wallpaperManager = WallpaperManager;
        _wallpaperSurfaces.DrawToSurface(
            _compositor,
            wallpaperManager,
            isLight: true,
            appearance,
            rebuildBlur: false
        );
        _wallpaperSurfaces.DrawToSurface(
            _compositor,
            wallpaperManager,
            isLight: false,
            appearance,
            rebuildBlur: false
        );
    }

    internal void OnDeviceLost(TenMicaEffect effectToReset, TenMicaAppearanceOptions appearance)
    {
        _logger?.ZLogWarning($"[TenMicaEffectFactory] OnDeviceLost: resetting wallpaper surfaces.");

        TenMicaWallpaperManager wallpaperManager = WallpaperManager;
        _wallpaperSurfaces.Reset();
        _wallpaperSurfaces.DrawToSurface(
            _compositor,
            wallpaperManager,
            isLight: true,
            appearance,
            rebuildBlur: true
        );
        _wallpaperSurfaces.DrawToSurface(
            _compositor,
            wallpaperManager,
            isLight: false,
            appearance,
            rebuildBlur: false
        );

        if (effectToReset.LightBrush is not null && _wallpaperSurfaces.LightSurface is not null)
        {
            effectToReset.LightBrush.Surface = _wallpaperSurfaces.LightSurface;
        }

        if (effectToReset.DarkBrush is not null && _wallpaperSurfaces.DarkSurface is not null)
        {
            effectToReset.DarkBrush.Surface = _wallpaperSurfaces.DarkSurface;
        }
    }

    private void EnsureEffectFactories()
    {
        if (_themeCrossFadeEffectFactory is not null)
        {
            return;
        }

        // Win2D 的 CrossFadeEffect 在 IGraphicsEffectD2D1Interop 中将 Source2 映射到输入槽 0、Source1 映射到输入槽 1，
        // 而 Windows.UI.Composition 在合成 CrossFade 时按 CrossFade=0.0->槽0、1.0->槽1 混合。
        // 为保持 0.0->Light/Source1、1.0->Dark/Source2 的语义与 C++ CrossFadeInterop 一致，这里需要反置 Source1/Source2。
        using CrossFadeEffect themeCrossFadeEffect = new()
        {
            Name = "ThemeFade",
            CrossFade = 1.0f,
            Source1 = new SystemComposition.CompositionEffectSourceParameter("Dark"),
            Source2 = new SystemComposition.CompositionEffectSourceParameter("Light"),
        };
        _themeCrossFadeEffectFactory = _compositor.CreateEffectFactory(
            themeCrossFadeEffect,
            ["ThemeFade.CrossFade"]
        );

        using CrossFadeEffect finalEffect = new()
        {
            Name = "CrossFade",
            CrossFade = 0.0f,
            Source1 = new SystemComposition.CompositionEffectSourceParameter("Source2"),
            Source2 = new SystemComposition.CompositionEffectSourceParameter("Source1"),
        };
        _finalEffectFactory = _compositor.CreateEffectFactory(finalEffect, ["CrossFade.CrossFade"]);
    }
}
