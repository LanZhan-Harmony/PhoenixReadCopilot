using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Comic;

/// <summary>
/// 漫画页右栏顶部 Tab 选择器.
/// </summary>
internal sealed partial class ComicSideHeader : UserControl
{
    private bool _isUpdatingItems;

    public ComicPageViewModel? ViewModel
    {
        get => (ComicPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(ComicPageViewModel),
        typeof(ComicSideHeader),
        new PropertyMetadata(null, (d, e) =>
            ((ComicSideHeader)d).OnViewModelChanged(
                (ComicPageViewModel?)e.OldValue,
                (ComicPageViewModel?)e.NewValue
            )
        )
    );

    public ComicSideHeader()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        InitializeTabs();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel?.SectionInitialized -= OnSectionInitialized;
    }

    private void OnViewModelChanged(ComicPageViewModel? oldValue, ComicPageViewModel? newValue)
    {
        oldValue?.SectionInitialized -= OnSectionInitialized;
        if (newValue is not null)
        {
            newValue.SectionInitialized += OnSectionInitialized;
        }

        InitializeTabs();
    }

    private void OnSectionInitialized(object? sender, EventArgs e) => InitializeTabs();

    private void OnSelectorChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (
            !_isUpdatingItems
            && ViewModel is not null
            && sender.SelectedItem?.Tag is IComicSectionViewModel section
        )
        {
            ViewModel.SelectSection(section);
        }
    }

    private void InitializeTabs()
    {
        _isUpdatingItems = true;
        try
        {
            Selector.Items.Clear();
            if (ViewModel is null)
            {
                return;
            }

            foreach (IComicSectionViewModel section in ViewModel.Sections)
            {
                Selector.Items.Add(new SelectorBarItem { Text = section.Title, Tag = section });
            }

            Selector.SelectedItem = Selector.Items.FirstOrDefault(p =>
                p.Tag == ViewModel.SelectedSection
            );
        }
        finally
        {
            _isUpdatingItems = false;
        }
    }
}
