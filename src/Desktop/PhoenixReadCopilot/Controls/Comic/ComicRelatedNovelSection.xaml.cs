using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Helpers.Animations;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Comic;

/// <summary>
/// 漫画相关原著小说列表分区控件.
/// </summary>
internal sealed partial class ComicRelatedNovelSection : UserControl
{
    public ComicRelatedNovelSectionViewModel? ViewModel
    {
        get => (ComicRelatedNovelSectionViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(ComicRelatedNovelSectionViewModel),
        typeof(ComicRelatedNovelSection),
        new PropertyMetadata(null)
    );

    public ComicRelatedNovelSection()
    {
        InitializeComponent();
    }

    private void OnElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, GridViewRevealFocusPanel);
            CoverImage.Reload(element);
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
            RevealFocusPanel.SetAttachToPanel(element, null);
            CoverImage.Clear(element);
        }
    }
}
