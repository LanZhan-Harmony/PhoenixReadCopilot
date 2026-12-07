using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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

        UpdateSelection();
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
        UpdateSelection();
        ScrollToCurrentAsync();
    }

    private void OnPartSelectionChanged(ItemsView sender, ItemsViewSelectionChangedEventArgs args)
    {
        if (
            IsLoaded
            && ViewModel is not null
            && sender.SelectedItem is PlayerPartItem part
            && part != ViewModel.SelectedPart
        )
        {
            ViewModel.SelectPart(part);
        }
    }

    private void OnPartChanged(object? sender, EventArgs e) => UpdateSelection();

    private void UpdateSelection()
    {
        if (ViewModel is { SelectedPart: { } part })
        {
            int index = ViewModel.Parts.IndexOf(part);
            if (index >= 0)
            {
                View.Select(index);
            }
        }
    }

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
                    View.StartBringItemIntoView(
                        index,
                        new BringIntoViewOptions { AnimationDesired = true }
                    );
                }
                catch { }
            }
        }
    }
}
