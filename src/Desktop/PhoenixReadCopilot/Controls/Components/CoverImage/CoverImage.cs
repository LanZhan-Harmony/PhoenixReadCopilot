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
[TemplatePart(Name = ImagePartName, Type = typeof(Image))]
internal sealed partial class CoverImage : Control
{
    private const string ImagePartName = "PART_Image";

    private Image? _image;
    private Uri? _pendingSource;
    private Uri? _loadedSource;
    private CancellationTokenSource? _loadCts;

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
        new PropertyMetadata(Stretch.UniformToFill)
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

        if (_image is not null)
        {
            _image.ImageOpened -= OnImageOpened;
            _image.ImageFailed -= OnImageFailed;
        }

        _image = GetTemplateChild(ImagePartName) as Image;

        if (_image is not null)
        {
            _image.ImageOpened += OnImageOpened;
            _image.ImageFailed += OnImageFailed;
        }

        QueueLoadImage();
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
        if (_image is null)
        {
            return;
        }

        Uri? targetSource = Source;
        Visual? visual = _image.GetElementVisual();

        if (targetSource is null)
        {
            ResetImage();
            return;
        }

        if (!IsLoaded)
        {
            return;
        }

        if (
            _loadedSource == targetSource
            && _image.Source is not null
            && visual is not null
            && visual.Opacity >= 1f
        )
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
        _image.Source = null;
        ResetOpacity(visual);

        CancellationTokenSource cts = new();
        _loadCts = cts;

        bool enqueued = DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (
                cts.IsCancellationRequested
                || !IsLoaded
                || _image is null
                || _pendingSource != targetSource
            )
            {
                CleanupCts(cts);
                if (_image is not null && _pendingSource == targetSource && !IsLoaded)
                {
                    _pendingSource = null;
                }
                return;
            }

            _ = LoadImageAsync(targetSource, cts);
        });

        if (!enqueued)
        {
            CleanupCts(cts);
            _pendingSource = null;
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
                || _image is null
                || _pendingSource != source
            )
            {
                return;
            }

            _loadedSource = source;
            _image.Source = new BitmapImage(resolvedUri)
            {
                DecodePixelType = DecodePixelType.Physical,
                DecodePixelWidth = targetPhysicalWidth,
                AutoPlay = false,
            };
        }
        catch (OperationCanceledException)
        {
            // 滑出视口或切换源已取消
        }
        finally
        {
            CleanupCts(cts);
        }
    }

    private void OnImageOpened(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _image is null || _loadedSource is null)
        {
            return;
        }

        Visual? visual = _image.GetElementVisual();
        if (visual is null)
        {
            return;
        }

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
        _loadedSource = null;
        if (!IsLoaded || _image is null)
        {
            return;
        }

        ResetOpacity(_image.GetElementVisual());
    }

    private void ResetImage()
    {
        CancelPendingLoad();
        _pendingSource = null;
        _loadedSource = null;

        if (_image is null)
        {
            return;
        }

        if (!IsLoaded || _image.IsLoaded)
        {
            ResetOpacity(_image.GetElementVisual());
        }

        _image.Source = null;
    }

    private static void ResetOpacity(Visual? visual)
    {
        if (visual is not null)
        {
            visual.StopAnimation(nameof(visual.Opacity));
            visual.Opacity = 0f;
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
