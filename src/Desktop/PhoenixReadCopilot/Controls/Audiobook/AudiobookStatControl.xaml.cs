using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Audiobook;

internal sealed partial class AudiobookStatControl : UserControl
{
    public AudiobookInfoSectionViewModel? ViewModel
    {
        get => (AudiobookInfoSectionViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(AudiobookInfoSectionViewModel),
        typeof(AudiobookStatControl),
        new PropertyMetadata(null)
    );

    public AudiobookStatControl()
    {
        InitializeComponent();
    }
}
