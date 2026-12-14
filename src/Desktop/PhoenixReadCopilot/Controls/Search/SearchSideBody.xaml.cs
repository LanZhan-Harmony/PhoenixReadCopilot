using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Contracts.ViewModels;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Search;

/// <summary>
/// 搜索侧边栏.
/// </summary>
internal sealed partial class SearchSideBody : UserControl
{
    public SearchPageViewModel? ViewModel
    {
        get => (SearchPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(SearchPageViewModel),
        typeof(SearchSideBody),
        new PropertyMetadata(null)
    );

    public SearchSideBody()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel?.SectionInitialized += OnSectionInitialized;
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
            sender is FrameworkElement { DataContext: ISearchSectionDetailViewModel item }
            && ViewModel is not null
        )
        {
            ViewModel.SelectSection(item);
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
        if (ViewModel is { Sections: { } sections })
        {
            SelectableButton.SyncRepeaterSelection(SectionRepeater, sections.Count, data =>
                Equals(data, ViewModel.SelectedSection)
            );
        }
    }
}
