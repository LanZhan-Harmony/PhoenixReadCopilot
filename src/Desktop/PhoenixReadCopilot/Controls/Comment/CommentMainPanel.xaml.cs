using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using PhoenixReadApi;
using PhoenixReadCopilot.ViewModels.Components;
using Windows.Foundation;

namespace PhoenixReadCopilot.Controls.Comment;

/// <summary>
/// 评论详情面板.
/// </summary>
internal sealed partial class CommentMainPanel : UserControl
{
    public bool IsExternalScrollHosted
    {
        get => (bool)GetValue(IsExternalScrollHostedProperty);
        set => SetValue(IsExternalScrollHostedProperty, value);
    }

    public static readonly DependencyProperty IsExternalScrollHostedProperty =
        DependencyProperty.Register(
            nameof(IsExternalScrollHosted),
            typeof(bool),
            typeof(CommentMainPanel),
            new PropertyMetadata(false)
        );

    /// <summary>
    /// 是否显示底部评论输入框.
    /// </summary>
    public bool ShowInputBox
    {
        get => (bool)GetValue(ShowInputBoxProperty);
        set => SetValue(ShowInputBoxProperty, value);
    }

    public static readonly DependencyProperty ShowInputBoxProperty = DependencyProperty.Register(
        nameof(ShowInputBox),
        typeof(bool),
        typeof(CommentMainPanel),
        new PropertyMetadata(true)
    );

    public CommentMainViewModel? ViewModel
    {
        get => (CommentMainViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(CommentMainViewModel),
        typeof(CommentMainPanel),
        new PropertyMetadata(null, (d, e) =>
            ((CommentMainPanel)d).OnViewModelChanged(
                (CommentMainViewModel?)e.OldValue,
                (CommentMainViewModel?)e.NewValue
            )
        )
    );

    public CommentMainPanel()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        SubscribeViewModel(ViewModel);
        if (CommentItemsRepeater.ItemsSource is null)
        {
            CommentItemsRepeater.ItemsSource = ViewModel.Comments;
        }
        CheckSortType();
        CheckCommentCount();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            UnsubscribeViewModel(ViewModel);
        }

        CommentItemsRepeater.ItemsSource = null;
    }

    private void OnViewModelChanged(CommentMainViewModel? oldValue, CommentMainViewModel? newValue)
    {
        if (oldValue is not null)
        {
            UnsubscribeViewModel(oldValue);
        }

        if (newValue is null)
        {
            CommentItemsRepeater.ItemsSource = null;
            return;
        }

        if (IsLoaded)
        {
            SubscribeViewModel(newValue);
            CommentItemsRepeater.ItemsSource = newValue.Comments;
        }
    }

    private void SubscribeViewModel(CommentMainViewModel viewModel)
    {
        UnsubscribeViewModel(viewModel);
        viewModel.Initialized += OnInitialized;
        viewModel.ListUpdated += OnCommentListUpdatedAsync;
        viewModel.ScrollToTopRequested += OnScrollToTopRequested;
    }

    private void UnsubscribeViewModel(CommentMainViewModel viewModel)
    {
        viewModel.ListUpdated -= OnCommentListUpdatedAsync;
        viewModel.Initialized -= OnInitialized;
        viewModel.ScrollToTopRequested -= OnScrollToTopRequested;
    }

    private void OnScrollToTopRequested(object? sender, EventArgs e)
    {
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (!IsExternalScrollHosted)
            {
                CommentScrollView.ChangeView(null, 0, null);
                return;
            }

            if (FindAncestorScrollViewer(this) is { } hostScrollViewer)
            {
                double targetOffset =
                    CommentScrollView
                        .TransformToVisual(hostScrollViewer)
                        .TransformPoint(new Point(0, 0))
                        .Y + hostScrollViewer.VerticalOffset;
                hostScrollViewer.ChangeView(null, Math.Max(0, targetOffset), null);
            }
        });
    }

    private static ScrollViewer? FindAncestorScrollViewer(DependencyObject element)
    {
        DependencyObject? current = VisualTreeHelper.GetParent(element);
        while (current is not null)
        {
            if (current is ScrollViewer scrollViewer)
            {
                return scrollViewer;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private async void OnCommentListUpdatedAsync(object? sender, EventArgs e)
    {
        await Task.Delay(500);
        CheckCommentCount();
    }

    private void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs args)
    {
        if (IsExternalScrollHosted)
        {
            return;
        }

        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (
                ViewModel is not null
                && CommentScrollView.ExtentHeight
                    - CommentScrollView.ViewportHeight
                    - CommentScrollView.VerticalOffset
                    <= 240
            )
            {
                _ = ViewModel.LoadItemsAsync();
            }
        });
    }

    private void OnInitialized(object? sender, EventArgs e)
    {
        CheckSortType();
        CheckCommentCount();
    }

    private void OnScrollViewSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width > 100)
        {
            CheckCommentCount();
        }
    }

    private void CheckCommentCount()
    {
        if (IsExternalScrollHosted)
        {
            return;
        }

        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (CommentScrollView.ScrollableHeight <= 240 && ViewModel is not null)
            {
                _ = ViewModel.LoadItemsAsync();
            }
        });
    }

    private void CheckSortType()
    {
        if (ViewModel is null)
        {
            return;
        }

        int index = ViewModel.Sorts.IndexOf(ViewModel.SortType);
        if (index >= 0 && SortTypeComboBox.SelectedIndex != index)
        {
            SortTypeComboBox.SelectedIndex = index;
        }
    }

    private void OnSortChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || SortTypeComboBox.SelectedIndex < 0 || ViewModel is null)
        {
            return;
        }

        if (SortTypeComboBox.SelectedItem is SortOrder sortOrder && sortOrder != ViewModel.SortType)
        {
            _ = ViewModel.ChangeSortTypeAsync(sortOrder);
        }
    }
}
