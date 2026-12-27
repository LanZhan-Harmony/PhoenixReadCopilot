using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Helpers.Animations;
using PhoenixReadCopilot.ViewModels.Items;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Novel;

/// <summary>
/// 小说目录分区控件.
/// </summary>
internal sealed partial class NovelCatalogSection : UserControl
{
    public NovelCatalogSectionViewModel? ViewModel
    {
        get => (NovelCatalogSectionViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(NovelCatalogSectionViewModel),
        typeof(NovelCatalogSection),
        new PropertyMetadata(null, (d, e) =>
            ((NovelCatalogSection)d).OnViewModelChanged(
                (NovelCatalogSectionViewModel?)e.OldValue,
                (NovelCatalogSectionViewModel?)e.NewValue
            )
        )
    );

    public NovelCatalogSection()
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
        NovelCatalogSectionViewModel? oldValue,
        NovelCatalogSectionViewModel? newValue
    )
    {
        oldValue?.LocateRequested -= OnLocateRequested;
        if (newValue is not null)
        {
            newValue.LocateRequested += OnLocateRequested;
        }
    }

    private void OnLocateRequested(object? sender, NovelChapterItemViewModel target)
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
