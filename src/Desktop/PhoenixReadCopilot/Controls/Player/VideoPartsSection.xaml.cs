using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.ViewModels.Items;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Player;

/// <summary>
/// 播放器选集区域.
/// </summary>
internal sealed partial class VideoPartsSection : UserControl
{
    public VideoPlayerPartSectionDetailViewModel? ViewModel
    {
        get => (VideoPlayerPartSectionDetailViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(VideoPlayerPartSectionDetailViewModel),
        typeof(VideoPartsSection),
        new PropertyMetadata(null, (d, e) =>
            ((VideoPartsSection)d).OnViewModelChanged(
                (VideoPlayerPartSectionDetailViewModel?)e.OldValue,
                (VideoPlayerPartSectionDetailViewModel?)e.NewValue
            )
        )
    );

    public VideoPartsSection()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        ViewModel.SyncPartSelection();
        ScrollToCurrentAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel?.PartChanged -= OnPartChanged;
    }

    private void OnViewModelChanged(
        VideoPlayerPartSectionDetailViewModel? oldValue,
        VideoPlayerPartSectionDetailViewModel? newValue
    )
    {
        oldValue?.PartChanged -= OnPartChanged;

        if (newValue is null)
        {
            return;
        }

        newValue.PartChanged += OnPartChanged;
        newValue.SyncPartSelection();
        ScrollToCurrentAsync();
    }

    private void OnPartButtonClick(object sender, RoutedEventArgs e)
    {
        if (
            IsLoaded
            && ViewModel is not null
            && sender is FrameworkElement { DataContext: PlayerPartItem part }
            && part != ViewModel.SelectedPart
        )
        {
            ViewModel.SelectPart(part);
        }
    }

    private void PartsRepeater_ElementPrepared(
        ItemsRepeater sender,
        ItemsRepeaterElementPreparedEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, PartsRevealFocusPanel);
        }
    }

    private void PartsRepeater_ElementClearing(
        ItemsRepeater sender,
        ItemsRepeaterElementClearingEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, null);
        }
    }

    private void OnPartChanged(object? sender, EventArgs e) => ScrollToCurrentAsync();

    private async void ScrollToCurrentAsync()
    {
        if (ViewModel is { SelectedPart: { } part })
        {
            int index = ViewModel.Parts.IndexOf(part);
            if (index >= 0)
            {
                await Task.Delay(200);
                try
                {
                    if (PartsRepeater.GetOrCreateElement(index) is FrameworkElement element)
                    {
                        element.StartBringIntoView(
                            new BringIntoViewOptions { AnimationDesired = true }
                        );
                    }
                }
                catch { }
            }
        }
    }
}
