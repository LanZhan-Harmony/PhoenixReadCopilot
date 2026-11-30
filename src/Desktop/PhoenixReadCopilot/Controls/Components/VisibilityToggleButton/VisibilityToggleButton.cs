using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using FluentSymbolIcon = FluentIcons.WinUI.SymbolIcon;
using Symbol = FluentIcons.Common.Symbol;

namespace PhoenixReadCopilot.Controls.Components;

/// <summary>
/// 可见性切换按钮.
/// </summary>
[TemplatePart(Name = BackgroundGridPartName, Type = typeof(Grid))]
[TemplatePart(Name = ButtonPartName, Type = typeof(Button))]
[TemplatePart(Name = IconPartName, Type = typeof(FluentSymbolIcon))]
internal sealed partial class VisibilityToggleButton : Control
{
    private const string BackgroundGridPartName = "PART_BackgroundGrid";
    private const string ButtonPartName = "PART_Button";
    private const string IconPartName = "PART_Icon";

    private Grid? _backgroundGrid;
    private Button? _btn;
    private FluentSymbolIcon? _icon;

    /// <summary>
    /// 获取或设置方向.
    /// </summary>
    public VisibilityToggleButtonDirection Direction
    {
        get => (VisibilityToggleButtonDirection)GetValue(DirectionProperty);
        set => SetValue(DirectionProperty, value);
    }

    public static readonly DependencyProperty DirectionProperty = DependencyProperty.Register(
        nameof(Direction),
        typeof(VisibilityToggleButtonDirection),
        typeof(VisibilityToggleButton),
        new PropertyMetadata(VisibilityToggleButtonDirection.LeftToRightVisible, OnStateChanged)
    );

    /// <summary>
    /// 是否已经隐藏指定目标.
    /// </summary>
    public bool IsHide
    {
        get => (bool)GetValue(IsHideProperty);
        set => SetValue(IsHideProperty, value);
    }

    public static readonly DependencyProperty IsHideProperty = DependencyProperty.Register(
        nameof(IsHide),
        typeof(bool),
        typeof(VisibilityToggleButton),
        new PropertyMetadata(false, OnStateChanged)
    );

    /// <summary>
    /// 在折叠时不隐藏按钮.
    /// </summary>
    public bool AlwaysShowWhenCollapsed
    {
        get => (bool)GetValue(AlwaysShowWhenCollapsedProperty);
        set => SetValue(AlwaysShowWhenCollapsedProperty, value);
    }

    public static readonly DependencyProperty AlwaysShowWhenCollapsedProperty =
        DependencyProperty.Register(
            nameof(AlwaysShowWhenCollapsed),
            typeof(bool),
            typeof(VisibilityToggleButton),
            new PropertyMetadata(false)
        );

    /// <summary>
    /// 处于显示状态时的提示.
    /// </summary>
    public string ShowTip
    {
        get => (string)GetValue(ShowTipProperty);
        set => SetValue(ShowTipProperty, value);
    }

    public static readonly DependencyProperty ShowTipProperty = DependencyProperty.Register(
        nameof(ShowTip),
        typeof(string),
        typeof(VisibilityToggleButton),
        new PropertyMetadata(string.Empty, OnStateChanged)
    );

    /// <summary>
    /// 处于隐藏状态时的提示.
    /// </summary>
    public string HideTip
    {
        get => (string)GetValue(HideTipProperty);
        set => SetValue(HideTipProperty, value);
    }

    public static readonly DependencyProperty HideTipProperty = DependencyProperty.Register(
        nameof(HideTip),
        typeof(string),
        typeof(VisibilityToggleButton),
        new PropertyMetadata(string.Empty, OnStateChanged)
    );

    /// <summary>
    /// 点击事件.
    /// </summary>
    public event EventHandler? Click;

    public VisibilityToggleButton()
    {
        DefaultStyleKey = typeof(VisibilityToggleButton);
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _btn?.Click -= OnBtnClick;

        _backgroundGrid = GetTemplateChild(BackgroundGridPartName) as Grid;
        _btn = GetTemplateChild(ButtonPartName) as Button;
        _icon = GetTemplateChild(IconPartName) as FluentSymbolIcon;

        _btn?.Click += OnBtnClick;

        CheckButtonStates();
    }

    /// <inheritdoc/>
    protected override void OnPointerEntered(PointerRoutedEventArgs e) => ShowButton();

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerRoutedEventArgs e) => ShowButton();

    /// <inheritdoc/>
    protected override void OnPointerExited(PointerRoutedEventArgs e) => HideButton();

    /// <inheritdoc/>
    protected override void OnPointerCanceled(PointerRoutedEventArgs e) => HideButton();

    private static void OnStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is VisibilityToggleButton instance)
        {
            instance.CheckButtonStates();
        }
    }

    private void CheckButtonStates()
    {
        _icon?.Symbol = IsHide
            ? Direction == VisibilityToggleButtonDirection.LeftToRightVisible
                ? Symbol.ChevronRight
                : Symbol.ChevronLeft
            : Direction == VisibilityToggleButtonDirection.LeftToRightVisible
                ? Symbol.ChevronLeft
                : Symbol.ChevronRight;

        if (_btn is not null)
        {
            string tip = IsHide ? HideTip : ShowTip;
            ToolTipService.SetToolTip(_btn, tip);
            AutomationProperties.SetName(_btn, tip);
        }

        if (VisualTreeHelper.GetParent(this) is FrameworkElement container)
        {
            container.Margin = IsHide
                ? Direction == VisibilityToggleButtonDirection.LeftToRightVisible
                    ? new Thickness(-4, 0, 0, 0)
                    : new Thickness(0, 0, -4, 0)
                : new Thickness(0);

            HideButton();
        }
    }

    private void OnBtnClick(object sender, RoutedEventArgs e)
    {
        IsHide = !IsHide;
        Click?.Invoke(this, EventArgs.Empty);
    }

    private void ShowButton()
    {
        _btn?.Visibility = Visibility.Visible;
        _backgroundGrid?.Visibility = Visibility.Visible;
    }

    private void HideButton()
    {
        _btn?.Visibility = Visibility.Collapsed;
        _backgroundGrid?.Visibility = Visibility.Collapsed;
        if (AlwaysShowWhenCollapsed && IsHide && IsEnabled)
        {
            ShowButton();
        }
    }
}

/// <summary>
/// 可见性切换按钮方向.
/// </summary>
public enum VisibilityToggleButtonDirection
{
    /// <summary>
    /// 需要控制的内容在左侧.
    /// </summary>
    LeftToRightVisible,

    /// <summary>
    /// 需要控制的内容在右侧.
    /// </summary>
    RightToLeftVisible,
}
