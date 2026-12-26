using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Content;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;

namespace PhoenixReadCopilot.Helpers.AcrylicHelpers;

/// <summary>
/// 用于在弹窗或浮层内部绘制亚克力背景的视觉控件.
/// </summary>
public partial class AcrylicVisual : Control
{
    private ContentExternalBackdropLink? _backdropLink;
    private Visual? _placementVisual;
    private readonly SystemBackdropConfiguration _configuration;
    private DesktopAcrylicController? _controller;
    private RectangleClip? _clip;
    private WeakReference<FrameworkElement>? _themeOwnerRef;
    private readonly long _requestedThemeCallbackToken;
    private readonly long _cornerRadiusCallbackToken;
    private bool _isAttached;

    /// <summary>
    /// 初始化 <see cref="AcrylicVisual"/> 类的新实例.
    /// </summary>
    public AcrylicVisual()
    {
        IsTabStop = false;
        IsHitTestVisible = false;

        _configuration = new SystemBackdropConfiguration
        {
            IsInputActive = true,
            Theme = ToBackdropTheme(ActualTheme),
        };

        _requestedThemeCallbackToken = RegisterPropertyChangedCallback(
            RequestedThemeProperty,
            OnRequestedThemeChanged
        );
        _cornerRadiusCallbackToken = RegisterPropertyChangedCallback(
            CornerRadiusProperty,
            OnCornerRadiusChanged
        );
        ActualThemeChanged += OnActualThemeChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>
    /// 将圆角半径绑定到指定元素.
    /// </summary>
    /// <param name="source">源控件.</param>
    public void BindCornerRadius(DependencyObject source)
    {
        SetBinding(
            CornerRadiusProperty,
            new Binding { Source = source, Path = new PropertyPath(nameof(CornerRadius)) }
        );
    }

    /// <summary>
    /// 绑定主题宿主元素，使其深浅色切换时实时同步亚克力主题.
    /// </summary>
    /// <param name="owner">主题宿主元素.</param>
    public void AttachThemeOwner(FrameworkElement owner)
    {
        if (
            _themeOwnerRef is not null
            && _themeOwnerRef.TryGetTarget(out FrameworkElement? previousOwner)
        )
        {
            previousOwner.ActualThemeChanged -= OnOwnerActualThemeChanged;
        }

        _themeOwnerRef = new WeakReference<FrameworkElement>(owner);
        SyncTheme(owner.ActualTheme);
        owner.ActualThemeChanged += OnOwnerActualThemeChanged;
    }

    /// <summary>
    /// 将 <see cref="ElementTheme"/> 转换为 <see cref="SystemBackdropTheme"/>.
    /// </summary>
    internal static SystemBackdropTheme ToBackdropTheme(ElementTheme theme)
    {
        return theme switch
        {
            ElementTheme.Light => SystemBackdropTheme.Light,
            ElementTheme.Dark => SystemBackdropTheme.Dark,
            _ => Application.Current.RequestedTheme == ApplicationTheme.Light
                ? SystemBackdropTheme.Light
                : SystemBackdropTheme.Dark,
        };
    }

    private void SyncTheme(ElementTheme theme)
    {
        if (RequestedTheme != theme)
        {
            RequestedTheme = theme;
        }

        UpdateBackdropTheme(theme);
    }

    private void UpdateBackdropTheme(ElementTheme theme)
    {
        _configuration.Theme = ToBackdropTheme(theme);
        _controller?.SetSystemBackdropConfiguration(_configuration);
    }

    private void AttachController()
    {
        if (_isAttached || !DesktopAcrylicController.IsSupported())
        {
            return;
        }

        Compositor compositor = CompositionTarget.GetCompositorForCurrentThread();
        _backdropLink = ContentExternalBackdropLink.Create(compositor);
        _backdropLink.ExternalBackdropBorderMode = CompositionBorderMode.Soft;

        _placementVisual = _backdropLink.PlacementVisual;
        _placementVisual.BorderMode = CompositionBorderMode.Soft;
        ElementCompositionPreview.SetElementChildVisual(this, _placementVisual);

        BindPlacementVisual();

        _controller = new DesktopAcrylicController();
        _controller.AddSystemBackdropTarget(_backdropLink);
        UpdateBackdropTheme(GetEffectiveTheme());
        _isAttached = true;
    }

    private void DetachController()
    {
        if (!_isAttached)
        {
            return;
        }

        ElementCompositionPreview.SetElementChildVisual(this, null);

        if (_controller is not null && _backdropLink is not null)
        {
            _controller.RemoveSystemBackdropTarget(_backdropLink);
            _controller.Dispose();
        }

        _controller = null;
        _backdropLink?.Dispose();
        _backdropLink = null;
        _placementVisual = null;
        _clip?.Dispose();
        _clip = null;
        _isAttached = false;
    }

    private ElementTheme GetEffectiveTheme()
    {
        if (_themeOwnerRef is not null && _themeOwnerRef.TryGetTarget(out FrameworkElement? owner))
        {
            return owner.ActualTheme;
        }

        return RequestedTheme != ElementTheme.Default ? RequestedTheme : ActualTheme;
    }

    private void BindPlacementVisual()
    {
        if (_placementVisual is null)
        {
            return;
        }

        Visual hostVisual = ElementCompositionPreview.GetElementVisual(this);
        ExpressionAnimation sizeAnimation = hostVisual.Compositor.CreateExpressionAnimation(
            "host.Size"
        );
        sizeAnimation.SetReferenceParameter("host", hostVisual);
        _placementVisual.StartAnimation("Size", sizeAnimation);

        UpdateCornerRadiusClip();
    }

    private void OnCornerRadiusChanged(DependencyObject sender, DependencyProperty dp)
    {
        UpdateCornerRadiusClip();
    }

    private void UpdateCornerRadiusClip()
    {
        if (_placementVisual is null)
        {
            return;
        }

        if (_clip is null)
        {
            Visual hostVisual = ElementCompositionPreview.GetElementVisual(this);
            Compositor compositor = hostVisual.Compositor;
            _clip = compositor.CreateRectangleClip();

            ExpressionAnimation rightAnimation = compositor.CreateExpressionAnimation(
                "host.Size.X"
            );
            rightAnimation.SetReferenceParameter("host", hostVisual);
            _clip.StartAnimation("Right", rightAnimation);

            ExpressionAnimation bottomAnimation = compositor.CreateExpressionAnimation(
                "host.Size.Y"
            );
            bottomAnimation.SetReferenceParameter("host", hostVisual);
            _clip.StartAnimation("Bottom", bottomAnimation);

            _placementVisual.Clip = _clip;
        }

        CornerRadius radius = CornerRadius;
        _clip.TopLeftRadius = new Vector2((float)radius.TopLeft, (float)radius.TopLeft);
        _clip.TopRightRadius = new Vector2((float)radius.TopRight, (float)radius.TopRight);
        _clip.BottomLeftRadius = new Vector2((float)radius.BottomLeft, (float)radius.BottomLeft);
        _clip.BottomRightRadius = new Vector2((float)radius.BottomRight, (float)radius.BottomRight);
    }

    private void OnRequestedThemeChanged(DependencyObject sender, DependencyProperty dp)
    {
        UpdateBackdropTheme(RequestedTheme != ElementTheme.Default ? RequestedTheme : ActualTheme);
    }

    private void OnActualThemeChanged(FrameworkElement sender, object args)
    {
        UpdateBackdropTheme(sender.ActualTheme);
    }

    private void OnOwnerActualThemeChanged(FrameworkElement sender, object args)
    {
        SyncTheme(sender.ActualTheme);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        AttachController();
        UpdateBackdropTheme(GetEffectiveTheme());
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        DetachController();
    }
}
