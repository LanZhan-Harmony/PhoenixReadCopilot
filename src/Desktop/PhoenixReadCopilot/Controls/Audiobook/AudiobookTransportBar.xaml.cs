using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Audiobook;

internal sealed partial class AudiobookTransportBar : UserControl
{
    private const double ModeInlineThreshold = 860d;
    private const double CompactThreshold = 580d;
    private bool _isDragging;

    public AudiobookPageViewModel? ViewModel
    {
        get => (AudiobookPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(AudiobookPageViewModel),
        typeof(AudiobookTransportBar),
        new PropertyMetadata(null)
    );

    public AudiobookTransportBar()
    {
        InitializeComponent();
        ProgressSlider.AddHandler(
            PointerPressedEvent,
            new PointerEventHandler(OnSliderPointerPressed),
            handledEventsToo: true
        );
        ProgressSlider.AddHandler(
            PointerReleasedEvent,
            new PointerEventHandler(OnSliderPointerReleased),
            handledEventsToo: true
        );
    }

    public void SetCompactLayout(bool isCompact)
    {
        RewindButton.Visibility = isCompact ? Visibility.Collapsed : Visibility.Visible;
        ForwardButton.Visibility = isCompact ? Visibility.Collapsed : Visibility.Visible;
        InfoButton.Visibility = isCompact ? Visibility.Collapsed : Visibility.Visible;
        SettingsButton.Visibility = isCompact ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnBarSizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool showInlineModes = e.NewSize.Width >= ModeInlineThreshold;
        bool isCompact = e.NewSize.Width < CompactThreshold;

        InlineWindowModePanel.Visibility =
            showInlineModes && !isCompact ? Visibility.Visible : Visibility.Collapsed;
        Visibility overflowVis =
            showInlineModes && !isCompact ? Visibility.Collapsed : Visibility.Visible;
        OverflowCompactOverlayItem.Visibility = overflowVis;
        OverflowFullWindowItem.Visibility = overflowVis;
        OverflowFullScreenItem.Visibility = overflowVis;
        OverflowModeSeparator.Visibility = overflowVis;

        InfoButton.Visibility = isCompact ? Visibility.Collapsed : Visibility.Visible;
        RewindButton.Visibility = isCompact ? Visibility.Collapsed : Visibility.Visible;
        ForwardButton.Visibility = isCompact ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnSliderPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _isDragging = true;
        ViewModel?.BeginSeekDrag();
    }

    private void OnSliderValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isDragging)
        {
            ViewModel?.UpdateSeekDragPreview(e.NewValue);
        }
    }

    private void OnSliderPointerReleased(object sender, PointerRoutedEventArgs e) => CompleteDrag();

    private void OnSliderPointerCaptureLost(object sender, PointerRoutedEventArgs e) =>
        CompleteDrag();

    private void CompleteDrag()
    {
        if (!_isDragging)
        {
            return;
        }

        _isDragging = false;
        if (ViewModel is { } vm)
        {
            _ = vm.EndSeekDragAsync(ProgressSlider.Value);
        }
    }
}
