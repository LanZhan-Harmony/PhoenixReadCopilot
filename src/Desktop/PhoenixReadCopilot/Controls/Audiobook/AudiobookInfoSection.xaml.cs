using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;
using PhoenixReadCopilot.Windows;

namespace PhoenixReadCopilot.Controls.Audiobook;

internal sealed partial class AudiobookInfoSection : UserControl
{
    public AudiobookInfoSectionViewModel? ViewModel
    {
        get => (AudiobookInfoSectionViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(AudiobookInfoSectionViewModel),
        typeof(AudiobookInfoSection),
        new PropertyMetadata(null)
    );

    public AudiobookInfoSection()
    {
        InitializeComponent();
    }

    private void OnCoverClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel?.CoverUri is { } coverUri)
        {
            new GalleryWindow(coverUri, [coverUri]).Activate();
        }
    }

    private void OnTagButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: string tag } && ViewModel is not null)
        {
            ViewModel.SearchByTagCommand.Execute(tag);
        }
    }
}
