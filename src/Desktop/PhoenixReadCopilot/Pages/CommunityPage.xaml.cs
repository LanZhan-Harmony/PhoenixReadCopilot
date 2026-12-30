using System.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Helpers.Animations;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Pages;

/// <summary>
/// 社区发现页面（图文帖子与短视频）.
/// </summary>
internal sealed partial class CommunityPage : Page
{
    private readonly List<FrameworkElement> _pendingRepositionElements = [];
    private ScrollViewer? _activeScrollViewer;
    private bool _isUpdatingSelector;
    private bool _isRepositionFlushScheduled;

    /// <summary>
    /// 视图模型.
    /// </summary>
    public CommunityPageViewModel ViewModel { get; } =
        Ioc.Default.GetRequiredService<CommunityPageViewModel>();

    public CommunityPage()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        SyncSelectorBar();
        CategorySelector.SelectionChanged -= OnCategorySelectionChanged;
        CategorySelector.SelectionChanged += OnCategorySelectionChanged;
        ViewModel.DataUpdated -= OnDataUpdatedAsync;
        ViewModel.DataUpdated += OnDataUpdatedAsync;
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;

        _ = ViewModel.InitializeAsync();
        CheckContentFill();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        CategorySelector.SelectionChanged -= OnCategorySelectionChanged;
        ViewModel.DataUpdated -= OnDataUpdatedAsync;
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _activeScrollViewer?.ViewChanged -= OnScrollViewerViewChanged;
        _activeScrollViewer = null;
        _pendingRepositionElements.Clear();
        _isRepositionFlushScheduled = false;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CommunityPageViewModel.SelectedSection))
        {
            SyncSelectorBar();
        }
    }

    private void SyncSelectorBar()
    {
        CommunitySectionType activeType = ViewModel.SelectedSection?.SectionType
            ?? CommunitySectionType.Post;
        SelectorBarItem target =
            activeType == CommunitySectionType.ShortVideo
                ? ShortVideoSelectorItem
                : PostSelectorItem;

        if (CategorySelector.SelectedItem == target)
        {
            return;
        }

        try
        {
            _isUpdatingSelector = true;
            CategorySelector.SelectedItem = target;
        }
        finally
        {
            _isUpdatingSelector = false;
        }
    }

    private void OnCategorySelectionChanged(
        SelectorBar sender,
        SelectorBarSelectionChangedEventArgs args
    )
    {
        if (_isUpdatingSelector)
        {
            return;
        }

        if (
            sender.SelectedItem?.Tag is string tag
            && Enum.TryParse(tag, out CommunitySectionType sectionType)
        )
        {
            _ = ViewModel.SelectSectionAsync(sectionType);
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
            CheckContentFill();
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

    private void OnScrollViewerSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width > 100)
        {
            CheckContentFill();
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

            if (_activeScrollViewer is { IsLoaded: true, ScrollableHeight: <= 240 })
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

    private void GridItemsRepeater_ElementClearing(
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
