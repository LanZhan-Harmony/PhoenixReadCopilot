using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Symbol = FluentIcons.Common.Symbol;

namespace PhoenixReadCopilot.Controls.Components;

/// <summary>
/// 顶部导航栏条目.
/// </summary>
[TemplatePart(Name = ButtonPartName, Type = typeof(Button))]
internal sealed partial class TopNavigationItem : Control
{
    private const string ButtonPartName = "PART_Button";

    private Button? _button;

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
        typeof(TopNavigationItem),
        new PropertyMetadata(null)
    );

    /// <summary>
    /// 条目点击时发生.
    /// </summary>
    public event EventHandler? Click;

    public TopNavigationItem()
    {
        DefaultStyleKey = typeof(TopNavigationItem);
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _button?.Click -= OnItemClick;

        _button = GetTemplateChild(ButtonPartName) as Button;
        _button?.Click += OnItemClick;
        UpdateAutomationName();
    }

    private void UpdateAutomationName()
    {
        if (_button is not null)
        {
            string name = AutomationProperties.GetName(this);
            if (!string.IsNullOrEmpty(name))
            {
                AutomationProperties.SetName(_button, name);
            }

            if (!string.IsNullOrEmpty(AccessKey))
            {
                _button.AccessKey = AccessKey;
                AccessKey = string.Empty;
            }
        }
    }

    private void OnItemClick(object sender, RoutedEventArgs e)
    {
        Click?.Invoke(this, EventArgs.Empty);
    }
}
