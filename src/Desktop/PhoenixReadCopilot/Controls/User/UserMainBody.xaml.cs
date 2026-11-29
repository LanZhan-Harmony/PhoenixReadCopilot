using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Helpers.Animations;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.User;

/// <summary>
/// 用户空间主体内容展示控件（基于 DataTemplateSelector 按需实例化各模式视图，已修复切页/切Tab时的 RO_E_CLOSED 生命周期问题）.
/// </summary>
internal sealed partial class UserMainBody : UserControl
{
    private ScrollViewer? _activeScrollViewer;

    /// <summary>
    /// 视图模型.
    /// </summary>
    public UserSpacePageViewModel? ViewModel
    {
        get => (UserSpacePageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(UserSpacePageViewModel),
        typeof(UserMainBody),
        new PropertyMetadata(null, (d, e) =>
            ((UserMainBody)d).OnViewModelChanged(
                e.OldValue as UserSpacePageViewModel,
                e.NewValue as UserSpacePageViewModel
            )
        )
    );

    public UserMainBody()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            ViewModel.DataUpdated -= OnDataUpdated;
            ViewModel.DataUpdated += OnDataUpdated;
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel?.DataUpdated -= OnDataUpdated;
        if (_activeScrollViewer is not null)
        {
            _activeScrollViewer.ViewChanged -= OnScrollViewerViewChanged;
            _activeScrollViewer = null;
        }
    }

    private void OnViewModelChanged(
        UserSpacePageViewModel? oldViewModel,
        UserSpacePageViewModel? newViewModel
    )
    {
        oldViewModel?.DataUpdated -= OnDataUpdated;
        if (IsLoaded && newViewModel is not null)
        {
            newViewModel.DataUpdated += OnDataUpdated;
        }
    }

    private void OnScrollViewerLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ScrollViewer sv)
        {
            if (_activeScrollViewer is not null && !ReferenceEquals(_activeScrollViewer, sv))
            {
                _activeScrollViewer.ViewChanged -= OnScrollViewerViewChanged;
            }

            _activeScrollViewer = sv;
            sv.ViewChanged -= OnScrollViewerViewChanged;
            sv.ViewChanged += OnScrollViewerViewChanged;
        }
    }

    private void OnScrollViewerUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is ScrollViewer sv)
        {
            sv.ViewChanged -= OnScrollViewerViewChanged;
            if (ReferenceEquals(_activeScrollViewer, sv))
            {
                _activeScrollViewer = null;
            }
        }
    }

    private void OnScrollViewerViewChanged(object? sender, ScrollViewerViewChangedEventArgs args)
    {
        if (!IsLoaded || sender is not ScrollViewer sv)
        {
            return;
        }

        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (
                IsLoaded
                && sv.IsLoaded
                && ReferenceEquals(_activeScrollViewer, sv)
                && sv.ExtentHeight - sv.ViewportHeight - sv.VerticalOffset <= 240
                && ViewModel is { IsLoading: false, HasMore: true }
            )
            {
                _ = ViewModel.LoadMoreAsync();
            }
        });
    }

    private async void OnDataUpdated(object? sender, EventArgs e)
    {
        await Task.Delay(300);
        if (IsLoaded)
        {
            CheckContentFill();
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
            if (!IsLoaded || ViewModel is not { IsLoading: false, HasMore: true })
            {
                return;
            }

            if (
                _activeScrollViewer is { IsLoaded: true } sv
                && sv.ScrollableHeight <= 240
            )
            {
                _ = ViewModel.LoadMoreAsync();
            }
        });
    }

    private void GridItemsRepeater_ElementPrepared(
        ItemsRepeater sender,
        ItemsRepeaterElementPreparedEventArgs args
    )
    {
        if (!IsLoaded || args.Element is not FrameworkElement element)
        {
            return;
        }

        CompositionFactory.DisableStandardReposition(element);
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (IsLoaded && element.IsLoaded)
            {
                CompositionFactory.SetStandardReposition(element);
            }
        });
    }

    private void GridItemsRepeater_ElementClearing(
        ItemsRepeater sender,
        ItemsRepeaterElementClearingEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            if (IsLoaded && element.IsLoaded)
            {
                CompositionFactory.DisableStandardReposition(element);
            }
            CoverImage.Clear(element);
        }
    }

    private void ReviewItemsRepeater_ElementClearing(
        ItemsRepeater sender,
        ItemsRepeaterElementClearingEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            CoverImage.Clear(element);
        }
    }

    private void RelationItemsRepeater_ElementClearing(
        ItemsRepeater sender,
        ItemsRepeaterElementClearingEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            if (IsLoaded && element.IsLoaded)
            {
                CompositionFactory.DisableStandardReposition(element);
            }
        }
    }

    private void ReservationItemsRepeater_ElementClearing(
        ItemsRepeater sender,
        ItemsRepeaterElementClearingEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            if (IsLoaded && element.IsLoaded)
            {
                CompositionFactory.DisableStandardReposition(element);
            }
            CoverImage.Clear(element);
        }
    }
}
