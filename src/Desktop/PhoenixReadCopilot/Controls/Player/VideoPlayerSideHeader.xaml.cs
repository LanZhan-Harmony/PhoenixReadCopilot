using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Contracts.ViewModels;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Player;

/// <summary>
/// 视频播放页侧边栏头部.
/// </summary>
internal sealed partial class VideoPlayerSideHeader : UserControl
{
    public VideoPlayerSectionsViewModel? ViewModel
    {
        get => (VideoPlayerSectionsViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(VideoPlayerSectionsViewModel),
        typeof(VideoPlayerSideHeader),
        new PropertyMetadata(null, (d, e) =>
            ((VideoPlayerSideHeader)d).OnViewModelChanged(
                (VideoPlayerSectionsViewModel?)e.OldValue,
                (VideoPlayerSectionsViewModel?)e.NewValue
            )
        )
    );

    public VideoPlayerSideHeader()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        InitializeChildPartitions();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel?.SectionInitialized -= OnViewModelSectionInitialized;
    }

    private void OnViewModelChanged(
        VideoPlayerSectionsViewModel? oldValue,
        VideoPlayerSectionsViewModel? newValue
    )
    {
        oldValue?.SectionInitialized -= OnViewModelSectionInitialized;

        if (newValue is null)
        {
            return;
        }

        newValue.SectionInitialized += OnViewModelSectionInitialized;
        InitializeChildPartitions();
    }

    private void OnViewModelSectionInitialized(object? sender, EventArgs e) =>
        InitializeChildPartitions();

    private bool _isUpdatingItems;

    private void OnSelectorChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (
            !_isUpdatingItems
            && ViewModel is not null
            && sender.SelectedItem?.Tag is IPlayerSectionDetailViewModel item
        )
        {
            ViewModel.SelectSection(item);
        }
    }

    private void InitializeChildPartitions()
    {
        _isUpdatingItems = true;
        try
        {
            Selector.Items.Clear();
            if (ViewModel is null)
            {
                return;
            }

            if (ViewModel.Sections is not null)
            {
                foreach (IPlayerSectionDetailViewModel item in ViewModel.Sections)
                {
                    Selector.Items.Add(
                        new SelectorBarItem() { Text = item.Title ?? string.Empty, Tag = item }
                    );
                }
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
