using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.ViewModels.Items;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Calendar;

/// <summary>
/// 上新日历左侧时间轴.
/// </summary>
internal sealed partial class CalendarTimelineSideControl : UserControl
{
    public CalendarPageViewModel? ViewModel
    {
        get => (CalendarPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(CalendarPageViewModel),
        typeof(CalendarTimelineSideControl),
        new PropertyMetadata(null, (d, e) =>
            ((CalendarTimelineSideControl)d).OnViewModelChanged(
                (CalendarPageViewModel?)e.OldValue,
                (CalendarPageViewModel?)e.NewValue
            )
        )
    );

    public CalendarTimelineSideControl()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel?.TimelineInitialized += OnTimelineInitialized;
        CheckTimelineSelection();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel?.TimelineInitialized -= OnTimelineInitialized;
    }

    private void OnViewModelChanged(
        CalendarPageViewModel? oldValue,
        CalendarPageViewModel? newValue
    )
    {
        oldValue?.TimelineInitialized -= OnTimelineInitialized;

        if (newValue is not null)
        {
            newValue.TimelineInitialized += OnTimelineInitialized;
            CheckTimelineSelection();
        }
    }

    private void OnTimelineInitialized(object? sender, EventArgs e) => CheckTimelineSelection();

    private void CheckTimelineSelection()
    {
        if (ViewModel is null)
        {
            return;
        }

        SelectableButton.SyncRepeaterSelection(TimelineRepeater, ViewModel.Timelines.Count, data =>
            Equals(data, ViewModel.SelectedTimeline)
        );
    }

    private void OnTimelineButtonClick(object sender, RoutedEventArgs e)
    {
        if (
            ViewModel is not null
            && sender is FrameworkElement { DataContext: TimelineItemViewModel item }
        )
        {
            ViewModel.SelectTimeline(item);
            CheckTimelineSelection();
        }
    }

    private void TimelineRepeater_ElementPrepared(
        ItemsRepeater sender,
        ItemsRepeaterElementPreparedEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, TimelineRevealFocusPanel);
            if (element is SelectableButton button)
            {
                button.IsSelected = Equals(button.DataContext, ViewModel?.SelectedTimeline);
            }
        }
    }

    private void TimelineRepeater_ElementClearing(
        ItemsRepeater sender,
        ItemsRepeaterElementClearingEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, null);
        }
    }
}
