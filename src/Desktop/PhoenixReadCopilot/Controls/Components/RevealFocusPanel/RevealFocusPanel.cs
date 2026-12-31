using System.ComponentModel;
using System.Numerics;
using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.Settings;
using PhoenixReadCopilot.Helpers.Animations;
using Windows.Foundation;

namespace PhoenixReadCopilot.Controls.Components;

public sealed partial class RevealFocusPanel : Grid
{
    private const float StrokeThickness = 1.0f;
    private const float HalfStroke = StrokeThickness / 2.0f;
    private const string EllipseCenterExpression =
        "globalProperty.MousePosition - localProperty.elementPosition";

    private static readonly Vector2 InitialMousePosition = new(float.MaxValue, float.MaxValue);
    private static readonly float NormalCullRadius =
        Math.Max(RevealBrush.NormalRevealRadius.X, RevealBrush.NormalRevealRadius.Y) + 4f;
    private static readonly float NormalCullRadiusSquared = NormalCullRadius * NormalCullRadius;
    private static readonly float PressedCullRadius =
        (Math.Max(RevealBrush.NormalRevealRadius.X, RevealBrush.NormalRevealRadius.Y) * 3f) + 4f;
    private static readonly float PressedCullRadiusSquared = PressedCullRadius * PressedCullRadius;

    private static readonly ConditionalWeakTable<FrameworkElement, AttachedItem> AttachedItems = [];

    private ISettingsService? _settingsService;
    private Compositor? _compositor;
    private Canvas? _backgroundCanvas;
    private Canvas? _foregroundCanvas;
    private PointerEventHandler? _onUpdateMousePosition;
    private PointerEventHandler? _onPanelPointerExited;
    private CompositionPropertySet? _globalPropertySet;
    private ScalarKeyFrameAnimation? _opacityForwardAnimation;
    private ScalarKeyFrameAnimation? _opacityBackwardAnimation;
    private Vector2KeyFrameAnimation? _revealBrushRadiusForwardAnimation;
    private Vector2KeyFrameAnimation? _revealBrushRadiusBackwardAnimation;
    private ExpressionAnimation? _ellipseCenterExpressionAnimation;
    private ContainerVisual? _backgroundContainer;
    private ContainerVisual? _foregroundContainer;
    private AmbLight? _sharedAmbLight;
    private HoverLight? _sharedHoverLight;

    private Vector2 _lastMousePosition = InitialMousePosition;
    private bool _isPointerInside;
    private bool _isBoundsRefreshScheduled;
    private bool _isEffectsEnabled;
    private bool _isResourceCreationScheduled;

    private readonly List<AttachedItem> _activeItems = [];
    private readonly List<WeakReference<FrameworkElement>> _attachedElements = [];
    private readonly List<WeakReference<AttachedItem>> _parkedItems = [];

    /// <summary>
    /// 是否为附加的子元素开启共享环境光与悬停聚光灯（默认关闭，建议仅在封面卡片等面板开启）.
    /// </summary>
    public bool EnableLight
    {
        get => (bool)GetValue(EnableLightProperty);
        set => SetValue(EnableLightProperty, value);
    }

    public static DependencyProperty EnableLightProperty { get; } =
        DependencyProperty.Register(
            nameof(EnableLight),
            typeof(bool),
            typeof(RevealFocusPanel),
            new PropertyMetadata(false, OnEnableLightChanged)
        );

    public static DependencyProperty EnableItemLightProperty { get; } =
        DependencyProperty.RegisterAttached(
            "EnableItemLight",
            typeof(bool?),
            typeof(RevealFocusPanel),
            new PropertyMetadata(null, OnEnableItemLightChanged)
        );

    public static void SetEnableItemLight(FrameworkElement element, bool? value)
    {
        element.SetValue(EnableItemLightProperty, value);
    }

    public static bool? GetEnableItemLight(FrameworkElement element)
    {
        return (bool?)element.GetValue(EnableItemLightProperty);
    }

    public static DependencyProperty AttachToPanelProperty { get; } =
        DependencyProperty.RegisterAttached(
            "AttachToPanel",
            typeof(RevealFocusPanel),
            typeof(RevealFocusPanel),
            new PropertyMetadata(null, OnAttachToPanelChanged)
        );

    public static void SetAttachToPanel(FrameworkElement element, RevealFocusPanel? panel)
    {
        element.SetValue(AttachToPanelProperty, panel);
    }

    public static RevealFocusPanel? GetAttachToPanel(FrameworkElement element)
    {
        return (RevealFocusPanel?)element.GetValue(AttachToPanelProperty);
    }

    public RevealFocusPanel()
    {
        _isEffectsEnabled = ReadEffectsEnabled();
        Loaded += OnPanelLoaded;
        Unloaded += OnPanelUnloaded;
    }

    private bool ReadEffectsEnabled()
    {
        return (_settingsService ??= Ioc.Default.GetService<ISettingsService>())
            ?.Settings
            .EnableAdvancedVisualEffects
            ?? true;
    }

    private void OnPanelLoaded(object sender, RoutedEventArgs e)
    {
        _settingsService ??= Ioc.Default.GetService<ISettingsService>();
        if (_settingsService is not null)
        {
            _settingsService.Settings.PropertyChanged -= OnSettingsPropertyChanged;
            _settingsService.Settings.PropertyChanged += OnSettingsPropertyChanged;
        }

        UpdateEffectsEnabled();
    }

    private void OnPanelUnloaded(object sender, RoutedEventArgs e)
    {
        _settingsService?.Settings.PropertyChanged -= OnSettingsPropertyChanged;
        DisposeParkedItems();
    }

    private void DisposeParkedItems()
    {
        if (_parkedItems.Count == 0)
        {
            return;
        }

        for (int i = _parkedItems.Count - 1; i >= 0; i--)
        {
            if (_parkedItems[i].TryGetTarget(out AttachedItem? item))
            {
                if (item.IsParked)
                {
                    item.DisposeAndRemove();
                }
                else
                {
                    item.ClearInParkedList();
                }
            }
        }

        _parkedItems.Clear();
    }

    private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppSettings.EnableAdvancedVisualEffects))
        {
            DispatcherQueue?.TryEnqueue(UpdateEffectsEnabled);
        }
    }

    private void UpdateEffectsEnabled()
    {
        bool enabled = ReadEffectsEnabled();
        if (_isEffectsEnabled == enabled)
        {
            return;
        }

        _isEffectsEnabled = enabled;

        if (!enabled)
        {
            _isPointerInside = false;
            _lastMousePosition = InitialMousePosition;
            _globalPropertySet?.InsertVector2("MousePosition", InitialMousePosition);

            DisposeParkedItems();

            for (int i = _attachedElements.Count - 1; i >= 0; i--)
            {
                if (!_attachedElements[i].TryGetTarget(out FrameworkElement? child))
                {
                    _attachedElements.RemoveAt(i);
                    continue;
                }

                if (AttachedItems.TryGetValue(child, out AttachedItem? item))
                {
                    item.Dispose();
                    AttachedItems.Remove(child);
                }
            }

            DestroyResources();
        }
        else if (_attachedElements.Count > 0)
        {
            AttachPendingElements();
        }
    }

    private void ScheduleCreateResourcesAndAttach()
    {
        if (_isResourceCreationScheduled || !_isEffectsEnabled)
        {
            return;
        }

        DispatcherQueue? dispatcherQueue = DispatcherQueue;
        if (dispatcherQueue is null)
        {
            return;
        }

        _isResourceCreationScheduled = true;
        bool enqueued = dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Normal, () =>
        {
            _isResourceCreationScheduled = false;
            if (!_isEffectsEnabled)
            {
                return;
            }

            AttachPendingElements();
        });

        if (!enqueued)
        {
            _isResourceCreationScheduled = false;
        }
    }

    private void AttachPendingElements()
    {
        if (!_isEffectsEnabled || _attachedElements.Count == 0)
        {
            return;
        }

        CreateResourcesIfNeeded();
        for (int i = _attachedElements.Count - 1; i >= 0; i--)
        {
            if (!_attachedElements[i].TryGetTarget(out FrameworkElement? child))
            {
                _attachedElements.RemoveAt(i);
                continue;
            }

            if (!ReferenceEquals(GetAttachToPanel(child), this))
            {
                _attachedElements.RemoveAt(i);
                continue;
            }

            if (AttachedItems.TryGetValue(child, out AttachedItem? existing))
            {
                if (existing.IsOwnedBy(this))
                {
                    existing.Resume();
                    continue;
                }

                existing.Dispose();
                AttachedItems.Remove(child);
            }

            AttachedItem item = new(child, this);
            AttachedItems.Add(child, item);
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Size arrangedSize = base.ArrangeOverride(finalSize);

        if (_isEffectsEnabled && _activeItems.Count > 0)
        {
            foreach (AttachedItem item in _activeItems)
            {
                item.MarkBoundsDirty();
            }

            ScheduleBoundsRefresh();
        }

        return arrangedSize;
    }

    private static void ApplyCornerRadius(
        CornerRadius cornerRadius,
        CompositionRoundedRectangleGeometry borderGeometry,
        CompositionRoundedRectangleGeometry overlayGeometry
    )
    {
        float radius = (float)cornerRadius.TopLeft;
        float adjustedRadius = Math.Max(0.0f, radius - HalfStroke);
        borderGeometry.CornerRadius = new Vector2(adjustedRadius, adjustedRadius);
        overlayGeometry.CornerRadius = new Vector2(radius, radius);
    }

    private static Action RegisterCornerRadiusCallback(
        DependencyObject element,
        DependencyProperty property,
        CompositionRoundedRectangleGeometry borderGeometry,
        CompositionRoundedRectangleGeometry overlayGeometry
    )
    {
        long token = element.RegisterPropertyChangedCallback(property, (obj, prop) =>
        {
            CornerRadius cornerRadius = (CornerRadius)obj.GetValue(prop);
            ApplyCornerRadius(cornerRadius, borderGeometry, overlayGeometry);
        });

        return () => element.UnregisterPropertyChangedCallback(property, token);
    }

    private static Action? SyncCornerRadius(
        FrameworkElement element,
        CompositionRoundedRectangleGeometry borderGeometry,
        CompositionRoundedRectangleGeometry overlayGeometry
    )
    {
        if (element is Control control)
        {
            ApplyCornerRadius(control.CornerRadius, borderGeometry, overlayGeometry);
            return RegisterCornerRadiusCallback(
                control,
                Control.CornerRadiusProperty,
                borderGeometry,
                overlayGeometry
            );
        }

        if (element is ContentPresenter contentPresenter)
        {
            ApplyCornerRadius(contentPresenter.CornerRadius, borderGeometry, overlayGeometry);
            return RegisterCornerRadiusCallback(
                contentPresenter,
                ContentPresenter.CornerRadiusProperty,
                borderGeometry,
                overlayGeometry
            );
        }

        if (element is Grid grid)
        {
            ApplyCornerRadius(grid.CornerRadius, borderGeometry, overlayGeometry);
            return RegisterCornerRadiusCallback(
                grid,
                CornerRadiusProperty,
                borderGeometry,
                overlayGeometry
            );
        }

        if (element is Border border)
        {
            ApplyCornerRadius(border.CornerRadius, borderGeometry, overlayGeometry);
            return RegisterCornerRadiusCallback(
                border,
                Border.CornerRadiusProperty,
                borderGeometry,
                overlayGeometry
            );
        }

        return null;
    }

    private static void OnAttachToPanelChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is not FrameworkElement child)
        {
            return;
        }

        if (e.NewValue is not RevealFocusPanel revealFocusPanel)
        {
            if (AttachedItems.TryGetValue(child, out AttachedItem? clearingItem))
            {
                if (e.OldValue is RevealFocusPanel oldPanel && oldPanel.IsLoaded)
                {
                    clearingItem.Park();
                }
                else
                {
                    if (e.OldValue is RevealFocusPanel unloadedOldPanel)
                    {
                        unloadedOldPanel.RemoveAttachedElement(child);
                    }

                    clearingItem.Dispose();
                    AttachedItems.Remove(child);
                }
            }
            else if (e.OldValue is RevealFocusPanel detachedOldPanel)
            {
                detachedOldPanel.RemoveAttachedElement(child);
            }

            return;
        }

        if (AttachedItems.TryGetValue(child, out AttachedItem? existingItem))
        {
            if (
                existingItem.IsOwnedBy(revealFocusPanel)
                && revealFocusPanel._isEffectsEnabled
                && revealFocusPanel._globalPropertySet is not null
            )
            {
                existingItem.Resume();
                return;
            }

            if (e.OldValue is RevealFocusPanel previousPanel)
            {
                previousPanel.RemoveAttachedElement(child);
            }
            else if (!existingItem.IsOwnedBy(revealFocusPanel))
            {
                existingItem.RemoveFromOwnerList(child);
            }

            existingItem.Dispose();
            AttachedItems.Remove(child);
        }
        else if (e.OldValue is RevealFocusPanel oldPanel)
        {
            oldPanel.RemoveAttachedElement(child);
        }

        revealFocusPanel.AddAttachedElement(child);

        if (!revealFocusPanel._isEffectsEnabled)
        {
            return;
        }

        if (revealFocusPanel._globalPropertySet is null)
        {
            revealFocusPanel.ScheduleCreateResourcesAndAttach();
            return;
        }

        AttachedItem item = new(child, revealFocusPanel);
        AttachedItems.Add(child, item);
    }

    private void AddAttachedElement(FrameworkElement child)
    {
        for (int i = _attachedElements.Count - 1; i >= 0; i--)
        {
            if (!_attachedElements[i].TryGetTarget(out FrameworkElement? existing))
            {
                _attachedElements.RemoveAt(i);
            }
            else if (ReferenceEquals(existing, child))
            {
                return;
            }
        }

        _attachedElements.Add(new WeakReference<FrameworkElement>(child));
    }

    private void RemoveAttachedElement(FrameworkElement child)
    {
        for (int i = _attachedElements.Count - 1; i >= 0; i--)
        {
            if (
                !_attachedElements[i].TryGetTarget(out FrameworkElement? existing)
                || ReferenceEquals(existing, child)
            )
            {
                _attachedElements.RemoveAt(i);
            }
        }
    }

    private void CreateResourcesIfNeeded()
    {
        if (_globalPropertySet is not null)
        {
            return;
        }

        _compositor ??= this.GetElementVisual()!.Compositor;
        Background ??= new SolidColorBrush(Colors.Transparent);

        if (_backgroundCanvas is null)
        {
            // 底层画布（ZIndex = -1）：承载悬停背景高亮，自然被不透明封面图遮挡，仅透出在透明文字区
            _backgroundCanvas = new Canvas { IsHitTestVisible = false };
            Canvas.SetZIndex(_backgroundCanvas, -1);
            Children.Add(_backgroundCanvas);
        }

        if (_foregroundCanvas is null)
        {
            // 顶层画布（ZIndex = 1）：承载 1px 邻近发光边框，完整包住封面图与文字区
            _foregroundCanvas = new Canvas { IsHitTestVisible = false };
            Canvas.SetZIndex(_foregroundCanvas, 1);
            Children.Add(_foregroundCanvas);
        }

        _globalPropertySet = _compositor.CreatePropertySet();
        _globalPropertySet.InsertVector2("MousePosition", InitialMousePosition);

        // 与 HoverLight 淡入淡出时长保持一致，观感同步
        _opacityForwardAnimation = _compositor
            .CreateScalarKeyFrameAnimation()
            .SetTarget(nameof(Visual.Opacity))
            .AddKeyFrame(1f, 0.4f)
            .SetDuration(0.15);

        _opacityBackwardAnimation = _compositor
            .CreateScalarKeyFrameAnimation()
            .SetTarget(nameof(Visual.Opacity))
            .AddKeyFrame(1f, 0f)
            .SetDuration(0.3);

        _revealBrushRadiusForwardAnimation = _compositor
            .CreateVector2KeyFrameAnimation()
            .SetTarget(nameof(CompositionRadialGradientBrush.EllipseRadius))
            .AddKeyFrame(1f, RevealBrush.NormalRevealRadius * 3)
            .SetDuration(3.0);

        _revealBrushRadiusBackwardAnimation = _compositor
            .CreateVector2KeyFrameAnimation()
            .SetTarget(nameof(CompositionRadialGradientBrush.EllipseRadius))
            .AddKeyFrame(1f, RevealBrush.NormalRevealRadius);

        _ellipseCenterExpressionAnimation = _globalPropertySet
            .CreateExpressionAnimation(nameof(CompositionRadialGradientBrush.EllipseCenter))
            .SetExpression(EllipseCenterExpression)
            .SetParameter("globalProperty", _globalPropertySet);

        _backgroundContainer = _compositor.CreateContainerVisual().LinkSize(this);
        _backgroundContainer.Clip = _compositor.CreateInsetClip();
        _backgroundCanvas.SetChildVisual(_backgroundContainer);

        _foregroundContainer = _compositor.CreateContainerVisual().LinkSize(this);
        _foregroundContainer.Clip = _compositor.CreateInsetClip();
        _foregroundCanvas.SetChildVisual(_foregroundContainer);

        _onUpdateMousePosition ??= OnUpdateMousePosition;
        _onPanelPointerExited ??= OnPanelPointerExited;

        AddHandler(PointerEnteredEvent, _onUpdateMousePosition, handledEventsToo: true);
        AddHandler(PointerMovedEvent, _onUpdateMousePosition, handledEventsToo: true);
        AddHandler(PointerExitedEvent, _onPanelPointerExited, handledEventsToo: true);
    }

    private void DestroyResources()
    {
        if (_onUpdateMousePosition is not null)
        {
            RemoveHandler(PointerEnteredEvent, _onUpdateMousePosition);
            RemoveHandler(PointerMovedEvent, _onUpdateMousePosition);
        }

        if (_onPanelPointerExited is not null)
        {
            RemoveHandler(PointerExitedEvent, _onPanelPointerExited);
        }

        if (_backgroundCanvas is not null)
        {
            ElementCompositionPreview.SetElementChildVisual(_backgroundCanvas, null);
            Children.Remove(_backgroundCanvas);
            _backgroundCanvas = null;
        }

        if (_foregroundCanvas is not null)
        {
            ElementCompositionPreview.SetElementChildVisual(_foregroundCanvas, null);
            Children.Remove(_foregroundCanvas);
            _foregroundCanvas = null;
        }

        _backgroundContainer?.Dispose();
        _backgroundContainer = null;

        _foregroundContainer?.Dispose();
        _foregroundContainer = null;

        _ellipseCenterExpressionAnimation?.Dispose();
        _ellipseCenterExpressionAnimation = null;

        _revealBrushRadiusForwardAnimation?.Dispose();
        _revealBrushRadiusForwardAnimation = null;

        _revealBrushRadiusBackwardAnimation?.Dispose();
        _revealBrushRadiusBackwardAnimation = null;

        _opacityForwardAnimation?.Dispose();
        _opacityForwardAnimation = null;

        _opacityBackwardAnimation?.Dispose();
        _opacityBackwardAnimation = null;

        _globalPropertySet?.Dispose();
        _globalPropertySet = null;

        if (_sharedAmbLight is not null)
        {
            Lights.Remove(_sharedAmbLight);
            _sharedAmbLight = null;
        }

        if (_sharedHoverLight is not null)
        {
            Lights.Remove(_sharedHoverLight);
            _sharedHoverLight = null;
        }
    }

    private static void OnEnableLightChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is RevealFocusPanel panel)
        {
            panel.RefreshItemLights();
        }
    }

    private static void OnEnableItemLightChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is FrameworkElement child && AttachedItems.TryGetValue(child, out AttachedItem? item))
        {
            item.UpdateLights();
        }
    }

    private void RefreshItemLights()
    {
        for (int i = _attachedElements.Count - 1; i >= 0; i--)
        {
            if (!_attachedElements[i].TryGetTarget(out FrameworkElement? child))
            {
                _attachedElements.RemoveAt(i);
                continue;
            }

            if (AttachedItems.TryGetValue(child, out AttachedItem? item))
            {
                item.UpdateLights();
            }
        }
    }

    private void EnsureSharedLights()
    {
        if (_sharedAmbLight is null)
        {
            _sharedAmbLight = new AmbLight { AutoTargetConnectedElement = false };
            Lights.Add(_sharedAmbLight);
        }

        if (_sharedHoverLight is null)
        {
            _sharedHoverLight = new HoverLight
            {
                AutoTargetConnectedElement = false,
                CoordinateSource = this,
            };
            Lights.Add(_sharedHoverLight);
        }
    }

    private void OnUpdateMousePosition(object sender, PointerRoutedEventArgs args)
    {
        if (!_isEffectsEnabled)
        {
            return;
        }

        Point position = args.GetCurrentPoint(this).Position;
        Vector2 mousePosition = new((float)position.X, (float)position.Y);

        _isPointerInside = true;
        _lastMousePosition = mousePosition;
        _globalPropertySet!.InsertVector2("MousePosition", mousePosition);

        RefreshDirtyItemsAndVisibilities();
    }

    private void OnPanelPointerExited(object sender, PointerRoutedEventArgs args)
    {
        if (!_isEffectsEnabled)
        {
            return;
        }

        _isPointerInside = false;
        _lastMousePosition = InitialMousePosition;
        _globalPropertySet!.InsertVector2("MousePosition", InitialMousePosition);

        foreach (AttachedItem item in _activeItems)
        {
            item.UpdateBorderVisibility(_lastMousePosition, false);
        }
    }

    private void ScheduleBoundsRefresh()
    {
        if (
            !_isEffectsEnabled
            || !_isPointerInside
            || _isBoundsRefreshScheduled
            || _activeItems.Count == 0
        )
        {
            return;
        }

        DispatcherQueue? dispatcherQueue = DispatcherQueue;
        if (dispatcherQueue is null)
        {
            return;
        }

        _isBoundsRefreshScheduled = true;
        bool enqueued = dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Normal, () =>
        {
            _isBoundsRefreshScheduled = false;
            if (!_isPointerInside || !IsLoaded)
            {
                return;
            }

            RefreshDirtyItemsAndVisibilities();
        });

        if (!enqueued)
        {
            _isBoundsRefreshScheduled = false;
        }
    }

    private void RefreshDirtyItemsAndVisibilities()
    {
        foreach (AttachedItem item in _activeItems)
        {
            item.EnsureBoundsUpToDate();
            item.UpdateBorderVisibility(_lastMousePosition, _isPointerInside);
        }
    }

    private sealed class AttachedItem : IDisposable
    {
        private readonly WeakReference<FrameworkElement> _childRef;
        private readonly RevealFocusPanel _panel;
        private readonly RevealBrush _brush;
        private readonly CompositionRoundedRectangleGeometry _borderGeometry;
        private readonly CompositionRoundedRectangleGeometry _overlayGeometry;
        private readonly CompositionSpriteShape _borderShape;
        private readonly CompositionSpriteShape _overlayShape;
        private readonly ShapeVisual _borderVisual;
        private readonly ShapeVisual _overlayVisual;
        private readonly CompositionPropertySet _localProperty;
        private readonly Action? _unregisterCornerRadius;
        private readonly long _visibilityCallbackToken;

        private readonly RoutedEventHandler _onLoaded;
        private readonly RoutedEventHandler _onUnloaded;
        private readonly SizeChangedEventHandler _onSizeChanged;
        private readonly TypedEventHandler<
            FrameworkElement,
            EffectiveViewportChangedEventArgs
        > _onEffectiveViewportChanged;
        private readonly PointerEventHandler _onPointerEntered;
        private readonly PointerEventHandler _onPointerExited;
        private readonly PointerEventHandler _onPointerPressed;
        private readonly PointerEventHandler _onPointerReleased;

        private Vector2 _lastPosition = new(float.NaN, float.NaN);
        private Vector2 _lastSize = new(float.NaN, float.NaN);
        private Vector2 _anchorPosition = new(float.NaN, float.NaN);
        private Vector2 _anchorScrollOffset;
        private Vector2 _lastAppliedScrollOffset;
        private WeakReference<FrameworkElement>? _scrollHostRef;
        private bool _scrollHostResolved;
        private bool _hasScrollAnchor;
        private bool _isChildVisible;
        private bool _isBoundsDirty = true;
        private bool _isAttachedToContainer;
        private bool _isBorderVisible;
        private bool _isOverlayVisible;
        private bool _isPressed;
        private bool _isParked;
        private bool _inParkedList;
        private bool _isDisposed;
        private bool _hasLightsAttached;
        private int _fadeVersion;

        public bool IsParked => _isParked;

        public bool IsOwnedBy(RevealFocusPanel panel) => ReferenceEquals(_panel, panel);

        public void ClearInParkedList() => _inParkedList = false;

        public void RemoveFromOwnerList(FrameworkElement child) =>
            _panel.RemoveAttachedElement(child);

        public void Park()
        {
            if (_isDisposed || _isParked)
            {
                return;
            }

            _isParked = true;
            DetachFromContainer();

            if (_childRef.TryGetTarget(out FrameworkElement? child))
            {
                DetachLights(child);
            }

            if (!_inParkedList)
            {
                _inParkedList = true;
                _panel._parkedItems.Add(new WeakReference<AttachedItem>(this));
            }
        }

        public void Resume()
        {
            if (_isDisposed)
            {
                return;
            }

            _isParked = false;
            UpdateLights();

            if (_childRef.TryGetTarget(out FrameworkElement? child) && child.IsLoaded)
            {
                AttachToContainer();
            }
        }

        public void DisposeAndRemove()
        {
            if (_childRef.TryGetTarget(out FrameworkElement? child))
            {
                _panel.RemoveAttachedElement(child);
                AttachedItems.Remove(child);
            }

            Dispose();
        }

        public AttachedItem(FrameworkElement child, RevealFocusPanel panel)
        {
            _childRef = new WeakReference<FrameworkElement>(child);
            _panel = panel;
            _isChildVisible = child.Visibility == Visibility.Visible;

            Compositor compositor = panel._compositor!;

            _borderGeometry = compositor.CreateRoundedRectangleGeometry();
            _borderGeometry.Offset = new Vector2(HalfStroke, HalfStroke);

            _overlayGeometry = compositor.CreateRoundedRectangleGeometry();

            _unregisterCornerRadius = SyncCornerRadius(child, _borderGeometry, _overlayGeometry);

            _brush = new RevealBrush(compositor);

            _borderShape = compositor.CreateSpriteShape(_borderGeometry);
            _borderShape.StrokeThickness = StrokeThickness;
            _borderShape.StrokeBrush = _brush.Brush;

            _borderVisual = compositor.CreateShapeVisual();
            _borderVisual.Shapes.Add(_borderShape);
            _borderVisual.IsVisible = false;

            _overlayShape = compositor.CreateSpriteShape(_overlayGeometry);
            _overlayShape.FillBrush = _brush.Brush;

            _overlayVisual = compositor.CreateShapeVisual();
            _overlayVisual.Shapes.Add(_overlayShape);
            _overlayVisual.Opacity = 0f;
            _overlayVisual.IsVisible = false;

            _localProperty = compositor.CreatePropertySet();
            _localProperty.InsertVector2("elementPosition", Vector2.Zero);

            _brush.Brush.StartAnimation(
                panel._ellipseCenterExpressionAnimation!.SetParameter(
                    "localProperty",
                    _localProperty
                )
            );

            _onLoaded = OnLoaded;
            _onUnloaded = OnUnloaded;
            _onSizeChanged = OnSizeChanged;
            _onEffectiveViewportChanged = OnEffectiveViewportChanged;
            _onPointerEntered = OnPointerEntered;
            _onPointerExited = OnPointerExited;
            _onPointerPressed = OnPointerPressed;
            _onPointerReleased = OnPointerReleased;

            _visibilityCallbackToken = child.RegisterPropertyChangedCallback(
                VisibilityProperty,
                OnVisibilityChanged
            );

            UpdateLights();

            child.Loaded += _onLoaded;
            child.Unloaded += _onUnloaded;
            child.SizeChanged += _onSizeChanged;
            child.EffectiveViewportChanged += _onEffectiveViewportChanged;
            child.AddHandler(PointerEnteredEvent, _onPointerEntered, handledEventsToo: true);
            child.AddHandler(PointerExitedEvent, _onPointerExited, handledEventsToo: true);
            child.AddHandler(PointerPressedEvent, _onPointerPressed, handledEventsToo: true);
            child.AddHandler(PointerReleasedEvent, _onPointerReleased, handledEventsToo: true);
            child.AddHandler(PointerCanceledEvent, _onPointerReleased, handledEventsToo: true);
            child.AddHandler(PointerCaptureLostEvent, _onPointerReleased, handledEventsToo: true);

            if (child.IsLoaded)
            {
                AttachToContainer();
            }
        }

        public void MarkBoundsDirty()
        {
            _isBoundsDirty = true;
            _hasScrollAnchor = false;
        }

        public void EnsureBoundsUpToDate()
        {
            if (_isDisposed || _isParked)
            {
                return;
            }

            if (!_isBoundsDirty)
            {
                if (
                    _hasScrollAnchor
                    && _childRef.TryGetTarget(out FrameworkElement? child)
                    && GetOrResolveScrollHost(child) is { } host
                    && TryGetScrollState(host, out Vector2 currentOffset, out float zoomFactor)
                )
                {
                    if (MathF.Abs(zoomFactor - 1f) > 0.001f)
                    {
                        _isBoundsDirty = true;
                    }
                    else if (currentOffset != _lastAppliedScrollOffset)
                    {
                        ApplyBounds(
                            _lastSize,
                            _anchorPosition - (currentOffset - _anchorScrollOffset)
                        );
                        _lastAppliedScrollOffset = currentOffset;
                        return;
                    }
                    else
                    {
                        return;
                    }
                }
                else
                {
                    return;
                }
            }

            UpdateBounds();
        }

        private void UpdateBounds()
        {
            if (
                _isDisposed
                || _isParked
                || !_childRef.TryGetTarget(out FrameworkElement? child)
                || !child.IsLoaded
                || !_panel.IsLoaded
            )
            {
                return;
            }

            _isBoundsDirty = false;

            bool isVisible = child.Visibility == Visibility.Visible;
            _isChildVisible = isVisible;
            if (!isVisible)
            {
                SetBorderVisible(false);
                SetOverlayVisible(false);
                return;
            }

            Vector2 size = child.ActualSize;
            Point point = child.TransformToVisual(_panel).TransformPoint(new Point(0, 0));
            Vector2 position = new((float)point.X, (float)point.Y);

            ApplyBounds(size, position);

            if (
                GetOrResolveScrollHost(child) is { } host
                && TryGetScrollState(host, out Vector2 scrollOffset, out float zoomFactor)
                && MathF.Abs(zoomFactor - 1f) <= 0.001f
            )
            {
                _anchorPosition = position;
                _anchorScrollOffset = scrollOffset;
                _lastAppliedScrollOffset = scrollOffset;
                _hasScrollAnchor = true;
            }
            else
            {
                _hasScrollAnchor = false;
            }
        }

        private void ApplyBounds(Vector2 size, Vector2 position)
        {
            if (size != _lastSize)
            {
                _lastSize = size;
                _borderVisual.Size = size;
                _overlayVisual.Size = size;
                _overlayGeometry.Size = size;
                _borderGeometry.Size = new Vector2(
                    Math.Max(0f, size.X - StrokeThickness),
                    Math.Max(0f, size.Y - StrokeThickness)
                );
            }

            if (position != _lastPosition)
            {
                _lastPosition = position;
                Vector3 offset = new(position.X, position.Y, 0f);
                _borderVisual.Offset = offset;
                _overlayVisual.Offset = offset;
                _localProperty.InsertVector2("elementPosition", position);
            }
        }

        private FrameworkElement? GetOrResolveScrollHost(FrameworkElement child)
        {
            if (_scrollHostResolved)
            {
                if (_scrollHostRef is null)
                {
                    return null;
                }

                if (_scrollHostRef.TryGetTarget(out FrameworkElement? cached))
                {
                    return cached;
                }

                _scrollHostRef = null;
                _scrollHostResolved = false;
            }

            _scrollHostResolved = true;
            FrameworkElement? found = null;
            DependencyObject? current = VisualTreeHelper.GetParent(child);
            while (current is not null && !ReferenceEquals(current, _panel))
            {
                if (current is ScrollViewer or ScrollView)
                {
                    if (found is not null)
                    {
                        _scrollHostRef = null;
                        return null;
                    }

                    found = (FrameworkElement)current;
                }

                current = VisualTreeHelper.GetParent(current);
            }

            if (current is null)
            {
                _scrollHostResolved = false;
                return null;
            }

            _scrollHostRef = found is not null ? new WeakReference<FrameworkElement>(found) : null;
            return found;
        }

        private static bool TryGetScrollState(
            FrameworkElement host,
            out Vector2 offset,
            out float zoomFactor
        )
        {
            if (host is ScrollViewer sv)
            {
                offset = new Vector2((float)sv.HorizontalOffset, (float)sv.VerticalOffset);
                zoomFactor = sv.ZoomFactor;
                return true;
            }

            if (host is ScrollView scrollView)
            {
                offset = new Vector2(
                    (float)scrollView.HorizontalOffset,
                    (float)scrollView.VerticalOffset
                );
                zoomFactor = scrollView.ZoomFactor;
                return true;
            }

            offset = Vector2.Zero;
            zoomFactor = 1f;
            return false;
        }

        public void UpdateBorderVisibility(Vector2 mousePosition, bool isPointerInside)
        {
            if (
                _isDisposed
                || _isParked
                || !_isAttachedToContainer
                || !isPointerInside
                || !_isChildVisible
                || float.IsNaN(_lastPosition.X)
                || _lastSize.X <= 0f
                || _lastSize.Y <= 0f
            )
            {
                SetBorderVisible(false);
                return;
            }

            float dx = Math.Max(
                0f,
                Math.Max(
                    _lastPosition.X - mousePosition.X,
                    mousePosition.X - (_lastPosition.X + _lastSize.X)
                )
            );
            float dy = Math.Max(
                0f,
                Math.Max(
                    _lastPosition.Y - mousePosition.Y,
                    mousePosition.Y - (_lastPosition.Y + _lastSize.Y)
                )
            );

            float cullRadiusSquared = _isPressed
                ? PressedCullRadiusSquared
                : NormalCullRadiusSquared;

            SetBorderVisible((dx * dx) + (dy * dy) <= cullRadiusSquared);
        }

        private void SetBorderVisible(bool visible)
        {
            if (_isBorderVisible == visible)
            {
                return;
            }

            _isBorderVisible = visible;
            _borderVisual.IsVisible = visible;
        }

        private void SetOverlayVisible(bool visible)
        {
            if (_isOverlayVisible == visible)
            {
                return;
            }

            _isOverlayVisible = visible;
            _overlayVisual.IsVisible = visible;
            if (!visible)
            {
                _overlayVisual.Opacity = 0f;
            }
        }

        private void AttachToContainer()
        {
            if (
                _isDisposed
                || _isParked
                || _isAttachedToContainer
                || _panel._backgroundContainer is null
                || _panel._foregroundContainer is null
            )
            {
                return;
            }

            _panel._backgroundContainer.Children.InsertAtTop(_overlayVisual);
            _panel._foregroundContainer.Children.InsertAtTop(_borderVisual);
            _isAttachedToContainer = true;
            _isBoundsDirty = true;
            _hasScrollAnchor = false;
            _panel._activeItems.Add(this);

            if (_panel._isPointerInside)
            {
                EnsureBoundsUpToDate();
                UpdateBorderVisibility(_panel._lastMousePosition, true);
            }
        }

        private void DetachFromContainer()
        {
            if (!_isAttachedToContainer)
            {
                return;
            }

            _panel._activeItems.Remove(this);
            _panel._backgroundContainer?.Children.Remove(_overlayVisual);
            _panel._foregroundContainer?.Children.Remove(_borderVisual);

            _fadeVersion++;
            _isPressed = false;
            _isBoundsDirty = true;
            _hasScrollAnchor = false;
            _scrollHostResolved = false;
            _scrollHostRef = null;
            _lastPosition = new Vector2(float.NaN, float.NaN);
            _lastSize = new Vector2(float.NaN, float.NaN);
            _anchorPosition = new Vector2(float.NaN, float.NaN);
            SetBorderVisible(false);
            SetOverlayVisible(false);
            _isAttachedToContainer = false;
        }

        private void OnLoaded(object sender, RoutedEventArgs args)
        {
            if (_isDisposed || _isParked)
            {
                return;
            }

            AttachToContainer();
        }

        private void OnUnloaded(object sender, RoutedEventArgs args)
        {
            DetachFromContainer();
        }

        private void OnSizeChanged(object sender, SizeChangedEventArgs args)
        {
            if (_isDisposed || _isParked)
            {
                return;
            }

            _isBoundsDirty = true;
            _hasScrollAnchor = false;
            _panel.ScheduleBoundsRefresh();
        }

        private void OnEffectiveViewportChanged(
            FrameworkElement sender,
            EffectiveViewportChangedEventArgs args
        )
        {
            if (_isDisposed || _isParked || !_isAttachedToContainer)
            {
                return;
            }

            if (!_panel._isPointerInside)
            {
                _isBoundsDirty = true;
                _hasScrollAnchor = false;
                return;
            }

            if (_isBoundsDirty)
            {
                _panel.ScheduleBoundsRefresh();
                return;
            }

            FrameworkElement? host = GetOrResolveScrollHost(sender);
            if (host is null)
            {
                // 滚动容器在 RevealFocusPanel 外侧（如 GalleryWindow），滚动不影响相对坐标
                return;
            }

            if (
                _hasScrollAnchor
                && TryGetScrollState(host, out Vector2 currentOffset, out float zoomFactor)
                && MathF.Abs(zoomFactor - 1f) <= 0.001f
            )
            {
                if (currentOffset != _lastAppliedScrollOffset)
                {
                    // 纯滚动位移：由偏移差值补偿坐标，避免逐项 TransformToVisual
                    _panel.ScheduleBoundsRefresh();
                    return;
                }
            }

            _isBoundsDirty = true;
            _hasScrollAnchor = false;
            _panel.ScheduleBoundsRefresh();
        }

        private void OnVisibilityChanged(DependencyObject sender, DependencyProperty property)
        {
            if (_isDisposed || _isParked || sender is not FrameworkElement child)
            {
                return;
            }

            bool isVisible = child.Visibility == Visibility.Visible;
            _isChildVisible = isVisible;
            if (!isVisible)
            {
                SetBorderVisible(false);
                SetOverlayVisible(false);
            }
            else
            {
                _isBoundsDirty = true;
                _hasScrollAnchor = false;
                _panel.ScheduleBoundsRefresh();
            }
        }

        private void OnPointerEntered(object sender, PointerRoutedEventArgs args)
        {
            if (
                _isDisposed
                || _isParked
                || sender is not FrameworkElement { Visibility: Visibility.Visible }
            )
            {
                return;
            }

            _fadeVersion++;
            EnsureBoundsUpToDate();
            SetOverlayVisible(true);
            _overlayVisual.StartAnimation(_panel._opacityForwardAnimation!);
        }

        private void OnPointerExited(object sender, PointerRoutedEventArgs args)
        {
            if (_isDisposed || _isParked || !_isOverlayVisible)
            {
                return;
            }

            int currentVersion = ++_fadeVersion;
            CompositionScopedBatch batch = _panel._compositor!.CreateScopedBatch(
                CompositionBatchTypes.Animation
            );
            _overlayVisual.StartAnimation(_panel._opacityBackwardAnimation!);
            batch.End();

            batch.Completed += (_, _) =>
            {
                if (!_isDisposed && _fadeVersion == currentVersion)
                {
                    SetOverlayVisible(false);
                }

                batch.Dispose();
            };
        }

        private void OnPointerPressed(object sender, PointerRoutedEventArgs args)
        {
            if (_isDisposed || _isParked)
            {
                return;
            }

            _isPressed = true;
            _brush.Brush.StartAnimation(_panel._revealBrushRadiusForwardAnimation!);
            UpdateBorderVisibility(_panel._lastMousePosition, _panel._isPointerInside);
        }

        private void OnPointerReleased(object sender, PointerRoutedEventArgs args)
        {
            if (_isDisposed || _isParked || !_isPressed)
            {
                return;
            }

            _isPressed = false;
            _brush.Brush.StartAnimation(_panel._revealBrushRadiusBackwardAnimation!);
        }

        public void UpdateLights()
        {
            if (_isDisposed || _isParked || !_childRef.TryGetTarget(out FrameworkElement? child))
            {
                return;
            }

            bool shouldAttachLight =
                _panel._isEffectsEnabled && (GetEnableItemLight(child) ?? _panel.EnableLight);

            if (shouldAttachLight)
            {
                if (_hasLightsAttached)
                {
                    return;
                }

                _panel.EnsureSharedLights();
                _panel._sharedAmbLight!.AttachTarget(child);
                _panel._sharedHoverLight!.AttachTarget(child);
                _hasLightsAttached = true;
            }
            else if (_hasLightsAttached)
            {
                DetachLights(child);
            }
        }

        private void DetachLights(FrameworkElement child)
        {
            if (!_hasLightsAttached)
            {
                return;
            }

            _panel._sharedAmbLight?.DetachTarget(child);
            _panel._sharedHoverLight?.DetachTarget(child);

            _hasLightsAttached = false;
        }

        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;

            if (_childRef.TryGetTarget(out FrameworkElement? child))
            {
                DetachLights(child);
                child.UnregisterPropertyChangedCallback(
                    VisibilityProperty,
                    _visibilityCallbackToken
                );
                child.Loaded -= _onLoaded;
                child.Unloaded -= _onUnloaded;
                child.SizeChanged -= _onSizeChanged;
                child.EffectiveViewportChanged -= _onEffectiveViewportChanged;
                child.RemoveHandler(PointerEnteredEvent, _onPointerEntered);
                child.RemoveHandler(PointerExitedEvent, _onPointerExited);
                child.RemoveHandler(PointerPressedEvent, _onPointerPressed);
                child.RemoveHandler(PointerReleasedEvent, _onPointerReleased);
                child.RemoveHandler(PointerCanceledEvent, _onPointerReleased);
                child.RemoveHandler(PointerCaptureLostEvent, _onPointerReleased);
            }

            _unregisterCornerRadius?.Invoke();
            DetachFromContainer();

            _overlayVisual.Dispose();
            _borderVisual.Dispose();
            _overlayShape.Dispose();
            _borderShape.Dispose();
            _overlayGeometry.Dispose();
            _borderGeometry.Dispose();
            _localProperty.Dispose();
            _brush.Brush.Dispose();
        }
    }
}
