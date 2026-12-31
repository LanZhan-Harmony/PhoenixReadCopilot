using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Contracts.ViewModels;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Helpers.Animations;

namespace PhoenixReadCopilot.Controls.Search;

/// <summary>
/// 通用搜索结果网格控件（统一复用在短剧、视频、讨论、小说、听书 5 个网格分页视图）.
/// </summary>
internal sealed partial class SearchResultGridControl : UserControl
{
    public ISearchSectionDetailViewModel? ViewModel
    {
        get => (ISearchSectionDetailViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(ISearchSectionDetailViewModel),
        typeof(SearchResultGridControl),
        new PropertyMetadata(null, (d, e) =>
            ((SearchResultGridControl)d).OnViewModelChanged(
                e.OldValue as ISearchSectionDetailViewModel,
                e.NewValue as ISearchSectionDetailViewModel
            )
        )
    );

    public DataTemplate? ItemTemplate
    {
        get => (DataTemplate?)GetValue(ItemTemplateProperty);
        set => SetValue(ItemTemplateProperty, value);
    }

    public static readonly DependencyProperty ItemTemplateProperty = DependencyProperty.Register(
        nameof(ItemTemplate),
        typeof(DataTemplate),
        typeof(SearchResultGridControl),
        new PropertyMetadata(null)
    );

    /// <summary>
    /// 网格项最小高度.
    /// </summary>
    public double MinItemHeight
    {
        get => (double)GetValue(MinItemHeightProperty);
        set => SetValue(MinItemHeightProperty, value);
    }

    public static readonly DependencyProperty MinItemHeightProperty = DependencyProperty.Register(
        nameof(MinItemHeight),
        typeof(double),
        typeof(SearchResultGridControl),
        new PropertyMetadata(320d)
    );

    public SearchResultGridControl()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            ViewModel.ListUpdated -= OnListUpdatedAsync;
            ViewModel.ListUpdated += OnListUpdatedAsync;
        }

        CheckScrollViewport();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel?.ListUpdated -= OnListUpdatedAsync;
    }

    private void OnViewModelChanged(
        ISearchSectionDetailViewModel? oldValue,
        ISearchSectionDetailViewModel? newValue
    )
    {
        oldValue?.ListUpdated -= OnListUpdatedAsync;
        if (IsLoaded && newValue is not null)
        {
            newValue.ListUpdated += OnListUpdatedAsync;
            CheckScrollViewport();
        }
    }

    private async void OnListUpdatedAsync(object? sender, EventArgs e)
    {
        await Task.Delay(300);
        CheckScrollViewport();
    }

    private void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs args)
    {
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (
                ViewModel is not null
                && ResultScrollView.ExtentHeight
                    - ResultScrollView.ViewportHeight
                    - ResultScrollView.VerticalOffset
                    <= 240
            )
            {
                _ = ViewModel.LoadItemsAsync();
            }
        });
    }

    private void OnScrollViewSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width > 100)
        {
            CheckScrollViewport();
        }
    }

    private void CheckScrollViewport()
    {
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (ResultScrollView.ScrollableHeight <= 240 && ViewModel is not null)
            {
                _ = ViewModel.LoadItemsAsync();
            }
        });
    }

    private void ResultRepeater_OnElementPrepared(
        ItemsRepeater sender,
        ItemsRepeaterElementPreparedEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, GridViewRevealFocusPanel);
            CoverImage.Reload(element);
            CompositionFactory.DisableStandardReposition(element);
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
            {
                CompositionFactory.SetStandardReposition(element);
            });
        }
    }

    private void ResultRepeater_OnElementClearing(
        ItemsRepeater sender,
        ItemsRepeaterElementClearingEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            CompositionFactory.DisableStandardReposition(element);
            RevealFocusPanel.SetAttachToPanel(element, null);
            CoverImage.Clear(element);
        }
    }
}
