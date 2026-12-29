using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Services;

namespace PhoenixReadCopilot.Controls.Audiobook;

/// <summary>
/// 挂载在 MainTitleBar.RightHeader（Pinner 左侧）的有声听书紧凑迷你播控胶囊.
/// </summary>
internal sealed partial class AudiobookMiniPlayerBar : UserControl
{
    private readonly IAudiobookPlaybackService _playback =
        Ioc.Default.GetRequiredService<IAudiobookPlaybackService>();
    private readonly INavigationService _navigationService =
        Ioc.Default.GetRequiredService<INavigationService>();

    private bool _isCollapsed;
    private bool _isCompact;
    private bool _isSuppressedByHostPage;
    private bool _isAttached;

    public AudiobookMiniPlayerBar()
    {
        InitializeComponent();
    }

    public void SetCompactMode(bool isCompact)
    {
        if (_isCompact == isCompact)
        {
            return;
        }

        _isCompact = isCompact;
        TitleText.Visibility = isCompact ? Visibility.Collapsed : Visibility.Visible;
        OpenPageButton.Padding = isCompact ? new Thickness(2, 0, 2, 0) : new Thickness(2, 0, 6, 0);
    }

    public void SetSuppressedByHostPage(bool suppressed)
    {
        _isSuppressedByHostPage = suppressed;
        UpdateVisibility();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!_isAttached)
        {
            _isAttached = true;
            _playback.StateChanged += OnPlaybackChanged;
            _playback.PositionChanged += OnPlaybackPositionChanged;
            _playback.SessionClosed += OnPlaybackChanged;
        }

        RefreshVisuals();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_isAttached)
        {
            _isAttached = false;
            _playback.StateChanged -= OnPlaybackChanged;
            _playback.PositionChanged -= OnPlaybackPositionChanged;
            _playback.SessionClosed -= OnPlaybackChanged;
        }
    }

    private void OnPlaybackChanged(object? sender, EventArgs e) => RefreshVisuals();

    private void OnPlaybackPositionChanged(object? sender, EventArgs e)
    {
        MiniProgressBar.Value = _playback.ProgressPercent;
    }

    private void RefreshVisuals()
    {
        UpdateVisibility();
        if (!_playback.HasActiveSession)
        {
            return;
        }

        ExpandedCover.Source = _playback.CoverUri;
        CollapsedCover.Source = _playback.CoverUri;
        string displayTitle = !string.IsNullOrWhiteSpace(_playback.CurrentChapterTitle)
            ? _playback.CurrentChapterTitle
            : _playback.BookTitle;
        TitleText.Text = displayTitle;
        string tip =
            !string.IsNullOrWhiteSpace(_playback.BookTitle)
            && !string.Equals(displayTitle, _playback.BookTitle, StringComparison.Ordinal)
                ? $"{_playback.BookTitle} · {displayTitle}"
                : displayTitle;
        ToolTipService.SetToolTip(OpenPageButton, tip);
        ToolTipService.SetToolTip(CollapsedBadge, tip);
        MiniProgressBar.Value = _playback.ProgressPercent;

        FluentIcons.Common.Symbol symbol = _playback.IsPlaying
            ? FluentIcons.Common.Symbol.Pause
            : FluentIcons.Common.Symbol.Play;
        PlayPauseIcon.Symbol = symbol;
        BufferingRing.IsActive = _playback.IsBuffering;
        BufferingRing.Visibility = _playback.IsBuffering
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void UpdateVisibility()
    {
        bool show = _playback.HasActiveSession && !_isSuppressedByHostPage;
        Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ExpandedCard.Visibility = _isCollapsed ? Visibility.Collapsed : Visibility.Visible;
        CollapsedBadge.Visibility = _isCollapsed ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnOpenPageClick(object sender, RoutedEventArgs e)
    {
        if (!_playback.HasActiveSession || string.IsNullOrWhiteSpace(_playback.SourceAudiobookId))
        {
            return;
        }

        if (
            _navigationService is NavigationService navService
            && navService.OverlayFrame?.BackStack.LastOrDefault() is { } prev
            && prev.SourcePageType == typeof(AudiobookPage)
            && prev.Parameter is AudiobookNavigationArgs prevArgs
            && string.Equals(
                prevArgs.AudiobookId,
                _playback.SourceAudiobookId,
                StringComparison.Ordinal
            )
        )
        {
            _navigationService.GoBack();
            return;
        }

        AudiobookNavigationArgs args = new(
            _playback.SourceAudiobookId,
            _playback.BookTitle,
            _playback.CoverUri,
            _playback.Details?.Audiobook,
            _playback.RelatedNovelId,
            IsIncognito: _playback.IsIncognito,
            PreferAiMode: _playback.IsAiMode
                && string.Equals(
                    _playback.SourceAudiobookId,
                    _playback.RelatedNovelId,
                    StringComparison.Ordinal
                ),
            AutoStartPlayback: true,
            LocalEntry: _playback.LocalEntry
        );
        _navigationService.NavigateToOver(typeof(AudiobookPage), args);
    }

    private void OnPlayPauseClick(object sender, RoutedEventArgs e) =>
        _ = _playback.TogglePlayPauseAsync();

    private void OnToggleCollapseClick(object sender, RoutedEventArgs e)
    {
        _isCollapsed = !_isCollapsed;
        RefreshVisuals();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) =>
        _ = _playback.StopAndClearAsync();
}
