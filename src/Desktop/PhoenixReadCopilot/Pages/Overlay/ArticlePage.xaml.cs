using System.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using PhoenixReadApi;
using PhoenixReadCopilot.ViewModels.Components;
using PhoenixReadCopilot.ViewModels.Items;
using PhoenixReadCopilot.ViewModels.View;
using PhoenixReadCopilot.Windows;
using Windows.Foundation;

namespace PhoenixReadCopilot.Pages.Overlay;

/// <summary>
/// 红果圈图文详情浮层页面（模仿小红书左图右文评）.
/// </summary>
internal sealed partial class ArticlePage : Page
{
    private double _savedCommentScrollOffset;
    private bool _wasInReplyView;
    private bool _isRestoringScrollOffset;

    /// <summary>
    /// 视图模型.
    /// </summary>
    public ArticlePageViewModel ViewModel { get; } =
        Ioc.Default.GetRequiredService<ArticlePageViewModel>();

    public ArticlePage()
    {
        InitializeComponent();
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        ViewModel.CommentMainViewModel.PropertyChanged += OnCommentPropertyChanged;
        ViewModel.CommentMainViewModel.ListUpdated += OnCommentListUpdated;
    }

    /// <inheritdoc/>
    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        _savedCommentScrollOffset = 0;
        _wasInReplyView = false;
        _isRestoringScrollOffset = false;
        if (e.Parameter is not null)
        {
            _ = ViewModel.InitializeAsync(e.Parameter);
        }
    }

    /// <inheritdoc/>
    protected override void OnNavigatingFrom(NavigatingCancelEventArgs e) =>
        _ = ViewModel.CleanAsync();

    private void OnImageFlipViewSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (
            ImageFlipView.SelectedIndex >= 0
            && ImageFlipView.SelectedIndex < ViewModel.Images.Count
        )
        {
            ViewModel.SelectedImageIndex = ImageFlipView.SelectedIndex;
        }
    }

    private void OnReserveDramaButtonClick(object sender, RoutedEventArgs e)
    {
        if (
            sender is Button { Tag: ArticleRelatedDramaItemViewModel item }
            && !string.IsNullOrEmpty(item.Drama.Id)
        )
        {
            ViewModel.ToggleDramaReservationCommand.Execute(item);
        }
    }

    private void OnPlayDramaButtonClick(object sender, RoutedEventArgs e)
    {
        if (
            sender is Button { Tag: ArticleRelatedDramaItemViewModel item }
            && !string.IsNullOrEmpty(item.Drama.Id)
        )
        {
            ViewModel.PlayDramaCommand.Execute(item);
        }
    }

    private void OnContentScrollViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        if (sender is not ScrollViewer sv)
        {
            return;
        }

        if (!ViewModel.CommentMainViewModel.HasSelectedItem && !_isRestoringScrollOffset)
        {
            _savedCommentScrollOffset = sv.VerticalOffset;
        }

        if (
            ViewModel is { IsOnlineMode: true, CommentMainViewModel.HasSelectedItem: false }
            && !_isRestoringScrollOffset
            && sv.ScrollableHeight > 0
            && sv.ScrollableHeight - sv.VerticalOffset <= 240
        )
        {
            _ = ViewModel.CommentMainViewModel.LoadItemsAsync();
        }

        UpdateCommentInputBarVisibility();
    }

    private void OnContentScrollViewSizeChanged(object sender, SizeChangedEventArgs e) =>
        UpdateCommentInputBarVisibility();

    private void OnCommentMainPanelSizeChanged(object sender, SizeChangedEventArgs e) =>
        UpdateCommentInputBarVisibility();

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ArticlePageViewModel.IsOnlineMode))
        {
            UpdateCommentInputBarVisibility();
        }
    }

    private void OnCommentListUpdated(object? sender, EventArgs e) =>
        UpdateCommentInputBarVisibility();

    private void UpdateCommentInputBarVisibility()
    {
        if (
            !ViewModel.IsOnlineMode
            || ViewModel.CommentMainViewModel.HasSelectedItem
            || CommentMainPanel.Visibility != Visibility.Visible
            || CommentMainPanel.ActualHeight <= 0
            || ContentScrollViewer.ViewportHeight <= 0
        )
        {
            CommentInputBar.Visibility = Visibility.Collapsed;
            return;
        }

        double commentTopInViewport = CommentMainPanel
            .TransformToVisual(ContentScrollViewer)
            .TransformPoint(new Point(0, 0))
            .Y;

        bool isCurrentlyVisible = CommentInputBar.Visibility == Visibility.Visible;
        double threshold = isCurrentlyVisible
            ? ContentScrollViewer.ViewportHeight + Math.Max(CommentInputBar.ActualHeight, 64) + 16
            : ContentScrollViewer.ViewportHeight;

        CommentInputBar.Visibility =
            commentTopInViewport < threshold ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnCommentPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(CommentMainViewModel.HasSelectedItem))
        {
            return;
        }

        bool isInReply = ViewModel.CommentMainViewModel.HasSelectedItem;
        if (_wasInReplyView && !isInReply && _savedCommentScrollOffset > 0)
        {
            _isRestoringScrollOffset = true;
            ContentScrollViewer.LayoutUpdated -= OnContentLayoutUpdatedForRestore;
            ContentScrollViewer.LayoutUpdated += OnContentLayoutUpdatedForRestore;
        }

        _wasInReplyView = isInReply;
        UpdateCommentInputBarVisibility();
    }

    private void OnContentLayoutUpdatedForRestore(object? sender, object e)
    {
        if (!_isRestoringScrollOffset)
        {
            ContentScrollViewer.LayoutUpdated -= OnContentLayoutUpdatedForRestore;
            return;
        }

        if (ContentScrollViewer.ScrollableHeight <= 0)
        {
            return;
        }

        ContentScrollViewer.LayoutUpdated -= OnContentLayoutUpdatedForRestore;
        double targetOffset = Math.Min(
            _savedCommentScrollOffset,
            ContentScrollViewer.ScrollableHeight
        );
        ContentScrollViewer.ChangeView(null, targetOffset, null, disableAnimation: true);
        _savedCommentScrollOffset = targetOffset;
        _isRestoringScrollOffset = false;
    }

    private void OnCircleImageClick(object sender, RoutedEventArgs e)
    {
        if (
            !Uri.TryCreate(
                (sender as FrameworkElement)?.DataContext as string,
                UriKind.Absolute,
                out Uri? image
            )
        )
        {
            return;
        }
        List<Uri> images = [];
        foreach (CircleImage item in ViewModel.Images)
        {
            if (Uri.TryCreate(item.Url, UriKind.Absolute, out Uri? uri))
            {
                images.Add(uri);
            }
        }
        if (images.Count > 0)
        {
            new GalleryWindow(image, images).Activate();
        }
    }
}
