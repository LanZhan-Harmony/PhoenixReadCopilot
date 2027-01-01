using System.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Leaderboard;

/// <summary>
/// 演员榜单展示主体.
/// </summary>
internal sealed partial class LeaderboardActorBody : UserControl
{
    public LeaderboardPageViewModel? ViewModel
    {
        get => (LeaderboardPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(LeaderboardPageViewModel),
        typeof(LeaderboardActorBody),
        new PropertyMetadata(null, (d, e) =>
            ((LeaderboardActorBody)d).OnViewModelChanged(
                (LeaderboardPageViewModel?)e.OldValue,
                (LeaderboardPageViewModel?)e.NewValue
            )
        )
    );

    public LeaderboardActorBody()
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
            oldValue.VideoListUpdated -= OnActorListUpdatedAsync;
            oldValue.PropertyChanged -= OnViewModelPropertyChanged;
        }

        if (newValue is not null && IsLoaded)
        {
            if (!ReferenceEquals(ActorRepeater.ItemsSource, newValue.Actors))
            {
                ActorRepeater.ItemsSource = newValue.Actors;
            }

            newValue.VideoListUpdated += OnActorListUpdatedAsync;
            newValue.PropertyChanged += OnViewModelPropertyChanged;
            CheckActorCount();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            if (!ReferenceEquals(ActorRepeater.ItemsSource, ViewModel.Actors))
            {
                ActorRepeater.ItemsSource = ViewModel.Actors;
            }

            ViewModel.VideoListUpdated += OnActorListUpdatedAsync;
            ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        }

        CheckActorCount();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            ViewModel.VideoListUpdated -= OnActorListUpdatedAsync;
            ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        ActorRepeater.ItemsSource = null;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewModel.SelectedSection))
        {
            ActorScrollView.ChangeView(null, 0, null, true);
        }
    }

    private async void OnActorListUpdatedAsync(object? sender, EventArgs e)
    {
        await Task.Delay(500);
        CheckActorCount();
    }

    private void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs args)
    {
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (
                ActorScrollView.ExtentHeight
                    - ActorScrollView.ViewportHeight
                    - ActorScrollView.VerticalOffset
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
            CheckActorCount();
        }
    }

    private void CheckActorCount()
    {
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (
                ActorScrollView.ScrollableHeight <= 240
                && ViewModel is { IsItemsLoading: false, Actors.Count: > 0 }
            )
            {
                _ = ViewModel.LoadVideosAsync();
            }
        });
    }

    private void ActorRepeater_ElementPrepared(
        ItemsRepeater sender,
        ItemsRepeaterElementPreparedEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, ListViewRevealFocusPanel);
        }
    }

    private void ActorRepeater_ElementClearing(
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
