using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Helpers.Animations;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Audiobook;

internal sealed partial class AudiobookCatalogSection : UserControl
{
    private AudiobookCatalogSectionViewModel? _attachedVm;

    public AudiobookCatalogSectionViewModel? ViewModel
    {
        get => (AudiobookCatalogSectionViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(AudiobookCatalogSectionViewModel),
        typeof(AudiobookCatalogSection),
        new PropertyMetadata(null, (d, e) =>
            ((AudiobookCatalogSection)d).AttachViewModel(
                e.NewValue as AudiobookCatalogSectionViewModel
            )
        )
    );

    public AudiobookCatalogSection()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => AttachViewModel(ViewModel);

    private void OnUnloaded(object sender, RoutedEventArgs e) => DetachViewModel();

    private void AttachViewModel(AudiobookCatalogSectionViewModel? vm)
    {
        if (ReferenceEquals(_attachedVm, vm))
        {
            return;
        }

        DetachViewModel();
        _attachedVm = vm;
        if (_attachedVm is not null)
        {
            _attachedVm.LocateRequested += OnLocateRequested;
        }
    }

    private void DetachViewModel()
    {
        if (_attachedVm is not null)
        {
            _attachedVm.LocateRequested -= OnLocateRequested;
            _attachedVm = null;
        }
    }

    private void OnLocateRequested(object? sender, int index)
    {
        if (index < 0 || index >= CatalogRepeater.ItemsSourceView?.Count)
        {
            return;
        }

        UIElement? elem = CatalogRepeater.GetOrCreateElement(index);
        elem?.StartBringIntoView(
            new BringIntoViewOptions { VerticalAlignmentRatio = 0.35, AnimationDesired = true }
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
