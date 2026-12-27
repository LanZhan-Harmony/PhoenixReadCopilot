using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Novel;

/// <summary>
/// 小说阅读器设置浮层面板.
/// </summary>
internal sealed partial class NovelSettingsPanel : UserControl
{
    public NovelSettingsViewModel? ViewModel
    {
        get => (NovelSettingsViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(NovelSettingsViewModel),
        typeof(NovelSettingsPanel),
        new PropertyMetadata(null)
    );

    public NovelSettingsPanel()
    {
        InitializeComponent();
    }

    private void OnTabSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FontPanel is null || LayoutPanel is null || ThemePanel is null || ReadPanel is null)
        {
            return;
        }

        int idx = TabSelector.SelectedIndex;
        FontPanel.Visibility = idx == 0 ? Visibility.Visible : Visibility.Collapsed;
        LayoutPanel.Visibility = idx == 1 ? Visibility.Visible : Visibility.Collapsed;
        ThemePanel.Visibility = idx == 2 ? Visibility.Visible : Visibility.Collapsed;
        ReadPanel.Visibility = idx == 3 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnThemePresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: NovelThemePreset preset } && ViewModel is not null)
        {
            ViewModel.SelectThemePresetCommand.Execute(preset);
        }
    }
}
