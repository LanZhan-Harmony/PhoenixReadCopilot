using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Helpers.Animations;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Novel;

/// <summary>
/// 小说同作者/都在读推荐网格控件（RevealFocusPanel + ItemsRepeater 海报卡片）.
/// </summary>
internal sealed partial class NovelListSection : UserControl
{
    public NovelListSectionViewModel? ViewModel
    {
        get => (NovelListSectionViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(NovelListSectionViewModel),
        typeof(NovelListSection),
        new PropertyMetadata(null)
    );

    public NovelListSection()
    {
        InitializeComponent();
    }

    private void OnScrollViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        if (
            ViewModel is null
            || !ViewModel.HasMore
            || ViewModel.IsLoading
            || ViewModel.IsLoadingMore
            || sender is not ScrollViewer sv
        )
        {
            return;
        }

        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (
                ViewModel is { HasMore: true, IsLoading: false, IsLoadingMore: false }
                && sv.ExtentHeight - sv.ViewportHeight - sv.VerticalOffset <= 240
            )
            {
                _ = ViewModel.LoadMoreAsync();
            }
        });
    }

    private void OnElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, GridViewRevealFocusPanel);
            CoverImage.Reload(element);
            CompositionFactory.DisableStandardReposition(element);
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
                CompositionFactory.SetStandardReposition(element)
            );
        }
    }

    private void OnElementClearing(ItemsRepeater sender, ItemsRepeaterElementClearingEventArgs args)
    {
        if (args.Element is FrameworkElement element)
        {
            CompositionFactory.DisableStandardReposition(element);
            RevealFocusPanel.SetAttachToPanel(element, null);
            CoverImage.Clear(element);
        }
    }
}
