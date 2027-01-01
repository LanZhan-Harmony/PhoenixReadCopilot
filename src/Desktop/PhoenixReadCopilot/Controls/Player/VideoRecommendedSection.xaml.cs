using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Helpers.Animations;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Player;

/// <summary>
/// 视频推荐区域（关联作品与猜你喜欢共用）.
/// </summary>
internal sealed partial class VideoRecommendedSection : UserControl
{
    public VideoPlayerRecommendedSectionViewModelBase? ViewModel
    {
        get => (VideoPlayerRecommendedSectionViewModelBase?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(VideoPlayerRecommendedSectionViewModelBase),
        typeof(VideoRecommendedSection),
        new PropertyMetadata(null)
    );

    public VideoRecommendedSection()
    {
        InitializeComponent();
    }

    private void VideoScrollView_ViewChanged(object? sender, ScrollViewerViewChangedEventArgs args)
    {
        if (
            ViewModel is null
            || !ViewModel.HasMore
            || ViewModel.IsLoading
            || sender is not ScrollViewer sv
        )
        {
            return;
        }

        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (
                ViewModel is { HasMore: true, IsLoading: false }
                && sv.ExtentHeight - sv.ViewportHeight - sv.VerticalOffset <= 240
            )
            {
                _ = ViewModel.LoadMoreAsync();
            }
        });
    }

    private void VideoRepeater_ElementPrepared(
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

    private void VideoRepeater_ElementClearing(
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
