using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.ViewModels.Items;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Player;

/// <summary>
/// 视频播放器格式按钮.
/// </summary>
internal sealed partial class VideoPlayerFormatButton : UserControl
{
    public VideoPlayerMediaViewModel? ViewModel
    {
        get => (VideoPlayerMediaViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(VideoPlayerMediaViewModel),
        typeof(VideoPlayerFormatButton),
        new PropertyMetadata(null)
    );

    public VideoPlayerFormatButton()
    {
        InitializeComponent();
    }

    private void OnFlyoutOpened(object sender, object e) => UpdateSelection();

    private void OnFormatButtonClick(object sender, RoutedEventArgs e)
    {
        if (
            ViewModel is null
            || sender is not FrameworkElement { DataContext: PlayerFormatItemViewModel format }
        )
        {
            return;
        }

        if (!IsFormatSelected(format))
        {
            _ = ViewModel.ChangeFormatAsync(format);
            UpdateSelection();
        }
    }

    private void FormatRepeater_ElementPrepared(
        ItemsRepeater sender,
        ItemsRepeaterElementPreparedEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, FormatRevealFocusPanel);
            if (element is SelectableButton button)
            {
                button.IsSelected = IsFormatSelected(
                    button.DataContext as PlayerFormatItemViewModel
                );
            }
        }
    }

    private void FormatRepeater_ElementClearing(
        ItemsRepeater sender,
        ItemsRepeaterElementClearingEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, null);
        }
    }

    private void UpdateSelection()
    {
        if (ViewModel?.Formats is null)
        {
            return;
        }

        SelectableButton.SyncRepeaterSelection(FormatRepeater, ViewModel.Formats.Count, data =>
            IsFormatSelected(data as PlayerFormatItemViewModel)
        );
    }

    private bool IsFormatSelected(PlayerFormatItemViewModel? format)
    {
        if (format is null || ViewModel?.SelectedFormat is null)
        {
            return false;
        }

        return Equals(format, ViewModel.SelectedFormat)
            || (
                format.Data.Quality == ViewModel.SelectedFormat.Data.Quality
                && format.PlaybackMedia?.Url == ViewModel.SelectedFormat.PlaybackMedia?.Url
            );
    }
}
