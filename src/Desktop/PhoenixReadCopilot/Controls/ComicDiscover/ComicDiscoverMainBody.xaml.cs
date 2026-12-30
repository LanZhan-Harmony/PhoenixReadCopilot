using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Helpers.Animations;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.ComicDiscover;

/// <summary>
/// 漫画发现页主体内容区.
/// </summary>
internal sealed partial class ComicDiscoverMainBody : UserControl
{
    private readonly List<FrameworkElement> _pendingRepositionElements = [];
    private bool _isRepositionFlushScheduled;

    /// <summary>
    /// 视图模型.
    /// </summary>
    public ComicDiscoverPageViewModel? ViewModel
    {
        get => (ComicDiscoverPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(ComicDiscoverPageViewModel),
        typeof(ComicDiscoverMainBody),
        new PropertyMetadata(null, (d, e) =>
            ((ComicDiscoverMainBody)d).OnViewModelChanged(
                e.OldValue as ComicDiscoverPageViewModel,
                e.NewValue as ComicDiscoverPageViewModel
            )
        )
    );

    public ComicDiscoverMainBody()
    {
        InitializeComponent();
    }

    private void OnViewModelChanged(
        ComicDiscoverPageViewModel? oldViewModel,
        ComicDiscoverPageViewModel? newViewModel
    )
    {
        if (oldViewModel is not null)
        {
            oldViewModel.DataUpdated -= OnDataUpdatedAsync;
            oldViewModel.ListReset -= OnListReset;
        }

        if (IsLoaded && newViewModel is not null)
        {
            newViewModel.DataUpdated += OnDataUpdatedAsync;
            newViewModel.ListReset += OnListReset;
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            ViewModel.DataUpdated -= OnDataUpdatedAsync;
            ViewModel.DataUpdated += OnDataUpdatedAsync;
            ViewModel.ListReset -= OnListReset;
            ViewModel.ListReset += OnListReset;
        }

        CheckContentFill();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            ViewModel.DataUpdated -= OnDataUpdatedAsync;
            ViewModel.ListReset -= OnListReset;
        }

        _pendingRepositionElements.Clear();
        _isRepositionFlushScheduled = false;
    }

    private void OnListReset(object? sender, EventArgs e)
    {
        ContentScrollView.ChangeView(null, 0, null, disableAnimation: true);
    }

    private async void OnDataUpdatedAsync(object? sender, EventArgs e)
    {
        try
        {
            await Task.Delay(300);
            if (IsLoaded)
            {
                CheckContentFill();
            }
        }
        catch
        {
            // 页面卸载后忽略延迟调度异常
        }
    }

    private void OnScrollViewSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width > 100)
        {
            CheckContentFill();
        }
    }

    private void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        if (
            ViewModel is { IsLoading: false, HasMoreCategoryItems: true }
            && ContentScrollView.ExtentHeight
                - ContentScrollView.ViewportHeight
                - ContentScrollView.VerticalOffset
                <= 240
        )
        {
            _ = ViewModel.LoadMoreAsync();
        }
    }

    private void CheckContentFill()
    {
        if (!IsLoaded)
        {
            return;
        }

        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (
                IsLoaded
                && ContentScrollView.ScrollableHeight <= 240
                && ViewModel is { IsLoading: false, HasMoreCategoryItems: true }
            )
            {
                _ = ViewModel.LoadMoreAsync();
            }
        });
    }

    private void ComicRepeater_ElementPrepared(
        ItemsRepeater sender,
        ItemsRepeaterElementPreparedEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, GridViewRevealFocusPanel);
            CoverImage.Reload(element);

            CompositionFactory.DisableStandardReposition(element);
            _pendingRepositionElements.Add(element);
            if (!_isRepositionFlushScheduled)
            {
                _isRepositionFlushScheduled = true;
                DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, FlushPendingReposition);
            }
        }
    }

    private void ComicRepeater_ElementClearing(
        ItemsRepeater sender,
        ItemsRepeaterElementClearingEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            _pendingRepositionElements.Remove(element);
            CompositionFactory.DisableStandardReposition(element);
            RevealFocusPanel.SetAttachToPanel(element, null);
            CoverImage.Clear(element);
        }
    }

    private void FlushPendingReposition()
    {
        _isRepositionFlushScheduled = false;
        if (_pendingRepositionElements.Count == 0)
        {
            return;
        }

        foreach (FrameworkElement element in _pendingRepositionElements)
        {
            if (element.IsLoaded)
            {
                CompositionFactory.SetStandardReposition(element);
            }
        }

        _pendingRepositionElements.Clear();
    }
}
