using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Helpers.Animations;
using PhoenixReadCopilot.ViewModels.Items;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Comic;

/// <summary>
/// 漫画目录分区控件（默认展示每话缩略图）.
/// </summary>
internal sealed partial class ComicCatalogSection : UserControl
{
    public ComicCatalogSectionViewModel? ViewModel
    {
        get => (ComicCatalogSectionViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(ComicCatalogSectionViewModel),
        typeof(ComicCatalogSection),
        new PropertyMetadata(null, (d, e) =>
            ((ComicCatalogSection)d).OnViewModelChanged(
                (ComicCatalogSectionViewModel?)e.OldValue,
                (ComicCatalogSectionViewModel?)e.NewValue
            )
        )
    );

    public ComicCatalogSection()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            ViewModel.LocateRequested -= OnLocateRequested;
            ViewModel.LocateRequested += OnLocateRequested;
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel?.LocateRequested -= OnLocateRequested;
    }

    private void OnViewModelChanged(
        ComicCatalogSectionViewModel? oldValue,
        ComicCatalogSectionViewModel? newValue
    )
    {
        oldValue?.LocateRequested -= OnLocateRequested;
        if (newValue is not null)
        {
            newValue.LocateRequested += OnLocateRequested;
        }
    }

    private void OnLocateRequested(object? sender, ComicChapterItemViewModel target)
    {
        if (ViewModel is null)
        {
            return;
        }

        int idx = ViewModel.Items.IndexOf(target);
        if (idx < 0)
        {
            return;
        }

        UIElement element = ChapterRepeater.GetOrCreateElement(idx);
        element.StartBringIntoView(
            new BringIntoViewOptions { AnimationDesired = true, VerticalAlignmentRatio = 0.2 }
        );
    }

    private void OnElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, CatalogRevealFocusPanel);
            CompositionFactory.DisableStandardReposition(element);
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
                CompositionFactory.SetStandardReposition(element)
            );
        }
    }

    private void OnElementClearing(ItemsRepeater sender, ItemsRepeaterElementClearingEventArgs args)
    {
        if (args.Element is FrameworkElement element)
        {
            CompositionFactory.DisableStandardReposition(element);
        }
    }
}
