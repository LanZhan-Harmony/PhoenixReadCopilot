using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Helpers.Animations;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Pages;

/// <summary>
/// 听书发现页面.
/// </summary>
internal sealed partial class AudiobookDiscoverPage : Page
{
    private readonly List<FrameworkElement> _pendingRepositionElements = [];
    private bool _isRepositionFlushScheduled;

    /// <summary>
    /// 视图模型.
    /// </summary>
    public AudiobookDiscoverPageViewModel ViewModel { get; } =
        Ioc.Default.GetRequiredService<AudiobookDiscoverPageViewModel>();

    public AudiobookDiscoverPage()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.DataUpdated -= OnDataUpdatedAsync;
        ViewModel.DataUpdated += OnDataUpdatedAsync;
        ViewModel.ListReset -= OnListReset;
        ViewModel.ListReset += OnListReset;

        _ = ViewModel.InitializeAsync();
        CheckContentFill();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel.DataUpdated -= OnDataUpdatedAsync;
        ViewModel.ListReset -= OnListReset;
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
            ViewModel is { IsLoading: false, HasMore: true }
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
                && ViewModel is { IsLoading: false, HasMore: true }
            )
            {
                _ = ViewModel.LoadMoreAsync();
            }
        });
    }

    private void AudiobookRepeater_ElementPrepared(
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

    private void AudiobookRepeater_ElementClearing(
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
