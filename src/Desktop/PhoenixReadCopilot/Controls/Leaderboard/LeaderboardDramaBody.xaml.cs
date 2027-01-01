using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Helpers.Animations;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Leaderboard;

/// <summary>
/// 短剧榜单展示主体.
/// </summary>
internal sealed partial class LeaderboardDramaBody : UserControl
{
    public LeaderboardPageViewModel? ViewModel
    {
        get => (LeaderboardPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(LeaderboardPageViewModel),
        typeof(LeaderboardDramaBody),
        new PropertyMetadata(null, (d, e) =>
            ((LeaderboardDramaBody)d).OnViewModelChanged(
                (LeaderboardPageViewModel?)e.OldValue,
                (LeaderboardPageViewModel?)e.NewValue
            )
        )
    );

    public LeaderboardDramaBody()
    {
        InitializeComponent();
    }

    private void OnViewModelChanged(
        LeaderboardPageViewModel? oldValue,
        LeaderboardPageViewModel? newValue
    )
    {
        if (oldValue is not null)
        {
            oldValue.VideoListUpdated -= OnVideoListUpdatedAsync;
            oldValue.PropertyChanged -= OnViewModelPropertyChanged;
        }

        if (newValue is not null && IsLoaded)
        {
            if (!ReferenceEquals(DramaRepeater.ItemsSource, newValue.Dramas))
            {
                DramaRepeater.ItemsSource = newValue.Dramas;
            }

            newValue.VideoListUpdated += OnVideoListUpdatedAsync;
            newValue.PropertyChanged += OnViewModelPropertyChanged;
            CheckVideoCount();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            if (!ReferenceEquals(DramaRepeater.ItemsSource, ViewModel.Dramas))
            {
                DramaRepeater.ItemsSource = ViewModel.Dramas;
            }

            ViewModel.VideoListUpdated += OnVideoListUpdatedAsync;
            ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        }

        CheckVideoCount();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            ViewModel.VideoListUpdated -= OnVideoListUpdatedAsync;
            ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        DramaRepeater.ItemsSource = null;
    }

    private void OnViewModelPropertyChanged(
        object? sender,
        System.ComponentModel.PropertyChangedEventArgs e
    )
    {
        if (
            e.PropertyName
            is nameof(ViewModel.SelectedSection)
                or nameof(ViewModel.CurrentBoard)
                or nameof(ViewModel.CurrentFilterItemId)
                or nameof(ViewModel.CurrentHistoryPeriodId)
        )
        {
            VideoScrollView.ChangeView(null, 0, null, true);
        }
    }

    private async void OnVideoListUpdatedAsync(object? sender, EventArgs e)
    {
        await Task.Delay(500);
        CheckVideoCount();
    }

    private void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs args)
    {
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (
                VideoScrollView.ExtentHeight
                    - VideoScrollView.ViewportHeight
                    - VideoScrollView.VerticalOffset
                    <= 240
                && ViewModel is { IsItemsLoading: false }
            )
            {
                _ = ViewModel.LoadVideosAsync();
            }
        });
    }

    private void OnScrollViewSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width > 100)
        {
            CheckVideoCount();
        }
    }

    private void CheckVideoCount()
    {
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (
                VideoScrollView.ScrollableHeight <= 240
                && ViewModel is { IsItemsLoading: false, Dramas.Count: > 0 }
            )
            {
                _ = ViewModel.LoadVideosAsync();
            }
        });
    }

    private void DramaRepeater_ElementPrepared(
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

    private void DramaRepeater_ElementClearing(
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
