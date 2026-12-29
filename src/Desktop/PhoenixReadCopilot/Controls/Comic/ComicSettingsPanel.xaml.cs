using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Comic;

/// <summary>
/// 漫画阅读设置面板.
/// </summary>
internal sealed partial class ComicSettingsPanel : UserControl
{
    public ComicSettingsViewModel? ViewModel
    {
        get => (ComicSettingsViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(ComicSettingsViewModel),
        typeof(ComicSettingsPanel),
        new PropertyMetadata(null)
    );

    public ComicSettingsPanel()
    {
        InitializeComponent();
    }

    private void OnTabSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DisplayPanel is null || ReadPanel is null)
        {
            return;
        }

        int index = TabSelector.SelectedIndex;
        DisplayPanel.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        ReadPanel.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnCanvasThemePresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ComicCanvasTheme preset } && ViewModel is not null)
        {
            ViewModel.SelectCanvasThemePresetCommand.Execute(preset);
        }
    }
}
