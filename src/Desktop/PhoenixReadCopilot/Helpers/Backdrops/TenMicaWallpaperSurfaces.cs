using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.UI;
using Windows.Foundation;
using Windows.Graphics.DirectX;
using Windows.UI;
using Windows.Win32;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;
using WinRT;
using ZLogger;
using SystemComposition = Windows.UI.Composition;

namespace PhoenixReadCopilot.Helpers.Backdrops;

internal sealed unsafe class TenMicaWallpaperSurfaces : IDisposable
{
    private static readonly Guid IidCanvasResourceWrapperNative = new(
        "5F10688D-EA55-4D55-A3B0-4DDB55C0C20A"
    );
    private static readonly Guid IidCompositorInterop = new("25297D5C-3AD4-4C9C-B5CF-E36A38512330");
    private static readonly Guid IidCompositionDrawingSurfaceInterop = new(
        "FD04E6E3-FE0C-4C3C-AB19-A07601A576EE"
    );
    private static readonly Guid IidD2D1Device = new("47DD575D-AC05-4CDD-8049-9B02CD16F44C");
    private static readonly Guid IidD2D1DeviceContext = new("E8F7FE7A-191C-466D-AD95-975678BDA998");
    private static readonly Guid IidD2D1Image = new("65019F75-8DA2-497C-B32C-DFA34E48EDE6");

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize
    {
        public int Width;
        public int Height;
    }

    [ThreadStatic]
    private static CanvasDevice? _threadCanvasDevice;

    private readonly ILogger<TenMicaWallpaperSurfaces>? _logger =
        TenMicaLogHelper.TryGetLogger<TenMicaWallpaperSurfaces>();

    private SystemComposition.CompositionGraphicsDevice? _graphicsDevice;
    private CanvasRenderTarget? _combinedWallpaperTarget;
    private CanvasRenderTarget? _blurredWallpaperTarget;
    private CanvasRenderTarget? _themeOutputTarget;

    internal SystemComposition.CompositionDrawingSurface? LightSurface { get; private set; }
    internal SystemComposition.CompositionDrawingSurface? DarkSurface { get; private set; }

    internal SystemComposition.CompositionSurfaceBrush DrawToSurfaceWithNewBrush(
        SystemComposition.Compositor compositor,
        TenMicaWallpaperManager wallpaperManager,
        bool isLight,
        TenMicaAppearanceOptions appearance,
        bool rebuildBlur
    )
    {
        DrawToSurface(compositor, wallpaperManager, isLight, appearance, rebuildBlur);
        SystemComposition.CompositionDrawingSurface surface = isLight
            ? LightSurface!
            : DarkSurface!;
        return CreateSurfaceBrush(compositor, surface);
    }

    internal void DrawToSurface(
        SystemComposition.Compositor compositor,
        TenMicaWallpaperManager wallpaperManager,
        bool isLight,
        TenMicaAppearanceOptions appearance,
        bool rebuildBlur
    )
    {
        int virtualWidth = Math.Max(
            1,
            PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXVIRTUALSCREEN)
        );
        int virtualHeight = Math.Max(
            1,
            PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYVIRTUALSCREEN)
        );
        Size surfaceSize = new(virtualWidth, virtualHeight);

        CanvasDevice canvasDevice = GetOrCreateCanvasDevice();
        _graphicsDevice ??= CreateSystemCompositionGraphicsDevice(compositor, canvasDevice);

        if (rebuildBlur)
        {
            _logger?.ZLogInformation(
                $"[TenMicaWallpaperSurfaces] DrawToSurface: IsLight={isLight}, VirtualSize={virtualWidth}x{virtualHeight}, Wallpapers={wallpaperManager.Wallpapers.Count}."
            );
        }

        try
        {
            SystemComposition.CompositionDrawingSurface surface;
            if (isLight)
            {
                LightSurface ??= _graphicsDevice.CreateDrawingSurface(
                    surfaceSize,
                    DirectXPixelFormat.B8G8R8A8UIntNormalized,
                    DirectXAlphaMode.Premultiplied
                );
                if (LightSurface.Size != surfaceSize)
                {
                    ResizeSystemSurface(LightSurface, virtualWidth, virtualHeight);
                }

                surface = LightSurface;
            }
            else
            {
                DarkSurface ??= _graphicsDevice.CreateDrawingSurface(
                    surfaceSize,
                    DirectXPixelFormat.B8G8R8A8UIntNormalized,
                    DirectXAlphaMode.Premultiplied
                );
                if (DarkSurface.Size != surfaceSize)
                {
                    ResizeSystemSurface(DarkSurface, virtualWidth, virtualHeight);
                }

                surface = DarkSurface;
            }

            DrawToSurfaceCore(
                canvasDevice,
                surface,
                isLight,
                wallpaperManager,
                appearance,
                rebuildBlur,
                virtualWidth,
                virtualHeight
            );
        }
        catch (Exception ex) when (canvasDevice.IsDeviceLost(ex.HResult))
        {
            _logger?.ZLogWarning(
                ex,
                $"[TenMicaWallpaperSurfaces] Direct2D/Win2D device lost (HR=0x{ex.HResult:X8})."
            );
            ResetDevice();
            throw new TenMicaDeviceLostException();
        }
    }

    internal void Reset()
    {
        LightSurface?.Dispose();
        LightSurface = null;

        DarkSurface?.Dispose();
        DarkSurface = null;

        _themeOutputTarget?.Dispose();
        _themeOutputTarget = null;

        _blurredWallpaperTarget?.Dispose();
        _blurredWallpaperTarget = null;

        _combinedWallpaperTarget?.Dispose();
        _combinedWallpaperTarget = null;

        _graphicsDevice?.Dispose();
        _graphicsDevice = null;
    }

    public void Dispose()
    {
        Reset();
    }

    private static CanvasDevice GetOrCreateCanvasDevice()
    {
        _threadCanvasDevice ??= new CanvasDevice();
        return _threadCanvasDevice;
    }

    private static void ResetDevice()
    {
        _threadCanvasDevice?.Dispose();
        _threadCanvasDevice = null;
    }

    private static SystemComposition.CompositionSurfaceBrush CreateSurfaceBrush(
        SystemComposition.Compositor compositor,
        SystemComposition.CompositionDrawingSurface surface
    )
    {
        SystemComposition.CompositionSurfaceBrush brush = compositor.CreateSurfaceBrush(surface);
        brush.Stretch = SystemComposition.CompositionStretch.None;
        brush.HorizontalAlignmentRatio = 0.0f;
        brush.VerticalAlignmentRatio = 0.0f;
        brush.Scale = Vector2.One;
        return brush;
    }

    private void DrawToSurfaceCore(
        CanvasDevice canvasDevice,
        SystemComposition.CompositionDrawingSurface surface,
        bool isLight,
        TenMicaWallpaperManager wallpaperManager,
        TenMicaAppearanceOptions appearance,
        bool rebuildBlur,
        int virtualWidth,
        int virtualHeight
    )
    {
        if (rebuildBlur || _blurredWallpaperTarget is null)
        {
            BuildBlurredWallpaper(canvasDevice, wallpaperManager, virtualWidth, virtualHeight);
        }

        EnsureRenderTarget(ref _themeOutputTarget, canvasDevice, virtualWidth, virtualHeight);

        Color baseRgb = appearance.CustomTintColor
            ?? (
                isLight
                    ? TenMicaConstants.LuminosityColorLight
                    : TenMicaConstants.LuminosityColorDark
            );
        double luminosityOpacity = appearance.CustomLuminosityOpacity
            ?? TenMicaConstants.DefaultLuminosityOpacity;
        double tintOpacity = appearance.CustomTintOpacity
            ?? (isLight ? TenMicaConstants.TintOpacityLight : TenMicaConstants.TintOpacityDark);

        byte luminosityAlpha = OpacityToByte(luminosityOpacity);
        byte tintAlpha = OpacityToByte(tintOpacity);

        using (CanvasDrawingSession ds = _themeOutputTarget!.CreateDrawingSession())
        {
            ds.Clear(Colors.Transparent);

            using ColorSourceEffect luminosityColor = new()
            {
                Color = Color.FromArgb(luminosityAlpha, baseRgb.R, baseRgb.G, baseRgb.B),
            };
            using BlendEffect luminosityBlend = new()
            {
                Mode = BlendEffectMode.Luminosity,
                Background = _blurredWallpaperTarget,
                Foreground = luminosityColor,
            };
            using ColorSourceEffect tintColor = new()
            {
                Color = Color.FromArgb(tintAlpha, baseRgb.R, baseRgb.G, baseRgb.B),
            };
            using BlendEffect finalBlend = new()
            {
                Mode = BlendEffectMode.Color,
                Background = luminosityBlend,
                Foreground = tintColor,
            };

            ds.DrawImage(finalBlend);
        }

        _logger?.ZLogInformation(
            $"[TenMicaWallpaperSurfaces] Surface pixels (IsLight={isLight}, BaseRgb={baseRgb}, LumAlpha={luminosityAlpha}, TintAlpha={tintAlpha}): Combined=[{SamplePixels(_combinedWallpaperTarget, virtualWidth, virtualHeight)}], Blurred=[{SamplePixels(_blurredWallpaperTarget, virtualWidth, virtualHeight)}], Output=[{SamplePixels(_themeOutputTarget, virtualWidth, virtualHeight)}]."
        );

        BlitRenderTargetToSystemSurface(_themeOutputTarget!, surface, _logger);
    }

    private void BuildBlurredWallpaper(
        CanvasDevice canvasDevice,
        TenMicaWallpaperManager wallpaperManager,
        int virtualWidth,
        int virtualHeight
    )
    {
        DESKTOP_WALLPAPER_POSITION position = wallpaperManager.GetPosition();
        int virtualScreenX = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_XVIRTUALSCREEN);
        int virtualScreenY = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_YVIRTUALSCREEN);

        EnsureRenderTarget(ref _combinedWallpaperTarget, canvasDevice, virtualWidth, virtualHeight);
        EnsureRenderTarget(ref _blurredWallpaperTarget, canvasDevice, virtualWidth, virtualHeight);

        DrawCombinedWallpapers(
            canvasDevice,
            _combinedWallpaperTarget!,
            wallpaperManager.Wallpapers,
            position,
            virtualScreenX,
            virtualScreenY,
            virtualWidth,
            virtualHeight,
            _logger
        );

        using CanvasDrawingSession blurDs = _blurredWallpaperTarget!.CreateDrawingSession();
        blurDs.Clear(Colors.Transparent);

        using GaussianBlurEffect blurEffect = new()
        {
            Source = _combinedWallpaperTarget,
            BlurAmount = TenMicaConstants.BlurRadius,
            BorderMode = EffectBorderMode.Hard,
            Optimization = EffectOptimization.Quality,
        };
        blurDs.DrawImage(blurEffect);
    }

    private static SystemComposition.CompositionGraphicsDevice CreateSystemCompositionGraphicsDevice(
        SystemComposition.Compositor compositor,
        CanvasDevice canvasDevice
    )
    {
        void* d2dDevicePtr = GetWin2DNativeResource(canvasDevice, IidD2D1Device);
        nint compositorInteropPtr = QueryWinRTInterface(compositor, IidCompositorInterop);
        nint graphicsDevicePtr = nint.Zero;

        try
        {
            void** vtbl = *(void***)compositorInteropPtr;
            // ICompositorInterop::CreateGraphicsDevice (vtbl[5])
            var createGraphicsDevice = (delegate* unmanaged[Stdcall]<nint, void*, nint*, int>)
                vtbl[5];
            int hr = createGraphicsDevice(compositorInteropPtr, d2dDevicePtr, &graphicsDevicePtr);
            Marshal.ThrowExceptionForHR(hr);

            return MarshalInspectable<SystemComposition.CompositionGraphicsDevice>.FromAbi(
                graphicsDevicePtr
            );
        }
        finally
        {
            if (graphicsDevicePtr != nint.Zero)
            {
                Marshal.Release(graphicsDevicePtr);
            }

            Marshal.Release(compositorInteropPtr);
            Marshal.Release((nint)d2dDevicePtr);
        }
    }

    private static void ResizeSystemSurface(
        SystemComposition.CompositionDrawingSurface surface,
        int width,
        int height
    )
    {
        nint surfaceInteropPtr = QueryWinRTInterface(surface, IidCompositionDrawingSurfaceInterop);
        try
        {
            void** vtbl = *(void***)surfaceInteropPtr;
            // ICompositionDrawingSurfaceInterop::Resize (vtbl[5])
            var resize = (delegate* unmanaged[Stdcall]<nint, NativeSize, int>)vtbl[5];
            int hr = resize(surfaceInteropPtr, new NativeSize { Width = width, Height = height });
            Marshal.ThrowExceptionForHR(hr);
        }
        finally
        {
            Marshal.Release(surfaceInteropPtr);
        }
    }

    private static void BlitRenderTargetToSystemSurface(
        CanvasRenderTarget sourceTarget,
        SystemComposition.CompositionDrawingSurface destinationSurface,
        ILogger? logger
    )
    {
        ID2D1Image* sourceImage = (ID2D1Image*)GetWin2DNativeResource(sourceTarget, IidD2D1Image);
        nint surfaceInteropPtr = QueryWinRTInterface(
            destinationSurface,
            IidCompositionDrawingSurfaceInterop
        );
        ID2D1DeviceContext* d2dContext = null;
        bool beganDraw = false;

        try
        {
            void** vtbl = *(void***)surfaceInteropPtr;
            // ICompositionDrawingSurfaceInterop::BeginDraw (vtbl[3])
            var beginDraw = (delegate* unmanaged[Stdcall]<
                nint,
                void*,
                Guid*,
                void**,
                NativePoint*,
                int>)
                vtbl[3];

            Guid d2dContextIid = IidD2D1DeviceContext;
            NativePoint offset = default;
            int hr = beginDraw(
                surfaceInteropPtr,
                null,
                &d2dContextIid,
                (void**)&d2dContext,
                &offset
            );
            Marshal.ThrowExceptionForHR(hr);
            beganDraw = true;

            d2dContext->SetDpi(96.0f, 96.0f);
            d2dContext->SetUnitMode(D2D1_UNIT_MODE.D2D1_UNIT_MODE_PIXELS);
            Matrix3x2 identity = Matrix3x2.Identity;
            d2dContext->SetTransform((D2D_MATRIX_3X2_F*)&identity);
            D2D_POINT_2F targetOffset = new() { x = offset.X, y = offset.Y };
            d2dContext->DrawImage(
                sourceImage,
                &targetOffset,
                null,
                D2D1_INTERPOLATION_MODE.D2D1_INTERPOLATION_MODE_NEAREST_NEIGHBOR,
                D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_SOURCE_COPY
            );
            logger?.ZLogInformation(
                $"[TenMicaWallpaperSurfaces] BlitRenderTargetToSystemSurface: Offset=({offset.X},{offset.Y}), SourceSize={sourceTarget.SizeInPixels.Width}x{sourceTarget.SizeInPixels.Height}, DestSize={destinationSurface.Size.Width}x{destinationSurface.Size.Height}."
            );
        }
        finally
        {
            if (d2dContext != null)
            {
                d2dContext->Release();
            }

            if (beganDraw)
            {
                void** vtbl = *(void***)surfaceInteropPtr;
                // ICompositionDrawingSurfaceInterop::EndDraw (vtbl[4])
                var endDraw = (delegate* unmanaged[Stdcall]<nint, int>)vtbl[4];
                int endHr = endDraw(surfaceInteropPtr);
                Marshal.ThrowExceptionForHR(endHr);
            }

            Marshal.Release(surfaceInteropPtr);
            sourceImage->Release();
        }
    }

    private static void* GetWin2DNativeResource(object win2DObject, Guid resourceIid)
    {
        nint wrapperPtr = QueryWinRTInterface(win2DObject, IidCanvasResourceWrapperNative);
        try
        {
            void** vtbl = *(void***)wrapperPtr;
            // ICanvasResourceWrapperNative::GetNativeResource (vtbl[3])
            var getNativeResource = (delegate* unmanaged[Stdcall]<
                nint,
                void*,
                float,
                Guid*,
                void**,
                int>)
                vtbl[3];

            void* nativeResource = null;
            int hr = getNativeResource(wrapperPtr, null, 0.0f, &resourceIid, &nativeResource);
            Marshal.ThrowExceptionForHR(hr);
            return nativeResource;
        }
        finally
        {
            Marshal.Release(wrapperPtr);
        }
    }

    private static nint QueryWinRTInterface(object winRTObject, Guid iid)
    {
        nint inspectable = MarshalInspectable<object>.FromManaged(winRTObject);
        try
        {
            int hr = Marshal.QueryInterface(inspectable, in iid, out nint result);
            Marshal.ThrowExceptionForHR(hr);
            return result;
        }
        finally
        {
            Marshal.Release(inspectable);
        }
    }

    private static void EnsureRenderTarget(
        ref CanvasRenderTarget? target,
        CanvasDevice device,
        int width,
        int height
    )
    {
        if (
            target is not null
            && (int)target.SizeInPixels.Width == width
            && (int)target.SizeInPixels.Height == height
        )
        {
            return;
        }

        target?.Dispose();
        target = new CanvasRenderTarget(device, width, height, 96.0f);
    }

    private static void DrawCombinedWallpapers(
        CanvasDevice device,
        CanvasRenderTarget target,
        IReadOnlyList<TenMicaWallpaperInfo> wallpapers,
        DESKTOP_WALLPAPER_POSITION position,
        int virtualScreenX,
        int virtualScreenY,
        int virtualWidth,
        int virtualHeight,
        ILogger? logger
    )
    {
        using CanvasDrawingSession ds = target.CreateDrawingSession();
        ds.Clear(Colors.Black);

        if (wallpapers.Count == 0)
        {
            logger?.ZLogWarning(
                $"[TenMicaWallpaperSurfaces] DrawCombinedWallpapers: wallpapers list is empty, filling solid black."
            );
            return;
        }

        if (position == DESKTOP_WALLPAPER_POSITION.DWPOS_SPAN)
        {
            TenMicaWallpaperInfo first = wallpapers[0];
            using CanvasBitmap? bitmap = TryLoadBitmap(device, first.Path, logger);
            if (bitmap is null)
            {
                logger?.ZLogWarning(
                    $"[TenMicaWallpaperSurfaces] Span wallpaper bitmap unavailable (Path={first.Path}), filling SolidColor={first.SolidColor}."
                );
                ds.FillRectangle(0, 0, virtualWidth, virtualHeight, first.SolidColor);
                return;
            }

            float bmpW = bitmap.SizeInPixels.Width;
            float bmpH = bitmap.SizeInPixels.Height;
            logger?.ZLogInformation(
                $"[TenMicaWallpaperSurfaces] Drawing Span wallpaper: Path={first.Path}, BitmapSize={bmpW}x{bmpH}."
            );
            float scale = Math.Max(virtualWidth / bmpW, virtualHeight / bmpH);
            float destW = bmpW * scale;
            float destH = bmpH * scale;
            float destLeft = (virtualWidth - destW) / 2.0f;
            float destTop = (virtualHeight - destH) / 2.0f;

            ds.DrawImage(bitmap, new Rect(destLeft, destTop, destW, destH));
            return;
        }

        foreach (TenMicaWallpaperInfo info in wallpapers)
        {
            float left = info.Rect.left - virtualScreenX;
            float top = info.Rect.top - virtualScreenY;
            float width = info.Rect.right - info.Rect.left;
            float height = info.Rect.bottom - info.Rect.top;
            if (width <= 0 || height <= 0)
            {
                continue;
            }

            Rect monitorRect = new(left, top, width, height);
            using CanvasBitmap? bitmap = TryLoadBitmap(device, info.Path, logger);
            if (bitmap is null)
            {
                logger?.ZLogWarning(
                    $"[TenMicaWallpaperSurfaces] Monitor wallpaper bitmap unavailable (Path={info.Path}), filling SolidColor={info.SolidColor}, Rect=({left},{top},{width},{height})."
                );
                ds.FillRectangle(monitorRect, info.SolidColor);
                continue;
            }

            float bmpW = bitmap.SizeInPixels.Width;
            float bmpH = bitmap.SizeInPixels.Height;
            logger?.ZLogInformation(
                $"[TenMicaWallpaperSurfaces] Drawing wallpaper: Position={position}, Path={info.Path}, BitmapSize={bmpW}x{bmpH}, MonitorRect=({left},{top},{width},{height})."
            );

            switch (position)
            {
                case DESKTOP_WALLPAPER_POSITION.DWPOS_FILL:
                {
                    float scale = Math.Max(width / bmpW, height / bmpH);
                    float destW = bmpW * scale;
                    float destH = bmpH * scale;
                    float destLeft = left + (width - destW) / 2.0f;
                    float destTop = top + (height - destH) / 2.0f;
                    using (ds.CreateLayer(1.0f, monitorRect))
                    {
                        ds.DrawImage(bitmap, new Rect(destLeft, destTop, destW, destH));
                    }
                    break;
                }

                case DESKTOP_WALLPAPER_POSITION.DWPOS_FIT:
                {
                    float scale = Math.Min(width / bmpW, height / bmpH);
                    float destW = bmpW * scale;
                    float destH = bmpH * scale;
                    float destLeft = left + (width - destW) / 2.0f;
                    float destTop = top + (height - destH) / 2.0f;
                    ds.FillRectangle(monitorRect, info.SolidColor);
                    ds.DrawImage(bitmap, new Rect(destLeft, destTop, destW, destH));
                    break;
                }

                case DESKTOP_WALLPAPER_POSITION.DWPOS_STRETCH:
                    ds.DrawImage(bitmap, monitorRect);
                    break;

                case DESKTOP_WALLPAPER_POSITION.DWPOS_TILE:
                {
                    using CanvasImageBrush tileBrush = new(device, bitmap)
                    {
                        ExtendX = CanvasEdgeBehavior.Wrap,
                        ExtendY = CanvasEdgeBehavior.Wrap,
                        Transform = Matrix3x2.CreateTranslation(left, top),
                    };
                    ds.FillRectangle(monitorRect, tileBrush);
                    break;
                }

                case DESKTOP_WALLPAPER_POSITION.DWPOS_CENTER:
                {
                    float destLeft = left + (width - bmpW) / 2.0f;
                    float destTop = top + (height - bmpH) / 2.0f;
                    ds.FillRectangle(monitorRect, info.SolidColor);
                    using (ds.CreateLayer(1.0f, monitorRect))
                    {
                        ds.DrawImage(bitmap, new Rect(destLeft, destTop, bmpW, bmpH));
                    }
                    break;
                }
            }
        }
    }

    private static CanvasBitmap? TryLoadBitmap(CanvasDevice device, string? path, ILogger? logger)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        try
        {
            return Task.Run(async () =>
                    await CanvasBitmap.LoadAsync(device, path, 96.0f).AsTask().ConfigureAwait(false)
                )
                .GetAwaiter()
                .GetResult();
        }
        catch (Exception ex)
        {
            logger?.ZLogWarning(
                ex,
                $"[TenMicaWallpaperSurfaces] Failed to load wallpaper bitmap from '{path}'."
            );
            return null;
        }
    }

    private static byte OpacityToByte(double opacity)
    {
        return (byte)Math.Round(Math.Clamp(opacity, 0.0, 1.0) * 255.0);
    }

    private static string SamplePixels(CanvasRenderTarget? target, int width, int height)
    {
        if (target is null || width <= 0 || height <= 0)
        {
            return "null";
        }

        try
        {
            int x1 = Math.Clamp(width / 6, 0, width - 1);
            int y1 = Math.Clamp(height / 6, 0, height - 1);
            int x2 = Math.Clamp(width / 2, 0, width - 1);
            int y2 = Math.Clamp(height / 2, 0, height - 1);
            int x3 = Math.Clamp(width * 5 / 6, 0, width - 1);
            int y3 = Math.Clamp(height * 5 / 6, 0, height - 1);
            return $"{FormatPixel(target, x1, y1)}, {FormatPixel(target, x2, y2)}, {FormatPixel(target, x3, y3)}";
        }
        catch (Exception ex)
        {
            return $"err:{ex.GetType().Name}";
        }
    }

    private static string FormatPixel(CanvasRenderTarget target, int x, int y)
    {
        byte[] bgra = target.GetPixelBytes(x, y, 1, 1);
        return $"#{bgra[3]:X2}{bgra[2]:X2}{bgra[1]:X2}{bgra[0]:X2}";
    }
}
