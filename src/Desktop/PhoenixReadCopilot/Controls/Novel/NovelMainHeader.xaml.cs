using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Novel;

/// <summary>
/// 小说阅读器顶部栏.
/// </summary>
internal sealed partial class NovelMainHeader : UserControl
{
    public NovelPageViewModel? ViewModel
    {
        get => (NovelPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(NovelPageViewModel),
        typeof(NovelMainHeader),
        new PropertyMetadata(null, (d, e) =>
            ((NovelMainHeader)d).OnViewModelChanged(
                (NovelPageViewModel?)e.OldValue,
                (NovelPageViewModel?)e.NewValue
            )
        )
    );

    public NovelMainHeader()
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

    private void OnViewModelChanged(NovelPageViewModel? oldValue, NovelPageViewModel? newValue)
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
        if (e.PropertyName == nameof(NovelPageViewModel.IsCurrentChapterBookmarked))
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
