using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Comic;

/// <summary>
/// 漫画阅读器顶部栏.
/// </summary>
internal sealed partial class ComicMainHeader : UserControl
{
    public ComicPageViewModel? ViewModel
    {
        get => (ComicPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(ComicPageViewModel),
        typeof(ComicMainHeader),
        new PropertyMetadata(null, (d, e) =>
            ((ComicMainHeader)d).OnViewModelChanged(
                (ComicPageViewModel?)e.OldValue,
                (ComicPageViewModel?)e.NewValue
            )
        )
    );

    public ComicMainHeader()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        }

        UpdateBookmarkForeground();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel?.PropertyChanged -= OnViewModelPropertyChanged;
    }

    private void OnViewModelChanged(ComicPageViewModel? oldValue, ComicPageViewModel? newValue)
    {
        oldValue?.PropertyChanged -= OnViewModelPropertyChanged;
        if (newValue is not null)
        {
            newValue.PropertyChanged -= OnViewModelPropertyChanged;
            newValue.PropertyChanged += OnViewModelPropertyChanged;
        }

        UpdateBookmarkForeground();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ComicPageViewModel.IsCurrentChapterBookmarked))
        {
            UpdateBookmarkForeground();
        }
    }

    private void UpdateBookmarkForeground()
    {
        if (ViewModel?.IsCurrentChapterBookmarked == true)
        {
            BookmarkIcon.SetThemeResourceBinding(
                IconElement.ForegroundProperty,
                "AccentTextFillColorPrimaryBrush"
            );
        }
        else
        {
            BookmarkIcon.ClearValue(IconElement.ForegroundProperty);
        }
    }

    private void OnPageSliderValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (ViewModel is null || sender is not Slider slider)
        {
            return;
        }

        // 仅用户交互拖动或点击时触发跳转，避免滚动回写导致死循环
        if (slider.FocusState != FocusState.Unfocused && Math.Abs(e.NewValue - e.OldValue) >= 1d)
        {
            ViewModel.JumpToImageFromSlider((int)Math.Round(e.NewValue));
        }
    }

    private void OnHeaderSizeChanged(object sender, SizeChangedEventArgs e)
    {
        double width = e.NewSize.Width;
        CenterPanel.Visibility = width >= 620 ? Visibility.Visible : Visibility.Collapsed;

        bool collapseWindowModes = width < 750;
        InlineWindowModePanel.Visibility = collapseWindowModes
            ? Visibility.Collapsed
            : Visibility.Visible;
        Visibility overflowVis = collapseWindowModes ? Visibility.Visible : Visibility.Collapsed;
        OverflowCompactOverlayItem.Visibility = overflowVis;
        OverflowFullWindowItem.Visibility = overflowVis;
        OverflowFullScreenItem.Visibility = overflowVis;
        OverflowModeSeparator.Visibility = overflowVis;
    }
}
