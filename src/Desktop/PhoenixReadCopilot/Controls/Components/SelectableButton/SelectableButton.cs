using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace PhoenixReadCopilot.Controls.Components;

/// <summary>
/// 支持选中状态视觉切换的按钮控件.
/// </summary>
public partial class SelectableButton : Button
{
    /// <summary>
    /// 是否处于选中状态.
    /// </summary>
    public bool IsSelected
    {
        get => (bool)GetValue(IsSelectedProperty);
        set => SetValue(IsSelectedProperty, value);
    }

    public static readonly DependencyProperty IsSelectedProperty = DependencyProperty.Register(
        nameof(IsSelected),
        typeof(bool),
        typeof(SelectableButton),
        new PropertyMetadata(false, (d, _) =>
            ((SelectableButton)d).UpdateSelectionVisualState(true)
        )
    );

    /// <inheritdoc/>
    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        UpdateSelectionVisualState(false);
    }

    private void UpdateSelectionVisualState(bool useTransitions)
    {
        VisualStateManager.GoToState(this, IsSelected ? "Selected" : "Unselected", useTransitions);
    }
}
