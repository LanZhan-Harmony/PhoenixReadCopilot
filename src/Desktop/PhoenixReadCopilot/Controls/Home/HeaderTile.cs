using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices.WindowsRuntime;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Helpers.Animations;
using PhoenixReadCopilot.ViewModels.Items;
using Windows.Storage.Streams;

namespace PhoenixReadCopilot.Controls.Home;

internal partial class HeaderTile : Button
{
    private const int SampleSize = 16;
    private const int LightLuminanceThreshold = 140;

    private static readonly Vector3 SelectedScale = Vector3.One;
    private static readonly Vector3 DeselectedScale = new(0.8f, 0.8f, 1f);
    private static readonly Vector3 HiddenTextTranslation = new(0f, 110f, 0f);
    private static readonly TimeSpan SelectScaleDuration = TimeSpan.FromMilliseconds(600);
    private static readonly TimeSpan DeselectScaleDuration = TimeSpan.FromMilliseconds(350);
    private static readonly TimeSpan TextSlideDuration = TimeSpan.FromMilliseconds(600);
    private const int TextShowFadeMs = 400;
    private const int TextHideFadeMs = 350;

    private Grid? _rootGrid;
    private Image? _image;
    private StackPanel? _textPanel;
    private Visual? _tileVisual;
    private Visual? _textPanelVisual;
    private HoverLight? _sharedHoverLight;
    private AmbLight? _sharedAmbLight;
    private CompositionScopedBatch? _deselectBatch;
    private CancellationTokenSource? _imageLoadCts;
    private Uri? _pendingImageUri;
    private int _selectionVersion;
    private bool _hasLightsAttached;
    private bool _isImageLoaded;

    /// <summary>
    /// 关联的短剧视图模型.
    /// </summary>
    public DramaItemViewModel? ViewModel
    {
        get => (DramaItemViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(DramaItemViewModel),
        typeof(HeaderTile),
        new PropertyMetadata(null)
    );

    public string ImageUri
    {
        get => (string)GetValue(ImageUriProperty);
        set => SetValue(ImageUriProperty, value);
    }

    public static readonly DependencyProperty ImageUriProperty = DependencyProperty.Register(
        nameof(ImageUri),
        typeof(string),
        typeof(HeaderTile),
        new PropertyMetadata(null, (d, _) => ((HeaderTile)d).OnImageUrlChanged())
    );

    public string Header
    {
        get => (string)GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public static readonly DependencyProperty HeaderProperty = DependencyProperty.Register(
        nameof(Header),
        typeof(string),
        typeof(HeaderTile),
        new PropertyMetadata(null, (d, _) => ((HeaderTile)d).UpdateAutomationName())
    );

    public string Description
    {
        get => (string)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(
        nameof(Description),
        typeof(string),
        typeof(HeaderTile),
        new PropertyMetadata(defaultValue: null)
    );

    public string SampleID
    {
        get => (string)GetValue(SampleIDProperty);
        set => SetValue(SampleIDProperty, value);
    }

    public static readonly DependencyProperty SampleIDProperty = DependencyProperty.Register(
        nameof(SampleID),
        typeof(string),
        typeof(HeaderTile),
        new PropertyMetadata(string.Empty)
    );

    public bool IsSelected
    {
        get => (bool)GetValue(IsSelectedProperty);
        set => SetValue(IsSelectedProperty, value);
    }

    public static readonly DependencyProperty IsSelectedProperty = DependencyProperty.Register(
        nameof(IsSelected),
        typeof(bool),
        typeof(HeaderTile),
        new PropertyMetadata(defaultValue: false, (d, e) =>
            ((HeaderTile)d).IsSelectedChanged((bool)e.OldValue, (bool)e.NewValue)
        )
    );

    /// <summary>
    /// 封面图片是否已完成加载.
    /// </summary>
    public bool IsImageLoaded => _isImageLoaded;

    /// <summary>
    /// 封面图片加载完成事件.
    /// </summary>
    public event EventHandler? ImageLoaded;

    public HeaderTile()
    {
        DefaultStyleKey = typeof(HeaderTile);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        DetachLights();

        if (_image is not null)
        {
            _image.ImageOpened -= OnImageOpened;
            _image.ImageFailed -= OnImageFailed;
        }

        _rootGrid = GetTemplateChild("PART_RootGrid") as Grid;
        _image = GetTemplateChild("PART_Image") as Image;
        _textPanel = GetTemplateChild("TextPanel") as StackPanel;

        UpdateAutomationName();

        if (_image is not null)
        {
            _image.ImageOpened += OnImageOpened;
            _image.ImageFailed += OnImageFailed;
            UpdateImageSource();
        }

        if (_rootGrid is not null && CornerRadius.TopLeft > 0)
        {
            CompositionFactory.SetCornerRadius(_rootGrid, (float)CornerRadius.TopLeft);
        }

        _tileVisual = this.GetElementVisual();
        if (_tileVisual is not null)
        {
            CompositionFactory.StartCentering(_tileVisual);
            _tileVisual.Scale = IsSelected ? SelectedScale : DeselectedScale;
        }

        if (_textPanel is not null)
        {
            _textPanel.EnableCompositionTranslation();
            _textPanelVisual = _textPanel.GetElementVisual();
            if (_textPanelVisual is not null)
            {
                _textPanelVisual.Opacity = IsSelected ? 1f : 0f;
                _textPanelVisual.SetTranslation(IsSelected ? Vector3.Zero : HiddenTextTranslation);
            }
        }
        else
        {
            _textPanelVisual = null;
        }

        if (IsLoaded)
        {
            AttachLights();
        }
    }

    internal void SetSharedLights(HoverLight? hoverLight, AmbLight? ambLight)
    {
        if (
            ReferenceEquals(_sharedHoverLight, hoverLight)
            && ReferenceEquals(_sharedAmbLight, ambLight)
        )
        {
            return;
        }

        DetachLights();
        _sharedHoverLight = hoverLight;
        _sharedAmbLight = ambLight;

        if (IsLoaded)
        {
            AttachLights();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        AttachLights();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        CancelPendingImageLoad();
        DetachLights();
        DetachDeselectBatch();
        _tileVisual?.StopAnimation(nameof(Visual.Scale));
        _textPanelVisual?.StopAnimation(nameof(Visual.Opacity));
        _textPanelVisual?.StopAnimation(CompositionFactory.TRANSLATION);
    }

    private void AttachLights()
    {
        if (
            _hasLightsAttached
            || _rootGrid is null
            || _sharedHoverLight is null
            || _sharedAmbLight is null
        )
        {
            return;
        }

        _sharedHoverLight.AttachTarget(_rootGrid);
        _sharedAmbLight.AttachTarget(_rootGrid);
        _hasLightsAttached = true;
    }

    private void DetachLights()
    {
        if (!_hasLightsAttached || _rootGrid is null)
        {
            return;
        }

        _sharedHoverLight?.DetachTarget(_rootGrid);
        _sharedAmbLight?.DetachTarget(_rootGrid);
        _hasLightsAttached = false;
    }

    /// <summary>
    /// 极速采样当前封面缩略图（16x16）判断主色调是否为浅色.
    /// </summary>
    public async Task<bool?> IsLightImageAsync()
    {
        if (
            !_isImageLoaded
            || _image is null
            || _image.ActualWidth <= 0
            || _image.ActualHeight <= 0
        )
        {
            return null;
        }

        try
        {
            RenderTargetBitmap rtb = new();
            await rtb.RenderAsync(_image, SampleSize, SampleSize);
            if (rtb.PixelWidth <= 0 || rtb.PixelHeight <= 0)
            {
                return null;
            }

            IBuffer pixelBuffer = await rtb.GetPixelsAsync();
            return ComputeIsLightFromBuffer(pixelBuffer);
        }
        catch
        {
            return null;
        }
    }

    private static bool? ComputeIsLightFromBuffer(IBuffer pixelBuffer)
    {
        int byteLength = (int)pixelBuffer.Length;
        if (byteLength < 4)
        {
            return null;
        }

        byte[]? rented = byteLength > 1024 ? ArrayPool<byte>.Shared.Rent(byteLength) : null;
        try
        {
            Span<byte> pixels = rented is not null
                ? rented.AsSpan(0, byteLength)
                : stackalloc byte[byteLength];

            using Stream stream = pixelBuffer.AsStream();
            int read = 0;
            while (read < byteLength)
            {
                int n = stream.Read(pixels[read..]);
                if (n == 0)
                {
                    break;
                }

                read += n;
            }

            long totalLuminance = 0;
            long validPixels = 0;
            for (int i = 0; i + 3 < read; i += 4)
            {
                byte b = pixels[i];
                byte g = pixels[i + 1];
                byte r = pixels[i + 2];
                byte a = pixels[i + 3];
                if (a < 16)
                {
                    continue;
                }

                totalLuminance += (77 * r + 150 * g + 29 * b) >> 8;
                validPixels++;
            }

            if (validPixels == 0)
            {
                return null;
            }

            return (totalLuminance / validPixels) >= LightLuminanceThreshold;
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    private void OnImageUrlChanged()
    {
        UpdateImageSource();
    }

    private void UpdateAutomationName()
    {
        if (!string.IsNullOrEmpty(Header))
        {
            AutomationProperties.SetName(this, Header);
        }
    }

    private void UpdateImageSource()
    {
        CancelPendingImageLoad();
        _isImageLoaded = false;
        _pendingImageUri = null;
        if (_image is null)
        {
            return;
        }

        _image.Source = null;

        if (!Uri.TryCreate(ImageUri, UriKind.Absolute, out Uri? uri))
        {
            return;
        }

        _pendingImageUri = uri;
        CancellationTokenSource cts = new();
        _imageLoadCts = cts;
        _ = LoadImageAsync(uri, cts);
    }

    private async Task LoadImageAsync(Uri uri, CancellationTokenSource cts)
    {
        try
        {
            double scale = XamlRoot?.RasterizationScale is > 0 and var s ? s : 1.0;
            int targetPhysicalWidth = Math.Max(1, (int)Math.Ceiling(250 * scale));

            Uri? resolvedUri = uri;
            if (uri.Scheme is "http" or "https")
            {
                IImageCacheService? cacheService = Ioc.Default.GetService<IImageCacheService>();
                if (cacheService is not null)
                {
                    resolvedUri = await cacheService.GetCachedImageUriAsync(
                        uri,
                        targetPhysicalWidth,
                        cts.Token
                    );
                }
            }

            if (
                resolvedUri is null
                || cts.IsCancellationRequested
                || _image is null
                || _pendingImageUri != uri
            )
            {
                return;
            }

            _image.Source = new BitmapImage(resolvedUri)
            {
                DecodePixelType = DecodePixelType.Physical,
                DecodePixelWidth = targetPhysicalWidth,
                AutoPlay = false,
            };
        }
        catch (OperationCanceledException)
        {
            // 已取消加载
        }
        finally
        {
            if (ReferenceEquals(_imageLoadCts, cts))
            {
                _imageLoadCts = null;
            }

            cts.Dispose();
        }
    }

    private void CancelPendingImageLoad()
    {
        if (_imageLoadCts is null)
        {
            return;
        }

        CancellationTokenSource cts = _imageLoadCts;
        _imageLoadCts = null;
        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException) { }
    }

    private void OnImageOpened(object sender, RoutedEventArgs e)
    {
        _isImageLoaded = true;
        ImageLoaded?.Invoke(this, EventArgs.Empty);
    }

    private void OnImageFailed(object sender, ExceptionRoutedEventArgs e)
    {
        _isImageLoaded = false;
    }

    protected virtual void IsSelectedChanged(object oldValue, object newValue)
    {
        OnIsSelectedChanged();
    }

    private void OnIsSelectedChanged()
    {
        if (_tileVisual is null)
        {
            Canvas.SetZIndex(this, IsSelected ? 10 : 0);
            return;
        }

        int currentVersion = ++_selectionVersion;
        DetachDeselectBatch();

        Compositor compositor = _tileVisual.Compositor;

        if (IsSelected)
        {
            Canvas.SetZIndex(this, 10);
            _tileVisual.StartAnimation(GetScaleAnimation(compositor, selected: true));

            if (_textPanelVisual is not null)
            {
                _textPanelVisual.StartAnimation(
                    CompositionFactory.CreateFade(compositor, 1f, null, TextShowFadeMs)
                );
                _textPanelVisual.StartAnimation(
                    GetTextTranslationAnimation(compositor, show: true)
                );
            }
        }
        else
        {
            CompositionScopedBatch batch = compositor.CreateScopedBatch(
                CompositionBatchTypes.Animation
            );
            _deselectBatch = batch;
            batch.Completed += (_, _) => OnDeselectBatchCompleted(batch, currentVersion);

            _tileVisual.StartAnimation(GetScaleAnimation(compositor, selected: false));

            if (_textPanelVisual is not null)
            {
                _textPanelVisual.StartAnimation(
                    CompositionFactory.CreateFade(compositor, 0f, null, TextHideFadeMs)
                );
                _textPanelVisual.StartAnimation(
                    GetTextTranslationAnimation(compositor, show: false)
                );
            }

            batch.End();
        }
    }

    private void OnDeselectBatchCompleted(CompositionScopedBatch batch, int version)
    {
        if (ReferenceEquals(_deselectBatch, batch))
        {
            DetachDeselectBatch();
        }
        else
        {
            batch.Dispose();
        }

        if (_selectionVersion == version && !IsSelected)
        {
            Canvas.SetZIndex(this, 0);
        }
    }

    private void DetachDeselectBatch()
    {
        if (_deselectBatch is null)
        {
            return;
        }

        _deselectBatch.Dispose();
        _deselectBatch = null;
    }

    private static Vector3KeyFrameAnimation GetScaleAnimation(
        Compositor compositor,
        bool selected
    ) =>
        compositor.GetCached(selected ? "HeaderTileScaleSelect" : "HeaderTileScaleDeselect", () =>
            compositor
                .CreateVector3KeyFrameAnimation()
                .SetTarget(nameof(Visual.Scale))
                .AddKeyFrame(
                    1f,
                    selected ? SelectedScale : DeselectedScale,
                    CubicBezierPoints.FluentDecelerate
                )
                .SetDuration(selected ? SelectScaleDuration : DeselectScaleDuration)
        );

    private static Vector3KeyFrameAnimation GetTextTranslationAnimation(
        Compositor compositor,
        bool show
    ) =>
        compositor.GetCached(show ? "HeaderTileTextShow" : "HeaderTileTextHide", () =>
            compositor
                .CreateVector3KeyFrameAnimation()
                .SetTarget(CompositionFactory.TRANSLATION)
                .AddKeyFrame(
                    1f,
                    show ? Vector3.Zero : HiddenTextTranslation,
                    CubicBezierPoints.FluentDecelerate
                )
                .SetDuration(TextSlideDuration)
        );
}
