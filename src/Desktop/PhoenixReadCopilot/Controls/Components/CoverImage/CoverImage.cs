using CommunityToolkit.Mvvm.DependencyInjection;
using FluentIcons.Common;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Helpers.Animations;
using Symbol = FluentIcons.Common.Symbol;

namespace PhoenixReadCopilot.Controls.Components;

/// <summary>
/// 视频封面图片控件.
/// </summary>
[TemplatePart(Name = ImageHostPartName, Type = typeof(Border))]
internal sealed partial class CoverImage : Control
{
    private const string ImageHostPartName = "PART_ImageHost";

    private Border? _imageHost;
    private ImageBrush? _imageBrush;
    private Uri? _pendingSource;
    private Uri? _loadedSource;
    private CancellationTokenSource? _loadCts;
    private int _imagePixelWidth;
    private int _imagePixelHeight;
    private bool _isImageOpened;

    /// <summary>
    /// 封面图片地址.
    /// </summary>
    public Uri? Source
    {
        get => (Uri?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source),
        typeof(Uri),
        typeof(CoverImage),
        new PropertyMetadata(null, OnSourcePropertyChanged)
    );

    /// <summary>
    /// 图标.
    /// </summary>
    public Symbol Symbol
    {
        get => (Symbol)GetValue(SymbolProperty);
        set => SetValue(SymbolProperty, value);
    }

    public static readonly DependencyProperty SymbolProperty = DependencyProperty.Register(
        nameof(Symbol),
        typeof(Symbol),
        typeof(CoverImage),
        new PropertyMetadata(Symbol.VideoClipMultiple)
    );

    /// <summary>
    /// 图标填充类型
    /// </summary>
    public IconVariant IconVarient
    {
        get => (IconVariant)GetValue(IconVarientProperty);
        set => SetValue(IconVarientProperty, value);
    }

    public static readonly DependencyProperty IconVarientProperty = DependencyProperty.Register(
        nameof(IconVarient),
        typeof(IconVariant),
        typeof(CoverImage),
        new PropertyMetadata(IconVariant.Filled)
    );

    /// <summary>
    /// 图标大小
    /// </summary>
    public double IconSize
    {
        get => (double)GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }

    public static readonly DependencyProperty IconSizeProperty = DependencyProperty.Register(
        nameof(IconSize),
        typeof(double),
        typeof(CoverImage),
        new PropertyMetadata(48d)
    );

    /// <summary>
    /// 解码目标像素宽度，默认为 300.
    /// </summary>
    public int DecodePixelWidth
    {
        get => (int)GetValue(DecodePixelWidthProperty);
        set => SetValue(DecodePixelWidthProperty, value);
    }

    public static readonly DependencyProperty DecodePixelWidthProperty =
        DependencyProperty.Register(
            nameof(DecodePixelWidth),
            typeof(int),
            typeof(CoverImage),
            new PropertyMetadata(300, OnDecodePixelWidthPropertyChanged)
        );

    /// <summary>
    /// 封面拉伸方式 (默认为 UniformToFill).
    /// </summary>
    public Stretch Stretch
    {
        get => (Stretch)GetValue(StretchProperty);
        set => SetValue(StretchProperty, value);
    }

    public static readonly DependencyProperty StretchProperty = DependencyProperty.Register(
        nameof(Stretch),
        typeof(Stretch),
        typeof(CoverImage),
        new PropertyMetadata(Stretch.UniformToFill, OnStretchPropertyChanged)
    );

    public CoverImage()
    {
        DefaultStyleKey = typeof(CoverImage);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <inheritdoc/>
    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        if (_imageBrush is not null)
        {
            _imageBrush.ImageOpened -= OnImageOpened;
            _imageBrush.ImageFailed -= OnImageFailed;
            _imageBrush.ImageSource = null;
        }

        _imageHost = GetTemplateChild(ImageHostPartName) as Border;
        if (_imageHost is not null)
        {
            _imageBrush = _imageHost.Background as ImageBrush ?? new ImageBrush();
            _imageBrush.AlignmentX = AlignmentX.Center;
            _imageBrush.AlignmentY = AlignmentY.Center;
            _imageBrush.Stretch = Stretch;
            _imageBrush.ImageOpened += OnImageOpened;
            _imageBrush.ImageFailed += OnImageFailed;
            if (!ReferenceEquals(_imageHost.Background, _imageBrush))
            {
                _imageHost.Background = _imageBrush;
            }
        }
        else
        {
            _imageBrush = null;
        }

        QueueLoadImage();
    }

    /// <inheritdoc/>
    protected override global::Windows.Foundation.Size MeasureOverride(
        global::Windows.Foundation.Size availableSize
    )
    {
        global::Windows.Foundation.Size baseSize = base.MeasureOverride(availableSize);
        if (
            _imagePixelWidth <= 0
            || _imagePixelHeight <= 0
            || Stretch is not (Stretch.Uniform or Stretch.UniformToFill)
        )
        {
            return baseSize;
        }

        // 仅在单轴固定尺寸（例如只设了 Width 未设 Height）时，补充 ImageBrush 缺失的固有宽高比测量
        if (!double.IsNaN(Width) && double.IsNaN(Height))
        {
            double targetWidth = !double.IsInfinity(availableSize.Width)
                ? Math.Min(availableSize.Width, Math.Max(0, Width))
                : Math.Max(0, Width);
            double targetHeight = targetWidth * _imagePixelHeight / _imagePixelWidth;
            if (!double.IsInfinity(availableSize.Height))
            {
                targetHeight = Math.Min(targetHeight, availableSize.Height);
            }

            return new global::Windows.Foundation.Size(
                targetWidth,
                Math.Max(baseSize.Height, targetHeight)
            );
        }

        if (double.IsNaN(Width) && !double.IsNaN(Height))
        {
            double targetHeight = !double.IsInfinity(availableSize.Height)
                ? Math.Min(availableSize.Height, Math.Max(0, Height))
                : Math.Max(0, Height);
            double targetWidth = targetHeight * _imagePixelWidth / _imagePixelHeight;
            if (!double.IsInfinity(availableSize.Width))
            {
                targetWidth = Math.Min(targetWidth, availableSize.Width);
            }

            return new global::Windows.Foundation.Size(
                Math.Max(baseSize.Width, targetWidth),
                targetHeight
            );
        }

        return baseSize;
    }

    private bool IsSingleAxisSized() =>
        (!double.IsNaN(Width) && double.IsNaN(Height))
        || (double.IsNaN(Width) && !double.IsNaN(Height));

    private void UpdateImagePixelSize(int width, int height)
    {
        if (_imagePixelWidth == width && _imagePixelHeight == height)
        {
            return;
        }

        _imagePixelWidth = width;
        _imagePixelHeight = height;
        if (IsSingleAxisSized())
        {
            InvalidateMeasure();
        }
    }

    private static void OnStretchPropertyChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is CoverImage control && e.NewValue is Stretch stretch)
        {
            control._imageBrush?.Stretch = stretch;

            if (control.IsSingleAxisSized())
            {
                control.InvalidateMeasure();
            }
        }
    }

    private static void OnSourcePropertyChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is CoverImage control)
        {
            control.QueueLoadImage();
        }
    }

    private static void OnDecodePixelWidthPropertyChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is CoverImage control)
        {
            control._pendingSource = null;
            control._loadedSource = null;
            control.QueueLoadImage();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        QueueLoadImage();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (IsLoaded) // 重要！！！
        {
            return;
        }

        ResetImage();
    }

    private void QueueLoadImage()
    {
        if (_imageHost is null || _imageBrush is null)
        {
            return;
        }

        Uri? targetSource = Source;

        if (targetSource is null)
        {
            ResetImage();
            return;
        }

        if (!IsLoaded)
        {
            return;
        }

        if (_loadedSource == targetSource && _imageBrush.ImageSource is not null && _isImageOpened)
        {
            _pendingSource = targetSource;
            return;
        }

        if (_pendingSource == targetSource)
        {
            return;
        }

        CancelPendingLoad();
        _pendingSource = targetSource;
        _loadedSource = null;
        _isImageOpened = false;
        _imageBrush.ImageSource = null;
        ResetOpacity(_imageHost.GetElementVisual());

        CancellationTokenSource cts = new();
        _loadCts = cts;

        bool enqueued = DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (
                cts.IsCancellationRequested
                || !IsLoaded
                || _imageHost is null
                || _imageBrush is null
                || _pendingSource != targetSource
            )
            {
                ClearPendingIfCurrent(cts, targetSource);
                CleanupCts(cts);
                return;
            }

            _ = LoadImageAsync(targetSource, cts);
        });

        if (!enqueued)
        {
            ClearPendingIfCurrent(cts, targetSource);
            CleanupCts(cts);
        }
    }

    private async Task LoadImageAsync(Uri source, CancellationTokenSource cts)
    {
        try
        {
            double scale = XamlRoot?.RasterizationScale is > 0 and var s ? s : 1.0;
            int logicalWidth = DecodePixelWidth > 0 ? DecodePixelWidth : 300;
            int targetPhysicalWidth = Math.Max(1, (int)Math.Ceiling(logicalWidth * scale));

            Uri? resolvedUri = source;
            if (source.Scheme is "http" or "https")
            {
                IImageCacheService? cacheService = Ioc.Default.GetService<IImageCacheService>();
                if (cacheService is not null)
                {
                    resolvedUri = await cacheService.GetCachedImageUriAsync(
                        source,
                        targetPhysicalWidth,
                        cts.Token
                    );
                }
            }

            if (
                resolvedUri is null
                || cts.IsCancellationRequested
                || !IsLoaded
                || _imageHost is null
                || _imageBrush is null
                || _pendingSource != source
            )
            {
                // 若因取消、下载返回空或短暂离树而提前退出，必须清除 _pendingSource，否则 Reload 会永久跳过
                ClearPendingIfCurrent(cts, source);
                return;
            }

            _loadedSource = source;
            _isImageOpened = false;
            _imageBrush.ImageSource = new BitmapImage(resolvedUri)
            {
                DecodePixelType = DecodePixelType.Physical,
                DecodePixelWidth = targetPhysicalWidth,
                AutoPlay = false,
            };
        }
        catch (OperationCanceledException)
        {
            ClearPendingIfCurrent(cts, source);
        }
        finally
        {
            CleanupCts(cts);
        }
    }

    private void OnImageOpened(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _imageHost is null || _loadedSource is null)
        {
            return;
        }

        _isImageOpened = true;

        if (_imageBrush?.ImageSource is BitmapImage bitmap)
        {
            UpdateImagePixelSize(bitmap.PixelWidth, bitmap.PixelHeight);
        }

        Visual? visual = _imageHost.GetElementVisual();
        if (visual is null)
        {
            return;
        }

        // 先将基础 Opacity 置为 1，再从 0->1 播放淡入动画，避免动画完成后底层 Opacity 仍停留在 0
        visual.Opacity = 1f;
        CompositionAnimation fadeAnimation = CompositionFactory.CreateFade(
            visual.Compositor,
            1f,
            0f,
            180
        );
        visual.StartAnimation(nameof(visual.Opacity), fadeAnimation);
    }

    private void OnImageFailed(object sender, ExceptionRoutedEventArgs e)
    {
        _pendingSource = null;
        _loadedSource = null;
        _isImageOpened = false;
        UpdateImagePixelSize(0, 0);
        if (!IsLoaded || _imageHost is null)
        {
            return;
        }

        ResetOpacity(_imageHost.GetElementVisual());
    }

    private void ResetImage()
    {
        CancelPendingLoad();
        _pendingSource = null;
        _loadedSource = null;
        _isImageOpened = false;
        UpdateImagePixelSize(0, 0);

        if (_imageHost is null || _imageBrush is null)
        {
            return;
        }

        if (!IsLoaded || _imageHost.IsLoaded)
        {
            ResetOpacity(_imageHost.GetElementVisual());
        }

        _imageBrush.ImageSource = null;
    }

    private static void ResetOpacity(Visual? visual)
    {
        if (visual is not null)
        {
            visual.StopAnimation(nameof(visual.Opacity));
            // 保持 Border 基础 Opacity=1，避免 WinUI 3 在 Opacity=0 时延迟触发 ImageBrush 解码与绘制
            visual.Opacity = 1f;
        }
    }

    private void ClearPendingIfCurrent(CancellationTokenSource cts, Uri source)
    {
        if (ReferenceEquals(_loadCts, cts) && _pendingSource == source)
        {
            _pendingSource = null;
        }
    }

    private void CancelPendingLoad()
    {
        if (_loadCts is null)
        {
            return;
        }

        CancellationTokenSource cts = _loadCts;
        _loadCts = null;
        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException) { }
    }

    private void CleanupCts(CancellationTokenSource cts)
    {
        if (ReferenceEquals(_loadCts, cts))
        {
            _loadCts = null;
        }

        cts.Dispose();
    }

    /// <summary>
    /// 当容器被 ItemsRepeater 回收移出视口时清理图片并取消在途请求，避免离屏容器常驻显存.
    /// </summary>
    public void Clear()
    {
        ResetImage();
    }

    /// <summary>
    /// 当容器从 ItemsRepeater 回收池重新启用时恢复图片加载.
    /// </summary>
    public void Reload()
    {
        if (Source is not null)
        {
            QueueLoadImage();
        }
    }

    /// <summary>
    /// 静态重载辅助方法，供 ItemsRepeater.ElementPrepared 快捷调用.
    /// </summary>
    public static void Reload(FrameworkElement container)
    {
        FindCoverImage(container)?.Reload();
    }

    /// <summary>
    /// 静态清理辅助方法，供 ItemsRepeater.ElementClearing 快捷调用.
    /// </summary>
    public static void Clear(FrameworkElement container)
    {
        FindCoverImage(container)?.Clear();
    }

    private static CoverImage? FindCoverImage(FrameworkElement container) =>
        container.FindName("CoverImage") as CoverImage ?? container as CoverImage;
}
