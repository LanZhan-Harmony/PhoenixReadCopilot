using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;

namespace PhoenixReadCopilot.Controls.Components;

/// <summary>
/// 应用标题栏模板设置.
/// </summary>
public sealed partial class AppTitleBarTemplateSettings : DependencyObject
{
    /// <summary>
    /// 图标元素.
    /// </summary>
    public IconElement? IconElement
    {
        get => (IconElement?)GetValue(IconElementProperty);
        set => SetValue(IconElementProperty, value);
    }

    public static readonly DependencyProperty IconElementProperty = DependencyProperty.Register(
        nameof(IconElement),
        typeof(IconElement),
        typeof(AppTitleBarTemplateSettings),
        new PropertyMetadata(null)
    );
}

/// <summary>
/// 自定义应用标题栏控件，自行管理 DPI 留白与非客户区穿透区域.
/// </summary>
[ContentProperty(Name = nameof(Content))]
public sealed partial class AppTitleBar : Control
{
    private const string LeftPaddingColumnName = "LeftPaddingColumn";
    private const string RightPaddingColumnName = "RightPaddingColumn";
    private const string BackButtonPartName = "PART_BackButton";
    private const string LeftHeaderPresenterPartName = "PART_LeftHeaderPresenter";
    private const string ContentPresenterPartName = "PART_ContentPresenter";
    private const string RightHeaderPresenterPartName = "PART_RightHeaderPresenter";

    private const string BackButtonVisibleState = "BackButtonVisible";
    private const string BackButtonCollapsedState = "BackButtonCollapsed";
    private const string BackButtonDeactivatedState = "BackButtonDeactivated";
    private const string IconVisibleState = "IconVisible";
    private const string IconCollapsedState = "IconCollapsed";
    private const string IconDeactivatedState = "IconDeactivated";
    private const string TitleTextVisibleState = "TitleTextVisible";
    private const string TitleTextCollapsedState = "TitleTextCollapsed";
    private const string TitleTextDeactivatedState = "TitleTextDeactivated";
    private const string SubtitleTextVisibleState = "SubtitleTextVisible";
    private const string SubtitleTextCollapsedState = "SubtitleTextCollapsed";
    private const string SubtitleTextDeactivatedState = "SubtitleTextDeactivated";
    private const string LeftHeaderVisibleState = "LeftHeaderVisible";
    private const string LeftHeaderCollapsedState = "LeftHeaderCollapsed";
    private const string LeftHeaderDeactivatedState = "LeftHeaderDeactivated";
    private const string ContentVisibleState = "ContentVisible";
    private const string ContentCollapsedState = "ContentCollapsed";
    private const string ContentDeactivatedState = "ContentDeactivated";
    private const string RightHeaderVisibleState = "RightHeaderVisible";
    private const string RightHeaderCollapsedState = "RightHeaderCollapsed";
    private const string RightHeaderDeactivatedState = "RightHeaderDeactivated";

    private ColumnDefinition? _leftPaddingColumn;
    private ColumnDefinition? _rightPaddingColumn;
    private Button? _backButton;
    private FrameworkElement? _leftHeaderPresenter;
    private FrameworkElement? _contentPresenter;
    private FrameworkElement? _rightHeaderPresenter;
    private XamlRoot? _xamlRoot;
    private AppWindow? _appWindow;
    private InputActivationListener? _inputActivationListener;
    private long _visibilityCallbackToken;
    private bool _isUpdateScheduled;
    private bool _isDeactivated;

    /// <summary>
    /// 点击返回按钮时触发.
    /// </summary>
    public event TypedEventHandler<AppTitleBar, object>? BackRequested;

    /// <summary>
    /// 标题文本.
    /// </summary>
    public string? Title
    {
        get => (string?)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title),
        typeof(string),
        typeof(AppTitleBar),
        new PropertyMetadata(null, static (d, _) => ((AppTitleBar)d).UpdateTitleState())
    );

    /// <summary>
    /// 副标题文本.
    /// </summary>
    public string? Subtitle
    {
        get => (string?)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public static readonly DependencyProperty SubtitleProperty = DependencyProperty.Register(
        nameof(Subtitle),
        typeof(string),
        typeof(AppTitleBar),
        new PropertyMetadata(null, static (d, _) => ((AppTitleBar)d).UpdateSubtitleState())
    );

    /// <summary>
    /// 图标源.
    /// </summary>
    public IconSource? IconSource
    {
        get => (IconSource?)GetValue(IconSourceProperty);
        set => SetValue(IconSourceProperty, value);
    }

    public static readonly DependencyProperty IconSourceProperty = DependencyProperty.Register(
        nameof(IconSource),
        typeof(IconSource),
        typeof(AppTitleBar),
        new PropertyMetadata(null, static (d, _) => ((AppTitleBar)d).UpdateIcon())
    );

    /// <summary>
    /// 标题右侧的附加内容.
    /// </summary>
    public object? LeftHeader
    {
        get => GetValue(LeftHeaderProperty);
        set => SetValue(LeftHeaderProperty, value);
    }

    public static readonly DependencyProperty LeftHeaderProperty = DependencyProperty.Register(
        nameof(LeftHeader),
        typeof(object),
        typeof(AppTitleBar),
        new PropertyMetadata(null, static (d, _) =>
        {
            AppTitleBar bar = (AppTitleBar)d;
            bar.UpdateLeftHeaderState();
            bar.ScheduleRefresh();
        })
    );

    /// <summary>
    /// 中间主内容.
    /// </summary>
    public object? Content
    {
        get => GetValue(ContentProperty);
        set => SetValue(ContentProperty, value);
    }

    public static readonly DependencyProperty ContentProperty = DependencyProperty.Register(
        nameof(Content),
        typeof(object),
        typeof(AppTitleBar),
        new PropertyMetadata(null, static (d, _) =>
        {
            AppTitleBar bar = (AppTitleBar)d;
            bar.UpdateContentState();
            bar.ScheduleRefresh();
        })
    );

    /// <summary>
    /// 右侧附加内容.
    /// </summary>
    public object? RightHeader
    {
        get => GetValue(RightHeaderProperty);
        set => SetValue(RightHeaderProperty, value);
    }

    public static readonly DependencyProperty RightHeaderProperty = DependencyProperty.Register(
        nameof(RightHeader),
        typeof(object),
        typeof(AppTitleBar),
        new PropertyMetadata(null, static (d, _) =>
        {
            AppTitleBar bar = (AppTitleBar)d;
            bar.UpdateRightHeaderState();
            bar.ScheduleRefresh();
        })
    );

    /// <summary>
    /// 是否显示返回按钮.
    /// </summary>
    public bool IsBackButtonVisible
    {
        get => (bool)GetValue(IsBackButtonVisibleProperty);
        set => SetValue(IsBackButtonVisibleProperty, value);
    }

    public static readonly DependencyProperty IsBackButtonVisibleProperty =
        DependencyProperty.Register(
            nameof(IsBackButtonVisible),
            typeof(bool),
            typeof(AppTitleBar),
            new PropertyMetadata(false, static (d, _) =>
            {
                AppTitleBar bar = (AppTitleBar)d;
                bar.UpdateBackButtonState();
                bar.ScheduleRefresh();
            })
        );

    /// <summary>
    /// 返回按钮是否可用.
    /// </summary>
    public bool IsBackButtonEnabled
    {
        get => (bool)GetValue(IsBackButtonEnabledProperty);
        set => SetValue(IsBackButtonEnabledProperty, value);
    }

    public static readonly DependencyProperty IsBackButtonEnabledProperty =
        DependencyProperty.Register(
            nameof(IsBackButtonEnabled),
            typeof(bool),
            typeof(AppTitleBar),
            new PropertyMetadata(true, static (d, _) =>
            {
                AppTitleBar bar = (AppTitleBar)d;
                bar.UpdateBackButtonState();
                bar.ScheduleRefresh();
            })
        );

    /// <summary>
    /// 模板设置.
    /// </summary>
    public AppTitleBarTemplateSettings TemplateSettings
    {
        get => (AppTitleBarTemplateSettings)GetValue(TemplateSettingsProperty);
        set => SetValue(TemplateSettingsProperty, value);
    }

    public static readonly DependencyProperty TemplateSettingsProperty =
        DependencyProperty.Register(
            nameof(TemplateSettings),
            typeof(AppTitleBarTemplateSettings),
            typeof(AppTitleBar),
            new PropertyMetadata(null)
        );

    public AppTitleBar()
    {
        DefaultStyleKey = typeof(AppTitleBar);
        TemplateSettings = new AppTitleBarTemplateSettings();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <inheritdoc/>
    protected override void OnApplyTemplate()
    {
        UnhookTemplateParts();
        base.OnApplyTemplate();

        _leftPaddingColumn = GetTemplateChild(LeftPaddingColumnName) as ColumnDefinition;
        _rightPaddingColumn = GetTemplateChild(RightPaddingColumnName) as ColumnDefinition;
        _backButton = GetTemplateChild(BackButtonPartName) as Button;
        _leftHeaderPresenter = GetTemplateChild(LeftHeaderPresenterPartName) as FrameworkElement;
        _contentPresenter = GetTemplateChild(ContentPresenterPartName) as FrameworkElement;
        _rightHeaderPresenter = GetTemplateChild(RightHeaderPresenterPartName) as FrameworkElement;

        if (_backButton is not null)
        {
            _backButton.Click += OnBackButtonClick;
            _backButton.SizeChanged += OnInteractiveElementSizeChanged;
        }

        _leftHeaderPresenter?.SizeChanged += OnInteractiveElementSizeChanged;
        _contentPresenter?.SizeChanged += OnInteractiveElementSizeChanged;
        _rightHeaderPresenter?.SizeChanged += OnInteractiveElementSizeChanged;

        UpdateIcon();
        UpdateBackButtonState();
        UpdateTitleState();
        UpdateSubtitleState();
        UpdateLeftHeaderState();
        UpdateContentState();
        UpdateRightHeaderState();
        UpdatePadding();
        ScheduleRefresh();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        SizeChanged += OnTitleBarSizeChanged;
        _visibilityCallbackToken = RegisterPropertyChangedCallback(
            VisibilityProperty,
            OnVisibilityChanged
        );
        HookWindowEvents();
        UpdatePadding();
        ScheduleRefresh();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        SizeChanged -= OnTitleBarSizeChanged;
        if (_visibilityCallbackToken != 0)
        {
            UnregisterPropertyChangedCallback(VisibilityProperty, _visibilityCallbackToken);
            _visibilityCallbackToken = 0;
        }

        UnhookWindowEvents();
        UnhookTemplateParts();
    }

    private void UnhookTemplateParts()
    {
        if (_backButton is not null)
        {
            _backButton.Click -= OnBackButtonClick;
            _backButton.SizeChanged -= OnInteractiveElementSizeChanged;
            _backButton = null;
        }

        _leftHeaderPresenter?.SizeChanged -= OnInteractiveElementSizeChanged;
        _leftHeaderPresenter = null;
        _contentPresenter?.SizeChanged -= OnInteractiveElementSizeChanged;
        _contentPresenter = null;
        _rightHeaderPresenter?.SizeChanged -= OnInteractiveElementSizeChanged;
        _rightHeaderPresenter = null;
    }

    private void HookWindowEvents()
    {
        XamlRoot? xamlRoot = XamlRoot;
        if (!ReferenceEquals(_xamlRoot, xamlRoot))
        {
            _xamlRoot?.Changed -= OnXamlRootChanged;

            _xamlRoot = xamlRoot;
            _xamlRoot?.Changed += OnXamlRootChanged;
        }

        if (xamlRoot?.ContentIslandEnvironment is { } env)
        {
            AppWindow? appWindow = AppWindow.GetFromWindowId(env.AppWindowId);
            if (!ReferenceEquals(_appWindow, appWindow))
            {
                _appWindow?.Changed -= OnAppWindowChanged;

                _appWindow = appWindow;
                _appWindow?.Changed += OnAppWindowChanged;
            }

            if (_inputActivationListener is null)
            {
                _inputActivationListener = InputActivationListener.GetForWindowId(env.AppWindowId);
                _inputActivationListener.InputActivationChanged += OnInputActivationChanged;
                _isDeactivated = _inputActivationListener.State == InputActivationState.Deactivated;
                UpdateAllVisualStates();
            }
        }
    }

    private void UnhookWindowEvents()
    {
        _xamlRoot?.Changed -= OnXamlRootChanged;
        _xamlRoot = null;
        _appWindow?.Changed -= OnAppWindowChanged;
        _appWindow = null;
        _inputActivationListener?.InputActivationChanged -= OnInputActivationChanged;
        _inputActivationListener = null;
    }

    private void OnTitleBarSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdatePadding();
        ScheduleRefresh();
    }

    private void OnInteractiveElementSizeChanged(object sender, SizeChangedEventArgs e) =>
        ScheduleRefresh();

    private void OnVisibilityChanged(DependencyObject sender, DependencyProperty dp)
    {
        if (Visibility == Visibility.Visible)
        {
            UpdatePadding();
            ScheduleRefresh();
        }
    }

    private void OnXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs args)
    {
        UpdatePadding();
        ScheduleRefresh();
    }

    private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        UpdatePadding();
        ScheduleRefresh();
    }

    private void OnInputActivationChanged(
        InputActivationListener sender,
        InputActivationListenerActivationChangedEventArgs args
    )
    {
        _isDeactivated = sender.State == InputActivationState.Deactivated;
        UpdateAllVisualStates();
    }

    private void OnBackButtonClick(object sender, RoutedEventArgs e) =>
        BackRequested?.Invoke(this, EventArgs.Empty);

    private void ScheduleRefresh()
    {
        if (_isUpdateScheduled || !IsLoaded || DispatcherQueue is null)
        {
            return;
        }

        _isUpdateScheduled = true;
        if (
            !DispatcherQueue.TryEnqueue(() =>
            {
                _isUpdateScheduled = false;
                if (!IsLoaded)
                {
                    return;
                }

                UpdatePadding();
                UpdateDragRegion();
            })
        )
        {
            _isUpdateScheduled = false;
        }
    }

    /// <summary>
    /// 根据系统标题栏 insets 和当前缩放比更新左右留白列宽度.
    /// </summary>
    private void UpdatePadding()
    {
        if (
            _xamlRoot is not { } xamlRoot
            || _appWindow is not { } appWindow
            || appWindow.Presenter
                is OverlappedPresenter { State: OverlappedPresenterState.Minimized }
        )
        {
            return;
        }

        double scale = xamlRoot.RasterizationScale;
        if (!double.IsFinite(scale) || scale <= 0)
        {
            return;
        }

        int leftInset = appWindow.TitleBar.LeftInset;
        if (leftInset >= 0 && _leftPaddingColumn is not null)
        {
            double targetLeft = leftInset / scale;
            if (
                double.IsFinite(targetLeft)
                && (
                    _leftPaddingColumn.Width.GridUnitType != GridUnitType.Pixel
                    || Math.Abs(_leftPaddingColumn.Width.Value - targetLeft) > 0.1
                )
            )
            {
                _leftPaddingColumn.Width = new GridLength(targetLeft, GridUnitType.Pixel);
            }
        }

        int rightInset = appWindow.TitleBar.RightInset;
        if (rightInset >= 0 && _rightPaddingColumn is not null)
        {
            double targetRight = rightInset / scale;
            if (
                double.IsFinite(targetRight)
                && (
                    _rightPaddingColumn.Width.GridUnitType != GridUnitType.Pixel
                    || Math.Abs(_rightPaddingColumn.Width.Value - targetRight) > 0.1
                )
            )
            {
                _rightPaddingColumn.Width = new GridLength(targetRight, GridUnitType.Pixel);
            }
        }
    }

    /// <summary>
    /// 统一更新标题栏内所有可见可交互元素的非客户区穿透矩形.
    /// </summary>
    private void UpdateDragRegion()
    {
        if (
            Visibility != Visibility.Visible
            || _xamlRoot is not { ContentIslandEnvironment: { } env } xamlRoot
            || _appWindow is null
            || _appWindow.Presenter
                is OverlappedPresenter { State: OverlappedPresenterState.Minimized }
        )
        {
            return;
        }

        double scale = xamlRoot.RasterizationScale;
        if (!double.IsFinite(scale) || scale <= 0)
        {
            return;
        }

        List<RectInt32> passthroughRects = [with(4)];

        if (IsBackButtonVisible && IsBackButtonEnabled)
        {
            TryAddPassthroughRect(passthroughRects, _backButton, scale);
        }

        TryAddPassthroughRect(
            passthroughRects,
            LeftHeader as FrameworkElement ?? _leftHeaderPresenter,
            scale
        );
        TryAddPassthroughRect(
            passthroughRects,
            Content as FrameworkElement ?? _contentPresenter,
            scale
        );
        TryAddPassthroughRect(
            passthroughRects,
            RightHeader as FrameworkElement ?? _rightHeaderPresenter,
            scale
        );

        InputNonClientPointerSource nonClientInput = InputNonClientPointerSource.GetForWindowId(
            env.AppWindowId
        );
        if (passthroughRects.Count > 0)
        {
            nonClientInput.SetRegionRects(NonClientRegionKind.Passthrough, [.. passthroughRects]);
        }
        else
        {
            nonClientInput.ClearRegionRects(NonClientRegionKind.Passthrough);
        }
    }

    private static void TryAddPassthroughRect(
        List<RectInt32> rects,
        FrameworkElement? element,
        double scale
    )
    {
        if (
            element is null
            || element.Visibility != Visibility.Visible
            || element.ActualWidth <= 0
            || element.ActualHeight <= 0
            || element.XamlRoot is null
        )
        {
            return;
        }

        try
        {
            GeneralTransform transform = element.TransformToVisual(null);
            Rect bounds = transform.TransformBounds(
                new Rect(0, 0, element.ActualWidth, element.ActualHeight)
            );
            int x = (int)Math.Floor(bounds.X * scale);
            int y = (int)Math.Floor(bounds.Y * scale);
            int width = (int)Math.Ceiling(bounds.Width * scale);
            int height = (int)Math.Ceiling(bounds.Height * scale);
            if (width > 0 && height > 0)
            {
                rects.Add(new RectInt32(x, y, width, height));
            }
        }
        catch (ArgumentException)
        {
            // 元素尚未挂载到同一视觉树时忽略本次计算，后续布局变化会重新触发。
        }
    }

    private void UpdateAllVisualStates()
    {
        UpdateBackButtonState();
        UpdateIconState();
        UpdateTitleState();
        UpdateSubtitleState();
        UpdateLeftHeaderState();
        UpdateContentState();
        UpdateRightHeaderState();
    }

    private void UpdateIcon()
    {
        TemplateSettings.IconElement = IconSource?.CreateIconElement();
        UpdateIconState();
    }

    private void UpdateIconState()
    {
        string state =
            IconSource is null ? IconCollapsedState
            : _isDeactivated ? IconDeactivatedState
            : IconVisibleState;
        VisualStateManager.GoToState(this, state, false);
    }

    private void UpdateBackButtonState()
    {
        string state =
            !IsBackButtonVisible ? BackButtonCollapsedState
            : _isDeactivated ? BackButtonDeactivatedState
            : BackButtonVisibleState;
        VisualStateManager.GoToState(this, state, false);
    }

    private void UpdateTitleState()
    {
        string state =
            string.IsNullOrEmpty(Title) ? TitleTextCollapsedState
            : _isDeactivated ? TitleTextDeactivatedState
            : TitleTextVisibleState;
        VisualStateManager.GoToState(this, state, false);
    }

    private void UpdateSubtitleState()
    {
        string state =
            string.IsNullOrEmpty(Subtitle) ? SubtitleTextCollapsedState
            : _isDeactivated ? SubtitleTextDeactivatedState
            : SubtitleTextVisibleState;
        VisualStateManager.GoToState(this, state, false);
    }

    private void UpdateLeftHeaderState()
    {
        string state =
            LeftHeader is null ? LeftHeaderCollapsedState
            : _isDeactivated ? LeftHeaderDeactivatedState
            : LeftHeaderVisibleState;
        VisualStateManager.GoToState(this, state, false);
    }

    private void UpdateContentState()
    {
        string state =
            Content is null ? ContentCollapsedState
            : _isDeactivated ? ContentDeactivatedState
            : ContentVisibleState;
        VisualStateManager.GoToState(this, state, false);
    }

    private void UpdateRightHeaderState()
    {
        string state =
            RightHeader is null ? RightHeaderCollapsedState
            : _isDeactivated ? RightHeaderDeactivatedState
            : RightHeaderVisibleState;
        VisualStateManager.GoToState(this, state, false);
    }
}
