using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Audiobook;

internal sealed partial class AudiobookDownloadButton : UserControl
{
    public AudiobookInfoSectionViewModel? ViewModel
    {
        get => (AudiobookInfoSectionViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(AudiobookInfoSectionViewModel),
        typeof(AudiobookDownloadButton),
        new PropertyMetadata(null)
    );

    public AudiobookDownloadButton()
    {
        InitializeComponent();
    }

    private void OnBtnClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        DownloadFlyout.Items.Clear();

        if (!string.IsNullOrWhiteSpace(ViewModel.DownloadToneLabel))
        {
            DownloadFlyout.Items.Add(
                new MenuFlyoutItem
                {
                    MinWidth = ActualWidth,
                    Text = string.Format(
                        Strings.Resources.AudiobookDownloadCurrentToneFormat,
                        ViewModel.DownloadToneLabel
                    ),
                    IsEnabled = false,
                }
            );
            DownloadFlyout.Items.Add(new MenuFlyoutSeparator());
        }

        MenuFlyoutItem currentItem = new()
        {
            MinWidth = ActualWidth,
            Text = Strings.Resources.AudiobookDownloadCurrentChapter,
            Command = ViewModel.DownloadCurrentChapterCommand,
        };
        MenuFlyoutItem allItem = new()
        {
            MinWidth = ActualWidth,
            Text = Strings.Resources.AudiobookDownloadAllChapters,
            Command = ViewModel.DownloadAllChaptersCommand,
        };
        MenuFlyoutItem selectItem = new()
        {
            MinWidth = ActualWidth,
            Text = Strings.Resources.AudiobookDownloadSelectedChapters,
        };
        selectItem.Click += (_, _) =>
        {
            SelectionBox.Text = string.Empty;
            SelectionTip.IsOpen = true;
        };
        MenuFlyoutItem coverItem = new()
        {
            MinWidth = ActualWidth,
            Text = Strings.Resources.AudiobookDownloadCover,
            Command = ViewModel.DownloadCoverCommand,
        };

        DownloadFlyout.Items.Add(currentItem);
        DownloadFlyout.Items.Add(allItem);
        DownloadFlyout.Items.Add(selectItem);
        DownloadFlyout.Items.Add(new MenuFlyoutSeparator());
        DownloadFlyout.Items.Add(coverItem);
    }

    private void OnSelectionSubmitted(
        AutoSuggestBox sender,
        AutoSuggestBoxQuerySubmittedEventArgs args
    )
    {
        SelectionTip.IsOpen = false;
        string text = args.QueryText?.Trim() ?? string.Empty;
        if (ViewModel is not null && text.Length > 0)
        {
            ViewModel.DownloadSelectedRangeCommand.Execute(text);
        }
    }
}
