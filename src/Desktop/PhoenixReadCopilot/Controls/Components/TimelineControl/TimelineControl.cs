using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.Controls.Components;

/// <summary>
/// 时间轴控件.
/// </summary>
[TemplatePart(Name = DayOfWeekPartName, Type = typeof(TextBlock))]
[TemplatePart(Name = DatePartName, Type = typeof(TextBlock))]
internal sealed partial class TimelineControl : Control
{
    private const string DayOfWeekPartName = "PART_DayOfWeekText";
    private const string DatePartName = "PART_DateText";

    private TextBlock? _dayOfWeekText;
    private TextBlock? _dateText;

    public TimelineItemViewModel? ViewModel
    {
        get => (TimelineItemViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(TimelineItemViewModel),
        typeof(TimelineControl),
        new PropertyMetadata(null, OnViewModelChanged)
    );

    public TimelineControl()
    {
        DefaultStyleKey = typeof(TimelineControl);
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _dayOfWeekText = GetTemplateChild(DayOfWeekPartName) as TextBlock;
        _dateText = GetTemplateChild(DatePartName) as TextBlock;
        UpdateContent();
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TimelineControl control)
        {
            control.UpdateContent();
        }
    }

    private void UpdateContent()
    {
        _dayOfWeekText?.Text = ViewModel?.DayOfWeek ?? string.Empty;
        _dateText?.Text = ViewModel?.Date ?? string.Empty;
    }
}
