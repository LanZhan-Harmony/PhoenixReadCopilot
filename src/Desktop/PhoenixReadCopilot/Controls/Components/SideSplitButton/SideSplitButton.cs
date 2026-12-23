using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using FluentSymbolIcon = FluentIcons.WinUI.SymbolIcon;
using Symbol = FluentIcons.Common.Symbol;

namespace PhoenixReadCopilot.Controls.Components;

/// <summary>
/// 侧边分割按钮.
/// </summary>
[TemplatePart(Name = ButtonPartName, Type = typeof(Button))]
[TemplatePart(Name = SymbolPartName, Type = typeof(FluentSymbolIcon))]
internal sealed partial class SideSplitButton : Control
{
    private const string ButtonPartName = "PART_Button";
    private const string SymbolPartName = "PART_Symbol";

    private Button? _button;
    private FluentSymbolIcon? _symbolControl;

    /// <summary>
    /// 是否进入隐藏状态.
    /// </summary>
    public bool IsHide
    {
        get => (bool)GetValue(IsHideProperty);
        set => SetValue(IsHideProperty, value);
    }

    public static readonly DependencyProperty IsHideProperty = DependencyProperty.Register(
        nameof(IsHide),
        typeof(bool),
        typeof(SideSplitButton),
        new PropertyMetadata(false, OnStateChanged)
    );

    /// <summary>
    /// 是否反转方向. 默认是左向右.
    /// </summary>
    public bool IsInvertDirection
    {
        get => (bool)GetValue(IsInvertDirectionProperty);
        set => SetValue(IsInvertDirectionProperty, value);
    }

    public static readonly DependencyProperty IsInvertDirectionProperty =
        DependencyProperty.Register(
            nameof(IsInvertDirection),
            typeof(bool),
            typeof(SideSplitButton),
            new PropertyMetadata(false, OnStateChanged)
        );

    public SideSplitButton()
    {
        DefaultStyleKey = typeof(SideSplitButton);
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _button?.Click -= OnBtnClick;

        _button = GetTemplateChild(ButtonPartName) as Button;
        _symbolControl = GetTemplateChild(SymbolPartName) as FluentSymbolIcon;

        _button?.Click += OnBtnClick;

        UpdateSymbol();
    }

    private static void OnStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SideSplitButton instance)
        {
            instance.UpdateSymbol();
        }
    }

    private void UpdateSymbol()
    {
        _symbolControl?.Symbol = IsHide
            ? IsInvertDirection
                ? Symbol.PanelRightExpand
                : Symbol.PanelLeftExpand
            : IsInvertDirection
                ? Symbol.PanelRightContract
                : Symbol.PanelLeftContract;

        if (_button is not null)
        {
            string tip = IsHide
                ? Strings.Resources.ExpandSidePanel
                : Strings.Resources.CollapseSidePanel;
            ToolTipService.SetToolTip(_button, tip);
            AutomationProperties.SetName(_button, tip);

            if (!string.IsNullOrEmpty(AccessKey))
            {
                _button.AccessKey = AccessKey;
                AccessKey = string.Empty;
            }
        }
    }

    private void OnBtnClick(object sender, RoutedEventArgs e) => IsHide = !IsHide;
}
