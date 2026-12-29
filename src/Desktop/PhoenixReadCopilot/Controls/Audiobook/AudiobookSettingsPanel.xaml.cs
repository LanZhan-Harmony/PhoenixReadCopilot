using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Audiobook;

internal sealed partial class AudiobookSettingsPanel : UserControl
{
    public AudiobookPageViewModel? ViewModel
    {
        get => (AudiobookPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(AudiobookPageViewModel),
        typeof(AudiobookSettingsPanel),
        new PropertyMetadata(null)
    );

    public AudiobookSettingsPanel()
    {
        InitializeComponent();
    }
}
