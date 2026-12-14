using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Core.Models.Subtitle;
using PhoenixReadCopilot.ViewModels.Core;

namespace PhoenixReadCopilot.Controls.Player;

/// <summary>
/// 字幕按钮.
/// </summary>
internal sealed partial class SubtitleButton : UserControl
{
    public SubtitleViewModel? ViewModel
    {
        get => (SubtitleViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(SubtitleViewModel),
        typeof(SubtitleButton),
        new PropertyMetadata(null)
    );

    public SubtitleButton()
    {
        InitializeComponent();
    }

    private void OnMetaButtonClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null || sender is not FrameworkElement { DataContext: SubtitleMeta meta })
        {
            return;
        }

        if (ViewModel.SelectedMeta != meta)
        {
            _ = ViewModel.ChangeSubtitleAsync(meta);
        }
        else
        {
            ViewModel.DeselectSubtitle();
        }

        UpdateSelection();
    }

    private void SubtitleRepeater_ElementPrepared(
        ItemsRepeater sender,
        ItemsRepeaterElementPreparedEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, SubtitleRevealFocusPanel);
            if (element is SelectableButton button)
            {
                button.IsSelected = Equals(button.DataContext, ViewModel?.SelectedMeta);
            }
        }
    }

    private void SubtitleRepeater_ElementClearing(
        ItemsRepeater sender,
        ItemsRepeaterElementClearingEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, null);
        }
    }

    private void OnFlyoutOpened(object sender, object e) => UpdateSelection();

    private void UpdateSelection()
    {
        if (ViewModel?.Metas is null)
        {
            return;
        }

        SelectableButton.SyncRepeaterSelection(
            SubtitleRepeater,
            ViewModel.Metas.Count,
            data => Equals(data, ViewModel.SelectedMeta)
        );
    }
}
