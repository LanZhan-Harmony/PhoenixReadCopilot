using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Novel;

/// <summary>
/// 小说页右栏顶部 Tab 选择器.
/// </summary>
internal sealed partial class NovelSideHeader : UserControl
{
    private bool _isUpdatingItems;

    public NovelPageViewModel? ViewModel
    {
        get => (NovelPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(NovelPageViewModel),
        typeof(NovelSideHeader),
        new PropertyMetadata(null, (d, e) =>
            ((NovelSideHeader)d).OnViewModelChanged(
                (NovelPageViewModel?)e.OldValue,
                (NovelPageViewModel?)e.NewValue
            )
        )
    );

    public NovelSideHeader()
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

    private void OnViewModelChanged(NovelPageViewModel? oldValue, NovelPageViewModel? newValue)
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
            && sender.SelectedItem?.Tag is INovelSectionViewModel section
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

            foreach (INovelSectionViewModel section in ViewModel.Sections)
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
