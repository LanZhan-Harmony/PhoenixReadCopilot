using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.ViewModels.Items;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.ComicDiscover;

/// <summary>
/// 漫画发现页侧边栏主体（平铺纯文字 SelectableButton）.
/// </summary>
internal sealed partial class ComicDiscoverSideBody : UserControl
{
    /// <summary>
    /// 视图模型.
    /// </summary>
    public ComicDiscoverPageViewModel? ViewModel
    {
        get => (ComicDiscoverPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(ComicDiscoverPageViewModel),
        typeof(ComicDiscoverSideBody),
        new PropertyMetadata(null)
    );

    public ComicDiscoverSideBody()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            ViewModel.SectionInitialized -= OnSectionInitialized;
            ViewModel.SectionInitialized += OnSectionInitialized;
        }

        CheckSectionSelection();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel?.SectionInitialized -= OnSectionInitialized;
    }

    private void OnSectionInitialized(object? sender, EventArgs e) => CheckSectionSelection();

    private void OnSectionButtonClick(object sender, RoutedEventArgs e)
    {
        if (
            sender is FrameworkElement { DataContext: ComicDiscoverSectionItemViewModel item }
            && ViewModel is not null
        )
        {
            _ = ViewModel.SelectSectionAsync(item);
            CheckSectionSelection();
        }
    }

    private void SectionRepeater_ElementPrepared(
        ItemsRepeater sender,
        ItemsRepeaterElementPreparedEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, SectionRevealFocusPanel);
            if (element is SelectableButton button)
            {
                button.IsSelected = Equals(button.DataContext, ViewModel?.SelectedSection);
            }
        }
    }

    private void SectionRepeater_ElementClearing(
        ItemsRepeater sender,
        ItemsRepeaterElementClearingEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, null);
        }
    }

    private void CheckSectionSelection()
    {
        if (ViewModel is null)
        {
            return;
        }

        SelectableButton.SyncRepeaterSelection(SectionRepeater, ViewModel.Sections.Count, data =>
            Equals(data, ViewModel.SelectedSection)
        );
    }
}
