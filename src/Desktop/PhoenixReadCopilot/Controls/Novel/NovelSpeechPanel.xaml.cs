using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Converters;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Services;
using PhoenixReadCopilot.ViewModels.View;
using PhoenixReadCopilot.Windows;

namespace PhoenixReadCopilot.Controls.Novel;

/// <summary>
/// 小说页朗读 Flyout 面板（参考小幻阅读 Old SpeechSettingPanel，适配红果有声书 API 与本项目规范）.
/// </summary>
internal sealed partial class NovelSpeechPanel : UserControl
{
    private readonly IAudiobookPlaybackService _playback =
        Ioc.Default.GetRequiredService<IAudiobookPlaybackService>();
    private readonly INavigationService _navigationService =
        Ioc.Default.GetRequiredService<INavigationService>();

    private bool _isAttached;
    private bool _isSyncingControls = true;
    private bool _isDraggingSlider;
    private IReadOnlyList<AudiobookToneOption> _loadedTones = [];
    private string _toneLoadedForChapterId = string.Empty;

    public NovelPageViewModel? ViewModel
    {
        get => (NovelPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(NovelPageViewModel),
        typeof(NovelSpeechPanel),
        new PropertyMetadata(null)
    );

    public NovelSpeechPanel()
    {
        InitializeComponent();
        ProgressSlider.AddHandler(
            PointerPressedEvent,
            new PointerEventHandler(OnSliderPointerPressed),
            handledEventsToo: true
        );
        ProgressSlider.AddHandler(
            PointerReleasedEvent,
            new PointerEventHandler(OnSliderPointerReleased),
            handledEventsToo: true
        );
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!_isAttached)
        {
            _isAttached = true;
            _playback.StateChanged += OnPlaybackChanged;
            _playback.PositionChanged += OnPlaybackPositionChanged;
            _playback.TonesChanged += OnPlaybackTonesChanged;
            _playback.SessionClosed += OnPlaybackChanged;
        }

        RefreshVisuals();
        _ = EnsureTonesLoadedAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _isSyncingControls = true;
        if (_isAttached)
        {
            _isAttached = false;
            _playback.StateChanged -= OnPlaybackChanged;
            _playback.PositionChanged -= OnPlaybackPositionChanged;
            _playback.TonesChanged -= OnPlaybackTonesChanged;
            _playback.SessionClosed -= OnPlaybackChanged;
        }
    }

    private bool IsPlayingCurrentNovel() =>
        _playback.HasActiveSession
        && ViewModel is { NovelId.Length: > 0 } vm
        && (
            string.Equals(_playback.ReadAlongNovelId, vm.NovelId, StringComparison.Ordinal)
            || string.Equals(_playback.PlaybackBookId, vm.NovelId, StringComparison.Ordinal)
            || string.Equals(_playback.SourceAudiobookId, vm.NovelId, StringComparison.Ordinal)
        );

    private void OnPlaybackChanged(object? sender, EventArgs e) => RefreshVisuals();

    private void OnPlaybackTonesChanged(object? sender, EventArgs e)
    {
        if (IsPlayingCurrentNovel())
        {
            _loadedTones = _playback.AvailableTones;
            RebuildToneButtons();
        }
    }

    private void OnPlaybackPositionChanged(object? sender, EventArgs e)
    {
        if (!IsPlayingCurrentNovel() || _isDraggingSlider)
        {
            return;
        }

        double dur = _playback.Duration.TotalSeconds;
        ProgressSlider.Maximum = dur > 0 ? dur : 1d;
        ProgressSlider.Value = _playback.Position.TotalSeconds;
        TimeText.Text =
            $"{Converter.AudiobookDurationText(_playback.Position)} / {Converter.AudiobookDurationText(_playback.Duration)}";
    }

    private void RefreshVisuals()
    {
        bool active = IsPlayingCurrentNovel();
        StartButton.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
        TransportCard.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        StopButton.IsEnabled = _playback.HasActiveSession;

        PlayPauseIcon.Symbol = _playback.IsPlaying
            ? FluentIcons.Common.Symbol.Pause
            : FluentIcons.Common.Symbol.Play;
        BufferingRing.IsActive = _playback.IsBuffering;
        BufferingRing.Visibility = _playback.IsBuffering
            ? Visibility.Visible
            : Visibility.Collapsed;

        _isSyncingControls = true;
        try
        {
            SpeedSlider.Value = Math.Clamp(_playback.Speed, 0.5d, 3.0d);
            VolumeSlider.Value = Math.Clamp(_playback.Volume, 0, 100);
            AutoNextToggle.IsOn = _playback.AutoPlayNextChapter;
        }
        finally
        {
            _isSyncingControls = false;
        }

        CurrentToneText.Text = active ? _playback.CurrentToneTitle : string.Empty;
        if (active)
        {
            OnPlaybackPositionChanged(this, EventArgs.Empty);
            _loadedTones = _playback.AvailableTones;
            RebuildToneButtons();
        }
    }

    private async Task EnsureTonesLoadedAsync()
    {
        if (IsPlayingCurrentNovel() && _playback.AvailableTones.Count > 0)
        {
            _loadedTones = _playback.AvailableTones;
            RebuildToneButtons();
            return;
        }

        string? chapterId = ViewModel?.CurrentChapterId;
        if (
            string.IsNullOrWhiteSpace(chapterId)
            || string.Equals(_toneLoadedForChapterId, chapterId, StringComparison.Ordinal)
        )
        {
            return;
        }

        _toneLoadedForChapterId = chapterId;
        IReadOnlyList<AudiobookToneOption> tones = await _playback.LoadTonesForChapterAsync(
            chapterId
        );
        _loadedTones = tones;
        RebuildToneButtons();
    }

    private void RebuildToneButtons()
    {
        ToneListPanel.Children.Clear();
        Style? itemStyle = Application.Current.Resources.TryGetValue(
            "SideSelectableItemStyle",
            out object? styleObj
        )
            ? styleObj as Style
            : null;

        foreach (AudiobookToneOption tone in _loadedTones)
        {
            bool selected = IsPlayingCurrentNovel() && _playback.CurrentToneId == tone.ToneId;
            SelectableButton btn = new()
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                MinWidth = 0,
                MinHeight = 0,
                BorderThickness = new Thickness(0),
                IsSelected = selected,
                Style = itemStyle,
                Content = new TextBlock
                {
                    Name = "TemplateContent",
                    Margin = new Thickness(12, 10, 12, 10),
                    FontSize = 13,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    MaxLines = 1,
                    Text = tone.Title,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                },
            };
            btn.SetThemeResourceBinding(
                Control.BackgroundProperty,
                "CardBackgroundFillColorDefaultBrush"
            );
            RevealFocusPanel.SetAttachToPanel(btn, ToneRevealFocusPanel);

            AudiobookToneOption captured = tone;
            btn.Click += async (_, _) =>
            {
                if (IsPlayingCurrentNovel())
                {
                    await _playback.SwitchToneAsync(captured);
                }
                else if (ViewModel?.GetPlaybackContext() is { } ctx)
                {
                    await _playback.StartFromNovelAsync(
                        ctx.Details,
                        ctx.Chapter,
                        captured.ToneId,
                        ctx.IsIncognito
                    );
                }

                ToneExpander.IsExpanded = false;
                RefreshVisuals();
            };
            ToneListPanel.Children.Add(btn);
        }

        if (!IsPlayingCurrentNovel() && _loadedTones.Count > 0)
        {
            CurrentToneText.Text = _loadedTones[0].Title;
        }
    }

    private async void OnStartFromChapterClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel?.GetPlaybackContext() is not { } ctx)
        {
            return;
        }

        int? toneId = _loadedTones.Count > 0 ? _loadedTones[0].ToneId : null;
        await _playback.StartFromNovelAsync(ctx.Details, ctx.Chapter, toneId, ctx.IsIncognito);
        RefreshVisuals();
    }

    private void OnPlayPauseClick(object sender, RoutedEventArgs e) =>
        _ = _playback.TogglePlayPauseAsync();

    private void OnRewindClick(object sender, RoutedEventArgs e) =>
        _ = _playback.SeekRelativeAsync(-15);

    private void OnForwardClick(object sender, RoutedEventArgs e) =>
        _ = _playback.SeekRelativeAsync(15);

    private void OnStopClick(object sender, RoutedEventArgs e) => _ = _playback.StopAndClearAsync();

    private void OnOpenAudiobookPageClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        string targetId = IsPlayingCurrentNovel() ? _playback.SourceAudiobookId : ViewModel.NovelId;
        if (string.IsNullOrWhiteSpace(targetId))
        {
            return;
        }

        // 防套娃：若返回栈前帧已经是同一本 AudiobookPage，直接 GoBack
        if (
            !ViewModel.IsSeparateWindow
            && _navigationService is NavigationService navService
            && navService.OverlayFrame?.BackStack.LastOrDefault() is { } prev
            && prev.SourcePageType == typeof(AudiobookPage)
            && prev.Parameter is AudiobookNavigationArgs prevArgs
            && string.Equals(prevArgs.AudiobookId, targetId, StringComparison.Ordinal)
        )
        {
            _navigationService.GoBack();
            return;
        }

        AudiobookNavigationArgs args = IsPlayingCurrentNovel()
            ? new AudiobookNavigationArgs(
                _playback.SourceAudiobookId,
                _playback.BookTitle,
                _playback.CoverUri,
                _playback.Details?.Audiobook,
                _playback.RelatedNovelId,
                IsIncognito: _playback.IsIncognito,
                PreferAiMode: _playback.IsAiMode,
                AutoStartPlayback: true,
                LocalEntry: _playback.LocalEntry
            )
            : new AudiobookNavigationArgs(
                ViewModel.NovelId,
                ViewModel.BookTitle,
                ViewModel.DetailSection.CoverUri,
                Audiobook: null,
                RelatedNovelId: ViewModel.NovelId,
                InitialChapterId: ViewModel.CurrentChapterId,
                IsIncognito: ViewModel.IsIncognito,
                PreferAiMode: true,
                AutoStartPlayback: false
            );

        if (ViewModel.IsSeparateWindow)
        {
            new AudiobookWindow().OpenAudiobook(args);
        }
        else
        {
            _navigationService.NavigateToOver(typeof(AudiobookPage), args);
        }
    }

    private void OnSliderPointerPressed(object sender, PointerRoutedEventArgs e) =>
        _isDraggingSlider = true;

    private void OnSliderValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isDraggingSlider)
        {
            TimeText.Text =
                $"{Converter.AudiobookDurationText(TimeSpan.FromSeconds(e.NewValue))} / {Converter.AudiobookDurationText(_playback.Duration)}";
        }
    }

    private void OnSliderPointerReleased(object sender, PointerRoutedEventArgs e) =>
        CompleteSeekDrag();

    private void OnSliderPointerCaptureLost(object sender, PointerRoutedEventArgs e) =>
        CompleteSeekDrag();

    private void CompleteSeekDrag()
    {
        if (!_isDraggingSlider)
        {
            return;
        }

        _isDraggingSlider = false;
        _ = _playback.SeekAsync(TimeSpan.FromSeconds(Math.Max(0d, ProgressSlider.Value)));
    }

    private void OnSpeedValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_isSyncingControls)
        {
            _ = _playback.SetSpeedAsync(e.NewValue);
        }
    }

    private void OnVolumeValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_isSyncingControls)
        {
            _ = _playback.SetVolumeAsync((int)Math.Round(e.NewValue));
        }
    }

    private void OnAutoNextToggled(object sender, RoutedEventArgs e)
    {
        if (!_isSyncingControls)
        {
            _playback.SetAutoPlayNextChapter(AutoNextToggle.IsOn);
        }
    }
}
