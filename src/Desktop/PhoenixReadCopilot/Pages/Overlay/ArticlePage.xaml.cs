using System.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.ViewModels.Components;
using PhoenixReadCopilot.ViewModels.Items;
using PhoenixReadCopilot.ViewModels.View;
using PhoenixReadCopilot.Windows;
using Windows.Foundation;
using Windows.System;

namespace PhoenixReadCopilot.Pages.Overlay;

/// <summary>
/// 红果圈图文详情浮层页面（模仿小红书左图右文评）.
/// </summary>
internal sealed partial class ArticlePage : Page, IHostableOverlayPage
{
    private double _savedCommentScrollOffset;
    private bool _wasInReplyView;
    private bool _isRestoringScrollOffset;
    private UIElement? _hostRoot;

    /// <summary>
    /// 视图模型.
    /// </summary>
    public ArticlePageViewModel ViewModel { get; } =
        Ioc.Default.GetRequiredService<ArticlePageViewModel>();

    /// <inheritdoc/>
    public string HostTitle => ViewModel.DisplayTitle;

    /// <inheritdoc/>
    public event EventHandler? HostTitleChanged;

    /// <inheritdoc/>
    public bool IsSeparateWindow
    {
        get => ViewModel.IsSeparateWindow;
        set => ViewModel.IsSeparateWindow = value;
    }

    public ArticlePage()
    {
        InitializeComponent();
        AttachViewModelEvents();
    }

    /// <summary>
    /// 进入独占窗口模式展示态（全屏/全窗口/小窗均隐藏右侧文评栏，仅保留左侧大图与右上角退出按钮）.
    /// </summary>
    public void EnterHostModeState(PlayerDisplayMode mode) =>
        VisualStateManager.GoToState(this, "HostModeState", false);

    /// <summary>
    /// 退出独占窗口模式展示态.
    /// </summary>
    public void ExitHostModeState() => VisualStateManager.GoToState(this, "DefaultState", false);

    /// <inheritdoc/>
    public void ExitCurrentWindowMode() => ViewModel.ExitCurrentWindowMode();

    /// <inheritdoc/>
    public void CleanOnHostClose() => _ = ViewModel.CleanAsync();

    private void OnExitHostModeButtonClick(object sender, RoutedEventArgs e) =>
        ViewModel.ExitCurrentWindowMode();

    /// <inheritdoc/>
    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (Frame.Tag is "StandaloneWindow")
        {
            ViewModel.IsSeparateWindow = true;
        }

        _savedCommentScrollOffset = 0;
        _wasInReplyView = false;
        _isRestoringScrollOffset = false;
        if (e.Parameter is not null)
        {
            _ = ViewModel.InitializeAsync(e.Parameter);
        }
    }

    /// <inheritdoc/>
    protected override void OnNavigatingFrom(NavigatingCancelEventArgs e)
    {
        DetachHostKeyboardHook();
        _ = ViewModel.CleanAsync();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        AttachViewModelEvents();
        AttachHostKeyboardHook();
        Focus(FocusState.Programmatic);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        DetachHostKeyboardHook();
        DetachViewModelEvents();
        _ = ViewModel.CleanAsync();
    }

    private void AttachViewModelEvents()
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        ViewModel.CommentMainViewModel.PropertyChanged -= OnCommentPropertyChanged;
        ViewModel.CommentMainViewModel.PropertyChanged += OnCommentPropertyChanged;
        ViewModel.CommentMainViewModel.ListUpdated -= OnCommentListUpdated;
        ViewModel.CommentMainViewModel.ListUpdated += OnCommentListUpdated;
    }

    private void DetachViewModelEvents()
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        ViewModel.CommentMainViewModel.PropertyChanged -= OnCommentPropertyChanged;
        ViewModel.CommentMainViewModel.ListUpdated -= OnCommentListUpdated;
    }

    private void AttachHostKeyboardHook()
    {
        DetachHostKeyboardHook();
        if (XamlRoot?.Content is UIElement root)
        {
            _hostRoot = root;
            _hostRoot.PreviewKeyDown += OnHostPreviewKeyDown;
        }
    }

    private void DetachHostKeyboardHook()
    {
        _hostRoot?.PreviewKeyDown -= OnHostPreviewKeyDown;
        _hostRoot = null;
    }

    private void OnHostPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        object? focused = FocusManager.GetFocusedElement(XamlRoot);
        if (focused is TextBox or NumberBox or ComboBox or Slider or AutoSuggestBox)
        {
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.Escape when ViewModel.IsAnySpecialWindowMode:
                ViewModel.ExitCurrentWindowMode();
                e.Handled = true;
                break;
            case VirtualKey.F11:
                ViewModel.ToggleFullScreenCommand.Execute(null);
                e.Handled = true;
                break;
            case VirtualKey.Left
                when ViewModel.Images.Count > 1 && ViewModel.SelectedImageIndex > 0:
                ViewModel.SelectedImageIndex--;
                e.Handled = true;
                break;
            case VirtualKey.Right
                when ViewModel.Images.Count > 1
                    && ViewModel.SelectedImageIndex < ViewModel.Images.Count - 1:
                ViewModel.SelectedImageIndex++;
                e.Handled = true;
                break;
        }
    }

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
        else if (e.PropertyName == nameof(ArticlePageViewModel.DisplayTitle))
        {
            HostTitleChanged?.Invoke(this, EventArgs.Empty);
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
