using System.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using FluentIcons.Common;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Novel;

/// <summary>
/// 小说阅读器顶部栏.
/// </summary>
internal sealed partial class NovelMainHeader : UserControl
{
    private readonly IAudiobookPlaybackService _audiobookPlayback =
        Ioc.Default.GetRequiredService<IAudiobookPlaybackService>();
    private bool _playbackAttached;

    public NovelPageViewModel? ViewModel
    {
        get => (NovelPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(NovelPageViewModel),
        typeof(NovelMainHeader),
        new PropertyMetadata(null, (d, e) =>
            ((NovelMainHeader)d).OnViewModelChanged(
                (NovelPageViewModel?)e.OldValue,
                (NovelPageViewModel?)e.NewValue
            )
        )
    );

    public NovelMainHeader()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        }

        if (!_playbackAttached)
        {
            _playbackAttached = true;
            _audiobookPlayback.StateChanged += OnAudiobookStateChanged;
            _audiobookPlayback.SessionClosed += OnAudiobookStateChanged;
        }

        UpdateBookmarkForeground();
        UpdateReadAloudForeground();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel?.PropertyChanged -= OnViewModelPropertyChanged;
        if (_playbackAttached)
        {
            _playbackAttached = false;
            _audiobookPlayback.StateChanged -= OnAudiobookStateChanged;
            _audiobookPlayback.SessionClosed -= OnAudiobookStateChanged;
        }
    }

    private void OnViewModelChanged(NovelPageViewModel? oldValue, NovelPageViewModel? newValue)
    {
        oldValue?.PropertyChanged -= OnViewModelPropertyChanged;
        if (newValue is not null)
        {
            newValue.PropertyChanged -= OnViewModelPropertyChanged;
            newValue.PropertyChanged += OnViewModelPropertyChanged;
        }

        UpdateBookmarkForeground();
        UpdateReadAloudForeground();
    }

    private void OnAudiobookStateChanged(object? sender, EventArgs e) =>
        UpdateReadAloudForeground();

    private void UpdateReadAloudForeground()
    {
        bool active =
            _audiobookPlayback.HasActiveSession
            && ViewModel is { NovelId.Length: > 0 } vm
            && (
                string.Equals(
                    _audiobookPlayback.ReadAlongNovelId,
                    vm.NovelId,
                    StringComparison.Ordinal
                )
                || string.Equals(
                    _audiobookPlayback.PlaybackBookId,
                    vm.NovelId,
                    StringComparison.Ordinal
                )
                || string.Equals(
                    _audiobookPlayback.SourceAudiobookId,
                    vm.NovelId,
                    StringComparison.Ordinal
                )
            );
        if (active)
        {
            ReadAloudIcon.IconVariant = IconVariant.Filled;
            ReadAloudIcon.SetThemeResourceBinding(
                IconElement.ForegroundProperty,
                "AccentTextFillColorPrimaryBrush"
            );
        }
        else
        {
            ReadAloudIcon.IconVariant = IconVariant.Regular;
            ReadAloudIcon.ClearValue(IconElement.ForegroundProperty);
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NovelPageViewModel.IsCurrentChapterBookmarked))
        {
            UpdateBookmarkForeground();
        }
    }

    private void UpdateBookmarkForeground()
    {
        if (ViewModel?.IsCurrentChapterBookmarked == true)
        {
            BookmarkIcon.SetThemeResourceBinding(
                IconElement.ForegroundProperty,
                "AccentTextFillColorPrimaryBrush"
            );
        }
        else
        {
            BookmarkIcon.ClearValue(IconElement.ForegroundProperty);
        }
    }

    private void OnHeaderSizeChanged(object sender, SizeChangedEventArgs e)
    {
        double width = e.NewSize.Width;
        CenterPanel.Visibility = width >= 620 ? Visibility.Visible : Visibility.Collapsed;

        bool collapseWindowModes = width < 750;
        InlineWindowModePanel.Visibility = collapseWindowModes
            ? Visibility.Collapsed
            : Visibility.Visible;
        Visibility overflowVis = collapseWindowModes ? Visibility.Visible : Visibility.Collapsed;
        OverflowCompactOverlayItem.Visibility = overflowVis;
        OverflowFullWindowItem.Visibility = overflowVis;
        OverflowFullScreenItem.Visibility = overflowVis;
        OverflowModeSeparator.Visibility = overflowVis;
    }
}
