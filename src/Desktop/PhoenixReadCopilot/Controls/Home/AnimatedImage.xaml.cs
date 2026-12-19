using System.Numerics;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using PhoenixReadCopilot.Helpers.Animations;
using Windows.Foundation;
using ZLogger;

namespace PhoenixReadCopilot.Controls.Home;

internal partial class AnimatedImage : UserControl
{
    private static readonly Size DecodeSize = new(240, 240);

    private sealed class ImageLayer(
        SpriteVisual visual,
        LoadedImageSurface surface,
        CompositionSurfaceBrush surfaceBrush,
        CompositionEffectBrush? effectBrush
    ) : IDisposable
    {
        public SpriteVisual Visual { get; } = visual;
        public LoadedImageSurface Surface { get; } = surface;
        public CompositionSurfaceBrush SurfaceBrush { get; } = surfaceBrush;
        public CompositionEffectBrush? EffectBrush { get; } = effectBrush;

        public void Dispose()
        {
            Visual.StopAnimation(nameof(SpriteVisual.Opacity));
            Visual.StopAnimation(nameof(SpriteVisual.Size));
            Visual.Brush = null;
            Visual.Dispose();
            EffectBrush?.Dispose();
            SurfaceBrush.Dispose();
            Surface.Dispose();
        }
    }

    private readonly ILogger<AnimatedImage> _logger;
    private Compositor? _compositor;
    private ContainerVisual? _imageContainer;
    private CompositionVisualSurface? _visualSurface;
    private CompositionSurfaceBrush? _visualSurfaceBrush;
    private CompositionRadialGradientBrush? _maskGradientBrush;
    private CompositionMaskBrush? _maskBrush;
    private SpriteVisual? _maskedVisual;
    private CompositionEffectFactory? _effectFactory;
    private float _effectFactoryBlurAmount = -1f;
    private ImageLayer? _currentLayer;
    private ImageLayer? _outgoingLayer;
    private LoadedImageSurface? _pendingSurface;
    private TypedEventHandler<
        LoadedImageSurface,
        LoadedImageSourceLoadCompletedEventArgs
    >? _pendingLoadCompletedHandler;
    private CompositionScopedBatch? _transitionBatch;
    private int _loadVersion;

    /// <summary>
    /// 背景高斯模糊半径（为 0 时不应用模糊）.
    /// </summary>
    public double BlurAmount
    {
        get => (double)GetValue(BlurAmountProperty);
        set => SetValue(BlurAmountProperty, value);
    }

    public static readonly DependencyProperty BlurAmountProperty = DependencyProperty.Register(
        nameof(BlurAmount),
        typeof(double),
        typeof(AnimatedImage),
        new PropertyMetadata(0d, OnBlurAmountChanged)
    );

    public Uri? ImageUri
    {
        get => (Uri?)GetValue(ImageUriProperty);
        set => SetValue(ImageUriProperty, value);
    }

    public static readonly DependencyProperty ImageUriProperty = DependencyProperty.Register(
        nameof(ImageUri),
        typeof(Uri),
        typeof(AnimatedImage),
        new PropertyMetadata(null, (d, _) => ((AnimatedImage)d).StartLoadCurrentImage())
    );

    public AnimatedImage()
    {
        _logger = Ioc.Default.GetService<ILogger<AnimatedImage>>()
            ?? NullLogger<AnimatedImage>.Instance;
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private static void OnBlurAmountChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is AnimatedImage control)
        {
            control._effectFactory?.Dispose();
            control._effectFactory = null;
            control._effectFactoryBlurAmount = -1f;
            if (control.IsLoaded && control.ImageUri is not null)
            {
                control.StartLoadCurrentImage();
            }
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        EnsureContainer();
        if (ImageUri is not null)
        {
            StartLoadCurrentImage();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ReleaseResources();
    }

    private void EnsureContainer()
    {
        if (_maskedVisual is not null)
        {
            return;
        }

        Visual? hostVisual = this.GetElementVisual();
        if (hostVisual is null)
        {
            return;
        }

        _compositor = hostVisual.Compositor;

        // 离树容器承载未遮罩的模糊图层交叉淡入淡出，避免半透明边缘处双层遮罩 Alpha 叠加后移除旧图造成瞬间变淡
        _imageContainer = _compositor.CreateContainerVisual().LinkSize(hostVisual);

        _visualSurface = _compositor.CreateVisualSurface();
        _visualSurface.SourceVisual = _imageContainer;
        _visualSurface.StartAnimation(
            _visualSurface
                .CreateExpressionAnimation(nameof(CompositionVisualSurface.SourceSize))
                .SetExpression("host.Size")
                .SetParameter("host", hostVisual)
        );

        _visualSurfaceBrush = _compositor.CreateSurfaceBrush(_visualSurface);
        _visualSurfaceBrush.Stretch = CompositionStretch.Fill;

        _maskGradientBrush = CreateOverlayMaskBrush(_compositor);

        _maskBrush = _compositor.CreateMaskBrush();
        _maskBrush.Source = _visualSurfaceBrush;
        _maskBrush.Mask = _maskGradientBrush;

        _maskedVisual = _compositor.CreateSpriteVisual().LinkSize(hostVisual);
        _maskedVisual.Brush = _maskBrush;
        _maskedVisual.Clip = _compositor.CreateInsetClip();

        this.SetChildVisual(_maskedVisual);
    }

    private static CompositionRadialGradientBrush CreateOverlayMaskBrush(Compositor compositor)
    {
        CompositionRadialGradientBrush brush = compositor.CreateRadialGradientBrush();
        brush.MappingMode = CompositionMappingMode.Relative;
        brush.EllipseCenter = new Vector2(0.5f, 0.22f);
        brush.GradientOriginOffset = new Vector2(0f, -0.22f);
        brush.EllipseRadius = new Vector2(0.92f, 0.82f);
        brush.ColorStops.Add(compositor.CreateColorGradientStop(0.0f, Colors.White));
        brush.ColorStops.Add(compositor.CreateColorGradientStop(0.55f, Colors.White));
        brush.ColorStops.Add(compositor.CreateColorGradientStop(0.95f, Colors.Transparent));
        brush.ColorStops.Add(compositor.CreateColorGradientStop(1.0f, Colors.Transparent));
        return brush;
    }

    private void StartLoadCurrentImage()
    {
        if (!IsLoaded)
        {
            return;
        }

        EnsureContainer();
        if (_compositor is null || _imageContainer is null)
        {
            return;
        }

        int version = ++_loadVersion;
        CancelPendingLoad();

        Uri? uri = ImageUri;
        if (uri is null)
        {
            DetachTransitionBatch();
            RemoveAndDisposeLayer(ref _outgoingLayer);
            RemoveAndDisposeLayer(ref _currentLayer);
            return;
        }

        LoadedImageSurface surface = LoadedImageSurface.StartLoadFromUri(uri, DecodeSize);
        _pendingSurface = surface;
        _pendingLoadCompletedHandler = OnLoadCompleted;

        void OnLoadCompleted(
            LoadedImageSurface sender,
            LoadedImageSourceLoadCompletedEventArgs args
        )
        {
            sender.LoadCompleted -= OnLoadCompleted;
            if (ReferenceEquals(_pendingSurface, sender))
            {
                _pendingSurface = null;
                _pendingLoadCompletedHandler = null;
            }

            if (version != _loadVersion)
            {
                return;
            }

            if (!IsLoaded || _compositor is null || _imageContainer is null)
            {
                sender.Dispose();
                return;
            }

            if (args.Status != LoadedImageSourceLoadStatus.Success)
            {
                _logger.ZLogWarning(
                    $"[AnimatedImage] Failed to load backdrop surface '{uri}', Status={args.Status}."
                );
                sender.Dispose();
                return;
            }

            ApplyLoadedSurface(sender);
        }

        surface.LoadCompleted += OnLoadCompleted;
    }

    private void ApplyLoadedSurface(LoadedImageSurface surface)
    {
        if (_compositor is null || _imageContainer is null)
        {
            surface.Dispose();
            return;
        }

        CompositionSurfaceBrush surfaceBrush = _compositor.CreateSurfaceBrush(surface);
        surfaceBrush.Stretch = CompositionStretch.UniformToFill;

        CompositionBrush visualBrush = surfaceBrush;
        CompositionEffectBrush? effectBrush = null;

        float blurAmount = GetClampedBlurAmount();
        if (blurAmount > 0f)
        {
            EnsureEffectFactory(blurAmount);
            if (_effectFactory is not null)
            {
                effectBrush = _effectFactory.CreateBrush();
                effectBrush.SetSourceParameter("Image", surfaceBrush);
                visualBrush = effectBrush;
            }
        }

        SpriteVisual nextVisual = _compositor.CreateSpriteVisual();
        nextVisual.Brush = visualBrush;
        nextVisual.Opacity = 0f;
        nextVisual.LinkSize(_imageContainer);

        ImageLayer nextLayer = new(nextVisual, surface, surfaceBrush, effectBrush);

        DetachTransitionBatch();
        RemoveAndDisposeLayer(ref _outgoingLayer);

        _outgoingLayer = _currentLayer;
        _currentLayer = nextLayer;
        _imageContainer.Children.InsertAtTop(nextVisual);

        int durationMs = 400;
        ScalarKeyFrameAnimation fadeAnimation = _compositor.GetCached(
            $"AnimatedImageFade{durationMs}",
            () =>
                _compositor
                    .CreateScalarKeyFrameAnimation()
                    .SetTarget(nameof(Visual.Opacity))
                    .AddKeyFrame(0f, 0f)
                    .AddKeyFrame(
                        1f,
                        1f,
                        _compositor.CreateCubicBezierEasingFunction(0.42f, 0f, 0.58f, 1f)
                    )
                    .SetDuration(TimeSpan.FromMilliseconds(durationMs))
        );

        CompositionScopedBatch batch = _compositor.CreateScopedBatch(
            CompositionBatchTypes.Animation
        );
        _transitionBatch = batch;
        batch.Completed += (_, _) => OnTransitionBatchCompleted(batch);
        nextVisual.StartAnimation(fadeAnimation);
        batch.End();
    }

    private void OnTransitionBatchCompleted(CompositionScopedBatch batch)
    {
        if (!ReferenceEquals(_transitionBatch, batch))
        {
            batch.Dispose();
            return;
        }

        DetachTransitionBatch();
        if (_currentLayer is not null)
        {
            _currentLayer.Visual.StopAnimation(nameof(SpriteVisual.Opacity));
            _currentLayer.Visual.Opacity = 1f;
        }

        RemoveAndDisposeLayer(ref _outgoingLayer);
    }

    private void EnsureEffectFactory(float blurAmount)
    {
        if (_compositor is null)
        {
            return;
        }

        if (_effectFactory is not null && Math.Abs(_effectFactoryBlurAmount - blurAmount) < 0.01f)
        {
            return;
        }

        _effectFactory?.Dispose();
        try
        {
            using GaussianBlurEffect blurEffect = new()
            {
                Name = "BackdropBlur",
                BlurAmount = blurAmount,
                Optimization = EffectOptimization.Balanced,
                BorderMode = EffectBorderMode.Hard,
                Source = new CompositionEffectSourceParameter("Image"),
            };
            _effectFactory = _compositor.CreateEffectFactory(blurEffect);
            _effectFactoryBlurAmount = blurAmount;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"[AnimatedImage] Failed to create GaussianBlur effect factory.");
            _effectFactory = null;
            _effectFactoryBlurAmount = -1f;
        }
    }

    private float GetClampedBlurAmount()
    {
        double value = BlurAmount;
        return double.IsNaN(value) || value <= 0d ? 0f : (float)value;
    }

    private void CancelPendingLoad()
    {
        if (_pendingSurface is null)
        {
            return;
        }

        if (_pendingLoadCompletedHandler is not null)
        {
            _pendingSurface.LoadCompleted -= _pendingLoadCompletedHandler;
            _pendingLoadCompletedHandler = null;
        }

        _pendingSurface.Dispose();
        _pendingSurface = null;
    }

    private void DetachTransitionBatch()
    {
        if (_transitionBatch is null)
        {
            return;
        }

        _transitionBatch.Dispose();
        _transitionBatch = null;
    }

    private void RemoveAndDisposeLayer(ref ImageLayer? layer)
    {
        if (layer is null)
        {
            return;
        }

        _imageContainer?.Children.Remove(layer.Visual);
        layer.Dispose();
        layer = null;
    }

    private void ReleaseResources()
    {
        ++_loadVersion;
        CancelPendingLoad();
        DetachTransitionBatch();
        RemoveAndDisposeLayer(ref _outgoingLayer);
        RemoveAndDisposeLayer(ref _currentLayer);

        ElementCompositionPreview.SetElementChildVisual(this, null);

        if (_maskedVisual is not null)
        {
            _maskedVisual.StopAnimation(nameof(SpriteVisual.Size));
            _maskedVisual.Brush = null;
            _maskedVisual.Dispose();
            _maskedVisual = null;
        }

        _maskBrush?.Dispose();
        _maskBrush = null;

        _maskGradientBrush?.Dispose();
        _maskGradientBrush = null;

        _visualSurfaceBrush?.Dispose();
        _visualSurfaceBrush = null;

        if (_visualSurface is not null)
        {
            _visualSurface.StopAnimation(nameof(CompositionVisualSurface.SourceSize));
            _visualSurface.SourceVisual = null;
            _visualSurface.Dispose();
            _visualSurface = null;
        }

        if (_imageContainer is not null)
        {
            _imageContainer.StopAnimation(nameof(ContainerVisual.Size));
            _imageContainer.Dispose();
            _imageContainer = null;
        }

        _effectFactory?.Dispose();
        _effectFactory = null;
        _effectFactoryBlurAmount = -1f;
        _compositor = null;
    }
}
