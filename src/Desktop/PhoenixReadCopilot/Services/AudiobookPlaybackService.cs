using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Mpv.Core;
using Mpv.Core.Enums;
using Mpv.Core.Interop;
using Mpv.Core.Models;
using PhoenixReadApi;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.Windows;
using Windows.Media;
using WinRT.Interop;
using ZLogger;

namespace PhoenixReadCopilot.Services;

/// <summary>
/// 全局单例有声听书播放会话服务实现（无头 libmpv + SMTC + 双轨音色切换 + 时间轴同步高亮）.
/// </summary>
internal sealed class AudiobookPlaybackService : IAudiobookPlaybackService
{
    private const int ProgressReportIntervalMs = 15_000;
    private const int HighlightThrottleMs = 90;

    private readonly IAudiobookService _audiobookService;
    private readonly IAudiobookStoreService _audiobookStore;
    private readonly IAudiobookDownloadService _downloadService;
    private readonly INovelService _novelService;
    private readonly IHistoryService _historyService;
    private readonly ISettingsService _settingsService;
    private readonly ISmtcService _smtcService;
    private readonly IWindowService _windowService;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly ILogger<AudiobookPlaybackService> _logger;

    private readonly SemaphoreSlim _clientGate = new(1, 1);
    private MpvClient? _client;
    private CancellationTokenSource? _loadCts;
    private int _loadGeneration;
    private int _lastHighlightTick;
    private int _lastHighlightIndex = -2;
    private bool _useZeroBasedBodyIndex;
    private long _lastProgressReportTicks;
    private int _lastNonZeroVolume = 100;
    private bool _isDisposed;
    private bool _smtcInitialized;

    private IReadOnlyList<AudiobookChapter> _humanChapters = [];
    private IReadOnlyList<AudiobookChapter> _aiChapters = [];
    private NovelDetails? _cachedNovelDetails;

    public event EventHandler? StateChanged;
    public event EventHandler? PositionChanged;
    public event EventHandler<AudiobookHighlightState?>? HighlightChanged;
    public event EventHandler? TonesChanged;
    public event EventHandler? ChapterChanged;
    public event EventHandler? SessionClosed;
    public event EventHandler? PlaybackStarted;

    public bool HasActiveSession { get; private set; }
    public bool IsPlaying { get; private set; }
    public bool IsPaused { get; private set; } = true;
    public bool IsBuffering { get; private set; }
    public bool IsLoadingChapter { get; private set; }
    public bool IsLocalMode { get; private set; }
    public bool IsIncognito { get; private set; }

    public string SourceAudiobookId { get; private set; } = string.Empty;
    public string SourceNovelId { get; private set; } = string.Empty;
    public string PlaybackBookId { get; private set; } = string.Empty;
    public string ReadAlongNovelId =>
        !string.IsNullOrWhiteSpace(SourceNovelId)
            ? SourceNovelId
            : (IsAiMode ? PlaybackBookId : string.Empty);
    public string BookTitle { get; private set; } = string.Empty;
    public string AuthorName { get; private set; } = string.Empty;
    public Uri? CoverUri { get; private set; }

    public AudiobookDetails? Details { get; private set; }
    public LocalLibraryEntry? LocalEntry { get; private set; }
    public IReadOnlyList<AudiobookChapter> Chapters { get; private set; } = [];
    public int CurrentChapterIndex { get; private set; } = -1;
    public int CurrentChapterNumber =>
        CurrentChapterIndex >= 0 && CurrentChapterIndex < Chapters.Count
            ? Chapters[CurrentChapterIndex].ChapterNumber
            : 0;
    public string CurrentChapterId =>
        CurrentChapterIndex >= 0 && CurrentChapterIndex < Chapters.Count
            ? Chapters[CurrentChapterIndex].Id
            : string.Empty;
    public string CurrentChapterTitle =>
        CurrentChapterIndex >= 0 && CurrentChapterIndex < Chapters.Count
            ? NovelContentParser.FormatChapterDisplayTitle(
                Chapters[CurrentChapterIndex].ChapterNumber,
                Chapters[CurrentChapterIndex].Title
            )
            : string.Empty;

    public IReadOnlyList<AudiobookToneOption> AvailableTones { get; private set; } = [];
    public AudiobookToneOption? CurrentTone { get; private set; }
    public int CurrentToneId { get; private set; }
    public string CurrentToneTitle =>
        CurrentTone?.Title
        ?? (
            CurrentToneId > 0 ? Resources.AudiobookAiVoiceLabel : Resources.AudiobookHumanVoiceLabel
        );
    public bool IsAiMode => CurrentToneId > 0;

    public NovelChapterDocument? CurrentDocument { get; private set; }
    public IReadOnlyList<AudiobookTimepoint> CurrentTimepoints { get; private set; } = [];
    public bool HasTimepoints => CurrentTimepoints.Count > 0;
    public bool CanReadAlong => HasTimepoints && !string.IsNullOrWhiteSpace(ReadAlongNovelId);
    public AudiobookHighlightState? CurrentHighlight { get; private set; }

    public TimeSpan Position { get; private set; }
    public TimeSpan Duration { get; private set; }
    public double ProgressPercent =>
        Duration.TotalMilliseconds > 0
            ? Math.Clamp(Position.TotalMilliseconds * 100d / Duration.TotalMilliseconds, 0d, 100d)
            : 0d;

    public double Speed { get; private set; } = 1.0d;
    public int Volume { get; private set; } = 100;
    public bool IsMuted { get; private set; }
    public bool AutoPlayNextChapter { get; private set; } = true;

    public bool CanPreviousChapter => CurrentChapterIndex > 0;
    public bool CanNextChapter =>
        CurrentChapterIndex >= 0 && CurrentChapterIndex < Chapters.Count - 1;
    public string ErrorMessage { get; private set; } = string.Empty;

    private AudiobookReaderSettings ReaderSettings =>
        _settingsService.Settings.GlobalAudiobookReaderSettings;

    public AudiobookPlaybackService(
        IAudiobookService audiobookService,
        IAudiobookStoreService audiobookStore,
        IAudiobookDownloadService downloadService,
        INovelService novelService,
        IHistoryService historyService,
        ISettingsService settingsService,
        ISmtcService smtcService,
        IWindowService windowService,
        DispatcherQueue dispatcherQueue,
        ILogger<AudiobookPlaybackService> logger
    )
    {
        _audiobookService = audiobookService;
        _audiobookStore = audiobookStore;
        _downloadService = downloadService;
        _novelService = novelService;
        _historyService = historyService;
        _settingsService = settingsService;
        _smtcService = smtcService;
        _windowService = windowService;
        _dispatcherQueue = dispatcherQueue;
        _logger = logger;

        Speed = Math.Clamp(ReaderSettings.PlaybackSpeed, 0.5d, 3.0d);
        Volume = Math.Clamp(ReaderSettings.Volume, 0, 100);
        _lastNonZeroVolume = Volume > 0 ? Volume : 100;
        AutoPlayNextChapter = ReaderSettings.AutoPlayNextChapter;

        _smtcService.PlayPauseRequested += (_, _) => _ = TogglePlayPauseAsync();
        _smtcService.PreviousRequested += (_, _) => _ = PreviousChapterAsync();
        _smtcService.NextRequested += (_, _) => _ = NextChapterAsync();
        _smtcService.SeekRequested += (_, pos) => _ = SeekAsync(pos);
    }

    /// <inheritdoc/>
    public async Task OpenSessionAsync(
        AudiobookNavigationArgs args,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(args);
        if (string.IsNullOrWhiteSpace(args.AudiobookId))
        {
            return;
        }

        string targetId = args.AudiobookId.Trim();
        bool sameBook =
            HasActiveSession
            && string.Equals(SourceAudiobookId, targetId, StringComparison.Ordinal)
            && IsLocalMode == (args.LocalEntry is not null);
        bool explicitJump =
            !string.IsNullOrWhiteSpace(args.InitialChapterId)
            || args.InitialChapterNumber is > 0
            || args.InitialToneId is >= 0
            || args.InitialPositionMs is > 0;

        if (sameBook && !explicitJump)
        {
            return;
        }

        CancelPendingLoad();
        int gen = _loadGeneration;
        CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        _loadCts = cts;
        CancellationToken ct = cts.Token;

        IsLoadingChapter = true;
        ErrorMessage = string.Empty;
        RaiseStateChanged();

        try
        {
            LocalLibraryEntry? localEntry = args.LocalEntry;
            IsLocalMode = localEntry is not null;
            LocalEntry = localEntry;
            IsIncognito = args.IsIncognito;
            SourceAudiobookId = targetId;
            SourceNovelId = args.SourceNovelId?.Trim() ?? string.Empty;
            _cachedNovelDetails = null;
            _humanChapters = [];
            _aiChapters = [];

            if (localEntry is not null)
            {
                await InitializeLocalSessionAsync(args, localEntry, gen, ct);
            }
            else if (args.PreferAiMode && !string.IsNullOrWhiteSpace(SourceNovelId))
            {
                await InitializeAiOnlySessionAsync(args, gen, ct);
            }
            else
            {
                await InitializeOnlineAudiobookSessionAsync(args, gen, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (gen == _loadGeneration)
            {
                _logger.ZLogError(ex, $"打开有声听书会话失败: id={targetId}");
                ErrorMessage = ex.Message;
                IsLoadingChapter = false;
                RaiseStateChanged();
            }
        }
    }

    /// <inheritdoc/>
    public async Task StartFromNovelAsync(
        NovelDetails novelDetails,
        NovelChapter chapter,
        int? toneId = null,
        bool isIncognito = false,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(novelDetails);
        ArgumentNullException.ThrowIfNull(chapter);

        CancelPendingLoad();
        int gen = _loadGeneration;
        CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        _loadCts = cts;
        CancellationToken ct = cts.Token;

        IsLoadingChapter = true;
        ErrorMessage = string.Empty;
        HasActiveSession = true;
        IsLocalMode = false;
        LocalEntry = null;
        IsIncognito = isIncognito;
        SourceAudiobookId = novelDetails.Novel.Id;
        SourceNovelId = novelDetails.Novel.Id;
        PlaybackBookId = novelDetails.Novel.Id;
        BookTitle = !string.IsNullOrWhiteSpace(novelDetails.Novel.Title)
            ? novelDetails.Novel.Title
            : novelDetails.Novel.ShortTitle;
        AuthorName = novelDetails.Novel.Author.Name;
        CoverUri = UriHelper.TryCreateAbsolute(novelDetails.Novel.CoverUrl);
        _cachedNovelDetails = novelDetails;
        _aiChapters = MapNovelChapters(novelDetails.Chapters);
        _humanChapters = [];
        Chapters = _aiChapters;
        Details = BuildSyntheticAudiobookDetails(novelDetails);
        RaiseStateChanged();

        try
        {
            IReadOnlyList<AudiobookToneOption> tones = await LoadTonesForChapterAsync(
                chapter.Id,
                sourceAudiobookId: null,
                sourceAudiobook: null,
                ct
            );
            if (gen != _loadGeneration)
            {
                return;
            }

            AvailableTones = tones;
            TonesChanged?.Invoke(this, EventArgs.Empty);

            int targetToneId = ResolveInitialToneId(
                tones,
                toneId,
                await _audiobookStore.GetPreferredToneIdAsync(SourceAudiobookId, ct),
                preferAi: true
            );
            CurrentToneId = targetToneId;
            CurrentTone = tones.FirstOrDefault(t => t.ToneId == targetToneId)
                ?? tones.FirstOrDefault();

            int idx = FindChapterIndex(Chapters, chapter.Id, chapter.ChapterNumber);
            await PlayChapterCoreAsync(idx >= 0 ? idx : 0, 0, autoPlay: true, gen, ct);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (gen == _loadGeneration)
            {
                _logger.ZLogError(ex, $"从小说页启动朗读失败: novelId={novelDetails.Novel.Id}");
                ErrorMessage = ex.Message;
                IsLoadingChapter = false;
                RaiseStateChanged();
            }
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AudiobookToneOption>> LoadTonesForChapterAsync(
        string chapterId,
        string? sourceAudiobookId = null,
        Audiobook? sourceAudiobook = null,
        CancellationToken cancellationToken = default
    )
    {
        List<AudiobookToneOption> list = [];

        if (!string.IsNullOrWhiteSpace(sourceAudiobookId) && sourceAudiobook is not null)
        {
            bool hasSeparateRelatedNovel =
                !string.IsNullOrWhiteSpace(sourceAudiobook.SourceNovelId)
                && !string.Equals(
                    sourceAudiobook.Id,
                    sourceAudiobook.SourceNovelId,
                    StringComparison.Ordinal
                );
            bool looksLikeHumanBook =
                hasSeparateRelatedNovel
                || sourceAudiobook.ToneIds.Contains(0)
                || !sourceAudiobook.SupportsTextToSpeech;
            if (looksLikeHumanBook)
            {
                string narrator = !string.IsNullOrWhiteSpace(sourceAudiobook.Author.Name)
                    ? sourceAudiobook.Author.Name
                    : Resources.AudiobookHumanVoiceLabel;
                list.Add(
                    new AudiobookToneOption
                    {
                        ToneId = 0,
                        Title = Resources.AudiobookHumanVoiceLabel,
                        Subtitle = narrator,
                        IsHuman = true,
                        DurationMs = (long)sourceAudiobook.Duration.TotalMilliseconds,
                    }
                );
            }
        }

        if (!string.IsNullOrWhiteSpace(chapterId))
        {
            AudiobookChapterTones? chapterTones = await _audiobookService.GetChapterTonesAsync(
                chapterId,
                cancellationToken
            );
            if (chapterTones is not null)
            {
                HashSet<int> seen = [.. list.Select(t => t.ToneId)];
                foreach (AudiobookTone tone in chapterTones.Tones)
                {
                    if (tone.Id <= 0 || !seen.Add(tone.Id))
                    {
                        continue;
                    }

                    list.Add(
                        new AudiobookToneOption
                        {
                            ToneId = tone.Id,
                            Title = tone.Name,
                            Subtitle = FormatToneSubtitle(tone),
                            IsHuman = false,
                            ParentToneId = tone.ParentToneId,
                            Gender = tone.Gender,
                            DurationMs = (long)tone.Duration.TotalMilliseconds,
                            IconUrl = tone.IconUrl,
                        }
                    );
                }
            }
        }

        // 若接口暂未返回 AI 音色但作品标注支持 TTS，按 ToneIds 兜底
        if (sourceAudiobook is { ToneIds.Count: > 0 } && !list.Any(t => !t.IsHuman))
        {
            foreach (int tid in sourceAudiobook.ToneIds.Where(x => x > 0))
            {
                list.Add(
                    new AudiobookToneOption
                    {
                        ToneId = tid,
                        Title = $"AI #{tid}",
                        Subtitle = Resources.AudiobookAiVoiceLabel,
                        IsHuman = false,
                    }
                );
            }
        }

        return list;
    }

    /// <inheritdoc/>
    public async Task PlayChapterAsync(
        int chapterIndex,
        long startPositionMs = 0,
        bool autoPlay = true,
        CancellationToken cancellationToken = default
    )
    {
        if (chapterIndex < 0 || chapterIndex >= Chapters.Count)
        {
            return;
        }

        CancelPendingLoad();
        int gen = _loadGeneration;
        CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        _loadCts = cts;

        try
        {
            await PlayChapterCoreAsync(chapterIndex, startPositionMs, autoPlay, gen, cts.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (gen == _loadGeneration)
            {
                _logger.ZLogError(ex, $"切换有声章节失败: index={chapterIndex}");
                ErrorMessage = ex.Message;
                IsLoadingChapter = false;
                RaiseStateChanged();
            }
        }
    }

    /// <inheritdoc/>
    public async Task SwitchToneAsync(
        AudiobookToneOption tone,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(tone);
        if (
            !HasActiveSession
            || (tone.ToneId == CurrentToneId && CurrentTone?.IsHuman == tone.IsHuman)
        )
        {
            return;
        }

        int prevChapterNumber = CurrentChapterNumber;
        double prevRatio =
            Duration.TotalMilliseconds > 0
                ? Math.Clamp(Position.TotalMilliseconds / Duration.TotalMilliseconds, 0d, 1d)
                : 0d;
        bool wasAi = IsAiMode;
        string prevChapterId = CurrentChapterId;

        CancelPendingLoad();
        int gen = _loadGeneration;
        CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        _loadCts = cts;
        CancellationToken ct = cts.Token;

        IsLoadingChapter = true;
        ErrorMessage = string.Empty;
        RaiseStateChanged();

        try
        {
            if (IsLocalMode && LocalEntry is not null)
            {
                AudiobookDetails localDetails = _downloadService.BuildLocalDetails(
                    LocalEntry,
                    tone.ToneId
                );
                Details = localDetails;
                Chapters = localDetails.Chapters;
                CurrentToneId = tone.ToneId;
                CurrentTone = tone;
                PlaybackBookId = SourceAudiobookId;
                int localIdx = FindChapterIndex(Chapters, prevChapterId, prevChapterNumber);
                await PlayChapterCoreAsync(
                    localIdx >= 0 ? localIdx : 0,
                    0,
                    autoPlay: true,
                    gen,
                    ct
                );
                return;
            }

            bool switchingToAi = !tone.IsHuman && tone.ToneId > 0;
            if (switchingToAi)
            {
                string novelId = !string.IsNullOrWhiteSpace(SourceNovelId)
                    ? SourceNovelId
                    : SourceAudiobookId;
                if (_aiChapters.Count == 0 && !string.IsNullOrWhiteSpace(novelId))
                {
                    _cachedNovelDetails = await _novelService.GetNovelDetailsAsync(
                        novelId,
                        forceRefresh: false,
                        ct
                    );
                    if (gen != _loadGeneration)
                    {
                        return;
                    }

                    _aiChapters = MapNovelChapters(_cachedNovelDetails.Chapters);
                }

                PlaybackBookId = novelId;
                Chapters = _aiChapters.Count > 0 ? _aiChapters : _humanChapters;
            }
            else
            {
                PlaybackBookId = SourceAudiobookId;
                Chapters = _humanChapters.Count > 0 ? _humanChapters : _aiChapters;
            }

            CurrentToneId = tone.ToneId;
            CurrentTone = tone;
            _settingsService.Settings.LastAudiobookToneId = tone.ToneId;
            _ = _audiobookStore.SavePreferredToneIdAsync(SourceAudiobookId, tone.ToneId);
            TonesChanged?.Invoke(this, EventArgs.Empty);

            int targetIdx =
                wasAi && switchingToAi
                    ? FindChapterIndex(Chapters, prevChapterId, prevChapterNumber)
                    : FindChapterIndex(Chapters, null, prevChapterNumber);
            if (targetIdx < 0)
            {
                targetIdx = 0;
            }

            // AI ↔ AI 同源音频可按比例续播；跨真人/AI 目录未必一致，从章首起播
            long startMs =
                wasAi && switchingToAi && tone.DurationMs > 0
                    ? (long)(tone.DurationMs * prevRatio)
                    : 0L;

            await PlayChapterCoreAsync(targetIdx, startMs, autoPlay: true, gen, ct);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (gen == _loadGeneration)
            {
                _logger.ZLogError(ex, $"切换音色失败: toneId={tone.ToneId}");
                ErrorMessage = ex.Message;
                IsLoadingChapter = false;
                RaiseStateChanged();
            }
        }
    }

    /// <inheritdoc/>
    public async Task TogglePlayPauseAsync()
    {
        if (!HasActiveSession)
        {
            return;
        }

        if (IsPaused || !IsPlaying)
        {
            await ResumeAsync();
        }
        else
        {
            await PauseAsync();
        }
    }

    /// <inheritdoc/>
    public async Task PauseAsync()
    {
        if (_client is null || !HasActiveSession)
        {
            return;
        }

        try
        {
            await _client.PauseAsync();
            IsPaused = true;
            IsPlaying = false;
            _smtcService.UpdatePlaybackStatus(MediaPlaybackStatus.Paused);
            RaiseStateChanged();
            _ = ReportProgressSnapshotAsync(force: true);
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"暂停有声书失败");
        }
    }

    /// <inheritdoc/>
    public async Task ResumeAsync()
    {
        if (!HasActiveSession)
        {
            return;
        }

        try
        {
            if (_client is null)
            {
                if (CurrentChapterIndex >= 0)
                {
                    await PlayChapterAsync(
                        CurrentChapterIndex,
                        (long)Position.TotalMilliseconds,
                        autoPlay: true
                    );
                }
                return;
            }

            PlaybackStarted?.Invoke(this, EventArgs.Empty);
            await _client.ResumeAsync();
            IsPaused = false;
            IsPlaying = true;
            _smtcService.UpdatePlaybackStatus(MediaPlaybackStatus.Playing);
            RaiseStateChanged();
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"恢复播放有声书失败");
        }
    }

    /// <inheritdoc/>
    public void PauseIfPlaying()
    {
        if (HasActiveSession && !IsPaused)
        {
            _ = PauseAsync();
        }
    }

    /// <inheritdoc/>
    public async Task SeekAsync(TimeSpan position)
    {
        if (_client is null || !HasActiveSession)
        {
            return;
        }

        double maxSec = Duration.TotalSeconds > 0 ? Duration.TotalSeconds : double.MaxValue;
        double clamped = Math.Clamp(position.TotalSeconds, 0d, maxSec);
        try
        {
            await _client.SetCurrentPositionAsync(clamped);
            Position = TimeSpan.FromSeconds(clamped);
            _smtcService.UpdateTimeline((int)clamped, (int)Duration.TotalSeconds, force: true);
            UpdateHighlightForPosition(Position, force: true);
            PositionChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"Seek 有声书失败: target={clamped}");
        }
    }

    /// <inheritdoc/>
    public Task SeekRelativeAsync(double deltaSeconds) =>
        SeekAsync(Position + TimeSpan.FromSeconds(deltaSeconds));

    /// <inheritdoc/>
    public Task PreviousChapterAsync() =>
        CanPreviousChapter
            ? PlayChapterAsync(CurrentChapterIndex - 1, 0, autoPlay: true)
            : Task.CompletedTask;

    /// <inheritdoc/>
    public Task NextChapterAsync() =>
        CanNextChapter
            ? PlayChapterAsync(CurrentChapterIndex + 1, 0, autoPlay: true)
            : Task.CompletedTask;

    /// <inheritdoc/>
    public async Task SetSpeedAsync(double speed)
    {
        double clamped = Math.Round(Math.Clamp(speed, 0.5d, 3.0d), 2);
        Speed = clamped;
        ReaderSettings.PlaybackSpeed = clamped;
        _ = _settingsService.SaveToDiskAsync();

        if (_client is not null)
        {
            try
            {
                await _client.SetSpeedAsync(clamped);
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"设置音频倍速失败: speed={clamped}");
            }
        }

        RaiseStateChanged();
    }

    /// <inheritdoc/>
    public async Task SetVolumeAsync(int volume)
    {
        int clamped = Math.Clamp(volume, 0, 100);
        Volume = clamped;
        IsMuted = clamped == 0;
        if (clamped > 0)
        {
            _lastNonZeroVolume = clamped;
        }

        ReaderSettings.Volume = clamped;
        _ = _settingsService.SaveToDiskAsync();

        if (_client is not null)
        {
            try
            {
                await _client.SetVolumeAsync(clamped);
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"设置音频音量失败: volume={clamped}");
            }
        }

        RaiseStateChanged();
    }

    /// <inheritdoc/>
    public Task ToggleMuteAsync() =>
        IsMuted
            ? SetVolumeAsync(_lastNonZeroVolume > 0 ? _lastNonZeroVolume : 100)
            : SetVolumeAsync(0);

    /// <inheritdoc/>
    public void SetAutoPlayNextChapter(bool enabled)
    {
        AutoPlayNextChapter = enabled;
        ReaderSettings.AutoPlayNextChapter = enabled;
        _ = _settingsService.SaveToDiskAsync();
        RaiseStateChanged();
    }

    /// <inheritdoc/>
    public async Task StopAndClearAsync()
    {
        CancelPendingLoad();
        if (HasActiveSession)
        {
            await ReportProgressSnapshotAsync(force: true);
        }

        _client?.StopFast();
        _smtcService.Reset();

        HasActiveSession = false;
        IsPlaying = false;
        IsPaused = true;
        IsBuffering = false;
        IsLoadingChapter = false;
        SourceAudiobookId = string.Empty;
        SourceNovelId = string.Empty;
        PlaybackBookId = string.Empty;
        BookTitle = string.Empty;
        AuthorName = string.Empty;
        CoverUri = null;
        Details = null;
        LocalEntry = null;
        Chapters = [];
        _humanChapters = [];
        _aiChapters = [];
        _cachedNovelDetails = null;
        CurrentChapterIndex = -1;
        AvailableTones = [];
        CurrentTone = null;
        CurrentDocument = null;
        CurrentTimepoints = [];
        CurrentHighlight = null;
        _lastHighlightIndex = -2;
        _useZeroBasedBodyIndex = false;
        Position = TimeSpan.Zero;
        Duration = TimeSpan.Zero;
        ErrorMessage = string.Empty;

        HighlightChanged?.Invoke(this, null);
        TonesChanged?.Invoke(this, EventArgs.Empty);
        SessionClosed?.Invoke(this, EventArgs.Empty);
        RaiseStateChanged();
    }

    private async Task InitializeLocalSessionAsync(
        AudiobookNavigationArgs args,
        LocalLibraryEntry localEntry,
        int gen,
        CancellationToken ct
    )
    {
        IReadOnlyList<int> downloadedTones = _downloadService.GetDownloadedToneIds(localEntry);
        int targetTone =
            args.InitialToneId is { } initTone && downloadedTones.Contains(initTone)
                ? initTone
                : (downloadedTones.Count > 0 ? downloadedTones[0] : 0);

        AudiobookDetails localDetails = _downloadService.BuildLocalDetails(localEntry, targetTone);
        if (gen != _loadGeneration)
        {
            return;
        }

        Details = localDetails;
        BookTitle = localDetails.Audiobook.Title;
        AuthorName = localDetails.Audiobook.Author.Name;
        CoverUri = UriHelper.TryCreateAbsolute(localEntry.CoverPath);
        _humanChapters = localDetails.Chapters;
        Chapters = localDetails.Chapters;
        PlaybackBookId = SourceAudiobookId;
        HasActiveSession = true;

        List<AudiobookToneOption> tones = [];
        foreach (int tid in downloadedTones)
        {
            string? title = localEntry
                .AvailableItems.FirstOrDefault(e =>
                    (e.ToneId >= 0 ? e.ToneId : 0) == tid && !string.IsNullOrWhiteSpace(e.ToneTitle)
                )
                ?.ToneTitle;
            tones.Add(
                new AudiobookToneOption
                {
                    ToneId = tid,
                    Title = !string.IsNullOrWhiteSpace(title)
                        ? title
                        : (tid == 0 ? Resources.AudiobookHumanVoiceLabel : $"AI #{tid}"),
                    Subtitle = Resources.LocalBadge,
                    IsHuman = tid == 0,
                }
            );
        }

        AvailableTones = tones;
        CurrentToneId = targetTone;
        CurrentTone = tones.FirstOrDefault(t => t.ToneId == targetTone);
        TonesChanged?.Invoke(this, EventArgs.Empty);

        AudiobookListeningProgress? saved = await _audiobookStore.GetProgressAsync(
            SourceAudiobookId,
            ct
        );
        (int idx, long startMs) = ResolveLocalPlaybackTarget(args, saved);
        await PlayChapterCoreAsync(idx >= 0 ? idx : 0, startMs, args.AutoStartPlayback, gen, ct);
    }

    private async Task InitializeAiOnlySessionAsync(
        AudiobookNavigationArgs args,
        int gen,
        CancellationToken ct
    )
    {
        NovelDetails novelDetails = await _novelService.GetNovelDetailsAsync(
            SourceNovelId,
            forceRefresh: false,
            ct
        );
        if (gen != _loadGeneration)
        {
            return;
        }

        _cachedNovelDetails = novelDetails;
        Details = BuildSyntheticAudiobookDetails(novelDetails);
        BookTitle = Details.Audiobook.Title;
        AuthorName = Details.Audiobook.Author.Name;
        CoverUri = UriHelper.TryCreateAbsolute(Details.Audiobook.CoverUrl);
        _aiChapters = MapNovelChapters(novelDetails.Chapters);
        Chapters = _aiChapters;
        PlaybackBookId = novelDetails.Novel.Id;
        HasActiveSession = true;

        AudiobookListeningProgress? saved = await _audiobookStore.GetProgressAsync(
            SourceAudiobookId,
            ct
        );
        (int idx, long startMs) = await ResolveOnlinePlaybackTargetAsync(args, saved, ct);
        if (gen != _loadGeneration)
        {
            return;
        }

        IReadOnlyList<AudiobookToneOption> tones = await LoadTonesForChapterAsync(
            Chapters.Count > 0 ? Chapters[idx].Id : string.Empty,
            sourceAudiobookId: null,
            sourceAudiobook: null,
            ct
        );
        if (gen != _loadGeneration)
        {
            return;
        }

        AvailableTones = tones;
        int? preferred = await _audiobookStore.GetPreferredToneIdAsync(SourceAudiobookId, ct);
        int targetToneId = ResolveInitialToneId(
            tones,
            args.InitialToneId,
            preferred,
            preferAi: true
        );
        CurrentToneId = targetToneId;
        CurrentTone = tones.FirstOrDefault(t => t.ToneId == targetToneId) ?? tones.FirstOrDefault();
        TonesChanged?.Invoke(this, EventArgs.Empty);

        await PlayChapterCoreAsync(idx, startMs, args.AutoStartPlayback, gen, ct);
    }

    private async Task InitializeOnlineAudiobookSessionAsync(
        AudiobookNavigationArgs args,
        int gen,
        CancellationToken ct
    )
    {
        AudiobookDetails details = await _audiobookService.GetAudiobookDetailsAsync(
            SourceAudiobookId,
            forceRefresh: false,
            ct
        );
        if (gen != _loadGeneration)
        {
            return;
        }

        Details = details;
        Audiobook ab = details.Audiobook;
        BookTitle = !string.IsNullOrWhiteSpace(ab.Title) ? ab.Title : args.Title;
        AuthorName = ab.Author.Name;
        CoverUri = UriHelper.TryCreateAbsolute(ab.CoverUrl) ?? args.CoverUri;
        if (!string.IsNullOrWhiteSpace(ab.SourceNovelId))
        {
            SourceNovelId = ab.SourceNovelId;
        }

        _humanChapters = details.Chapters;
        Chapters = details.Chapters;
        PlaybackBookId = SourceAudiobookId;
        HasActiveSession = true;

        AudiobookListeningProgress? saved = await _audiobookStore.GetProgressAsync(
            SourceAudiobookId,
            ct
        );

        // 若有关联原著，优先通过原著章节拉取完整的 AI 音色元数据
        string toneSeedChapterId = Chapters.Count > 0 ? Chapters[0].Id : string.Empty;
        if (!string.IsNullOrWhiteSpace(SourceNovelId))
        {
            try
            {
                _cachedNovelDetails = await _novelService.GetNovelDetailsAsync(
                    SourceNovelId,
                    forceRefresh: false,
                    ct
                );
                _aiChapters = MapNovelChapters(_cachedNovelDetails.Chapters);
                if (_aiChapters.Count > 0)
                {
                    toneSeedChapterId = _aiChapters[0].Id;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.ZLogWarning(ex, $"加载关联原著章节失败: novelId={SourceNovelId}");
            }
        }

        IReadOnlyList<AudiobookToneOption> tones = await LoadTonesForChapterAsync(
            toneSeedChapterId,
            SourceAudiobookId,
            ab,
            ct
        );
        if (gen != _loadGeneration)
        {
            return;
        }

        AvailableTones = tones;
        int? preferred = await _audiobookStore.GetPreferredToneIdAsync(SourceAudiobookId, ct);
        bool preferAi =
            ab.SupportsTextToSpeech
            && !ab.ToneIds.Contains(0)
            && (
                string.IsNullOrWhiteSpace(ab.SourceNovelId)
                || string.Equals(ab.Id, ab.SourceNovelId, StringComparison.Ordinal)
            );
        int targetToneId = ResolveInitialToneId(tones, args.InitialToneId, preferred, preferAi);
        CurrentToneId = targetToneId;
        CurrentTone = tones.FirstOrDefault(t => t.ToneId == targetToneId) ?? tones.FirstOrDefault();
        TonesChanged?.Invoke(this, EventArgs.Empty);
        _logger.ZLogInformation(
            $"有声书音色解析 id={SourceAudiobookId} related={SourceNovelId} tts={ab.SupportsTextToSpeech} rawTones={string.Join(",", ab.ToneIds)} resolved={tones.Count} chosen={targetToneId}"
        );

        if (targetToneId > 0 && !string.IsNullOrWhiteSpace(SourceNovelId) && _aiChapters.Count > 0)
        {
            PlaybackBookId = SourceNovelId;
            Chapters = _aiChapters;
        }

        (int idx, long startMs) = await ResolveOnlinePlaybackTargetAsync(args, saved, ct);
        if (gen != _loadGeneration)
        {
            return;
        }

        await PlayChapterCoreAsync(idx, startMs, args.AutoStartPlayback, gen, ct);
    }

    private (int Index, long StartMs) ResolveLocalPlaybackTarget(
        AudiobookNavigationArgs args,
        AudiobookListeningProgress? saved
    )
    {
        if (
            !args.PreferSavedProgress
            && (
                !string.IsNullOrWhiteSpace(args.InitialChapterId)
                || args.InitialChapterNumber is > 0
            )
        )
        {
            int explicitIdx = FindChapterIndex(
                Chapters,
                args.InitialChapterId,
                args.InitialChapterNumber
            );
            if (explicitIdx >= 0)
            {
                long explicitMs = args.InitialPositionMs
                    ?? (
                        saved is not null
                        && string.Equals(
                            saved.ChapterId,
                            Chapters[explicitIdx].Id,
                            StringComparison.Ordinal
                        )
                            ? saved.CurrentPositionMs
                            : 0L
                    );
                return (explicitIdx, explicitMs);
            }
        }

        if (saved is not null)
        {
            int savedIdx = FindChapterIndex(Chapters, saved.ChapterId, saved.ChapterNumber);
            if (savedIdx >= 0)
            {
                long ms = args.InitialPositionMs ?? Math.Max(0L, saved.CurrentPositionMs);
                return (savedIdx, ms);
            }
        }

        int fallbackIdx = FindChapterIndex(
            Chapters,
            args.InitialChapterId,
            args.InitialChapterNumber
        );
        return (fallbackIdx >= 0 ? fallbackIdx : 0, args.InitialPositionMs ?? 0L);
    }

    private async Task<(int Index, long StartMs)> ResolveOnlinePlaybackTargetAsync(
        AudiobookNavigationArgs args,
        AudiobookListeningProgress? saved,
        CancellationToken ct
    )
    {
        if (
            !args.PreferSavedProgress
            && (
                !string.IsNullOrWhiteSpace(args.InitialChapterId)
                || args.InitialChapterNumber is > 0
            )
        )
        {
            int explicitIdx = FindChapterIndex(
                Chapters,
                args.InitialChapterId,
                args.InitialChapterNumber
            );
            if (explicitIdx >= 0)
            {
                long explicitMs = args.InitialPositionMs
                    ?? (
                        saved is not null
                        && string.Equals(
                            saved.ChapterId,
                            Chapters[explicitIdx].Id,
                            StringComparison.Ordinal
                        )
                            ? saved.CurrentPositionMs
                            : 0L
                    );
                return (explicitIdx, explicitMs);
            }
        }

        string queryBookId = !string.IsNullOrWhiteSpace(PlaybackBookId)
            ? PlaybackBookId
            : SourceAudiobookId;
        ProgressRecord? remote = await _historyService.GetAudiobookProgressAsync(queryBookId, ct);
        if (
            remote is null
            && !string.IsNullOrWhiteSpace(SourceAudiobookId)
            && !string.Equals(queryBookId, SourceAudiobookId, StringComparison.Ordinal)
        )
        {
            remote = await _historyService.GetAudiobookProgressAsync(SourceAudiobookId, ct);
        }

        bool preferRemote =
            remote is not null
            && (!string.IsNullOrWhiteSpace(remote.ChapterId) || remote.ChapterNumber > 0)
            && (
                saved is null || remote.UpdatedAtUnixMilliseconds > saved.UpdatedAtUnixMilliseconds
            );

        if (preferRemote)
        {
            int remoteIdx = FindChapterIndex(Chapters, remote!.ChapterId, remote.ChapterNumber);
            if (remoteIdx >= 0)
            {
                bool savedSameChapter =
                    saved is not null
                    && string.Equals(
                        saved.ChapterId,
                        Chapters[remoteIdx].Id,
                        StringComparison.Ordinal
                    );
                long remoteMs = args.InitialPositionMs
                    ?? (
                        remote.CurrentPositionMs > 0
                            ? remote.CurrentPositionMs
                            : (savedSameChapter ? Math.Max(0L, saved!.CurrentPositionMs) : 0L)
                    );
                return (remoteIdx, remoteMs);
            }
        }

        if (saved is not null)
        {
            int savedIdx = FindChapterIndex(Chapters, saved.ChapterId, saved.ChapterNumber);
            if (savedIdx >= 0)
            {
                return (savedIdx, args.InitialPositionMs ?? Math.Max(0L, saved.CurrentPositionMs));
            }
        }

        if (remote is not null)
        {
            int remoteIdx = FindChapterIndex(Chapters, remote.ChapterId, remote.ChapterNumber);
            if (remoteIdx >= 0)
            {
                return (
                    remoteIdx,
                    args.InitialPositionMs ?? Math.Max(0L, remote.CurrentPositionMs)
                );
            }
        }

        int fallbackIdx = FindChapterIndex(
            Chapters,
            args.InitialChapterId,
            args.InitialChapterNumber
        );
        return (fallbackIdx >= 0 ? fallbackIdx : 0, args.InitialPositionMs ?? 0L);
    }

    private async Task PlayChapterCoreAsync(
        int chapterIndex,
        long startPositionMs,
        bool autoPlay,
        int gen,
        CancellationToken ct
    )
    {
        if (chapterIndex < 0 || chapterIndex >= Chapters.Count)
        {
            IsLoadingChapter = false;
            RaiseStateChanged();
            return;
        }

        IsLoadingChapter = true;
        ErrorMessage = string.Empty;
        CurrentChapterIndex = chapterIndex;
        AudiobookChapter chapter = Chapters[chapterIndex];
        CurrentDocument = null;
        CurrentTimepoints = [];
        CurrentHighlight = null;
        _lastHighlightIndex = -2;
        _useZeroBasedBodyIndex = false;
        Position = TimeSpan.FromMilliseconds(Math.Max(0, startPositionMs));
        Duration = TimeSpan.Zero;
        HighlightChanged?.Invoke(this, null);
        ChapterChanged?.Invoke(this, EventArgs.Empty);
        RaiseStateChanged();

        string mediaUrl;
        string? decryptionKey = null;
        IReadOnlyList<AudiobookTimepoint> timepoints = [];
        NovelChapterContent? localContent = null;

        if (IsLocalMode && LocalEntry is not null)
        {
            LocalItemMetadata? ep = LocalEntry.AvailableItems.FirstOrDefault(e =>
                (e.ToneId == CurrentToneId || e.ToneId < 0)
                && string.Equals(e.ItemId, chapter.Id, StringComparison.Ordinal)
            );
            if (ep is null)
            {
                throw new FileNotFoundException("未找到本地音频文件.");
            }

            mediaUrl = _downloadService.ResolveLocalAudioPath(LocalEntry, ep.FileName);
            Duration = TimeSpan.FromMilliseconds(Math.Max(0, ep.DurationMs));

            AudiobookChapterLocalManifest? manifest =
                await _downloadService.TryLoadLocalChapterManifestAsync(
                    LocalEntry,
                    CurrentToneId,
                    chapter.Id,
                    ct
                );
            if (manifest is not null)
            {
                timepoints = manifest.Timepoints;
                localContent = manifest.ChapterContent;
                if (manifest.DurationMs > 0)
                {
                    Duration = TimeSpan.FromMilliseconds(manifest.DurationMs);
                }
            }
        }
        else
        {
            (AudiobookMedia media, chapter, string bookId) =
                await ResolveOnlineMediaWithToneFallbackAsync(chapter, ct);
            timepoints = await _audiobookService.GetTimepointsAsync(
                bookId,
                chapter.Id,
                CurrentToneId,
                ct
            );

            mediaUrl = !string.IsNullOrWhiteSpace(media.Url) ? media.Url : media.BackupUrl;
            decryptionKey =
                media.IsEncrypted && !string.IsNullOrWhiteSpace(media.DecryptionKey)
                    ? media.DecryptionKey
                    : null;
            if (media.Duration > TimeSpan.Zero)
            {
                Duration = media.Duration;
            }
        }

        if (gen != _loadGeneration)
        {
            return;
        }

        CurrentTimepoints = timepoints;

        // 无论真人还是 AI，只要返回了时间轴就拉取章节正文渲染同步高亮
        if (timepoints.Count > 0)
        {
            await LoadSubtitleDocumentAsync(chapter, timepoints, localContent, gen, ct);
        }

        if (gen != _loadGeneration)
        {
            return;
        }

        MpvClient client = await EnsureClientAsync(ct);
        if (gen != _loadGeneration)
        {
            return;
        }

        if (autoPlay)
        {
            PlaybackStarted?.Invoke(this, EventArgs.Empty);
        }

        await client.PlayAsync(
            mediaUrl,
            new MpvPlayOptions
            {
                DecryptionKey = decryptionKey,
                StartPosition = startPositionMs > 0 ? startPositionMs / 1000d : null,
                InitialVolume = Volume,
                InitialSpeed = Speed,
                StartPaused = !autoPlay,
            }
        );

        IsLoadingChapter = false;
        IsPaused = !autoPlay;
        IsPlaying = autoPlay;
        UpdateSmtcMetadata();
        UpdateHighlightForPosition(Position, force: true);
        RaiseStateChanged();
    }

    private async Task<(
        AudiobookMedia Media,
        AudiobookChapter Chapter,
        string BookId
    )> ResolveOnlineMediaWithToneFallbackAsync(AudiobookChapter chapter, CancellationToken ct)
    {
        HashSet<int> triedTones = [];
        string bookId = !string.IsNullOrWhiteSpace(PlaybackBookId)
            ? PlaybackBookId
            : SourceAudiobookId;

        while (true)
        {
            triedTones.Add(CurrentToneId);
            try
            {
                AudiobookMedia media = await _audiobookService.ResolveMediaAsync(
                    bookId,
                    chapter.Id,
                    CurrentToneId,
                    ct
                );
                return (media, chapter, bookId);
            }
            catch (PhoenixReadApiProviderException ex)
                when (string.Equals(ex.ProviderCode, "101019", StringComparison.Ordinal))
            {
                int rejectedTone = CurrentToneId;
                _logger.ZLogWarning(
                    $"服务端拒绝音色 NO_THIS_TONE(101019): bookId={bookId}, chapterId={chapter.Id}, toneId={rejectedTone}"
                );
                AvailableTones = [.. AvailableTones.Where(t => t.ToneId != rejectedTone)];
                AudiobookToneOption? fallback = AvailableTones.FirstOrDefault(t =>
                    !triedTones.Contains(t.ToneId) && !t.IsHuman
                ) ?? AvailableTones.FirstOrDefault(t => !triedTones.Contains(t.ToneId));
                if (fallback is null)
                {
                    TonesChanged?.Invoke(this, EventArgs.Empty);
                    throw;
                }

                CurrentToneId = fallback.ToneId;
                CurrentTone = fallback;
                if (
                    fallback.ToneId > 0
                    && !string.IsNullOrWhiteSpace(SourceNovelId)
                    && _aiChapters.Count > 0
                )
                {
                    PlaybackBookId = SourceNovelId;
                    bookId = SourceNovelId;
                    Chapters = _aiChapters;
                    int mappedIdx = FindChapterIndex(Chapters, null, chapter.ChapterNumber);
                    if (mappedIdx >= 0)
                    {
                        CurrentChapterIndex = mappedIdx;
                        chapter = Chapters[mappedIdx];
                    }
                }

                TonesChanged?.Invoke(this, EventArgs.Empty);
                ChapterChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private async Task LoadSubtitleDocumentAsync(
        AudiobookChapter chapter,
        IReadOnlyList<AudiobookTimepoint> timepoints,
        NovelChapterContent? localContent,
        int gen,
        CancellationToken ct
    )
    {
        try
        {
            NovelChapterContent? content = localContent;
            if (content is null && !IsLocalMode)
            {
                string novelBookId = !string.IsNullOrWhiteSpace(ReadAlongNovelId)
                    ? ReadAlongNovelId
                    : PlaybackBookId;
                content = await _novelService.GetChapterContentAsync(novelBookId, chapter.Id, ct);
            }

            if (content is not null && gen == _loadGeneration)
            {
                CurrentDocument = NovelContentParser.Parse(
                    content,
                    new NovelChapter
                    {
                        Id = chapter.Id,
                        Title = chapter.Title,
                        ChapterNumber = chapter.ChapterNumber,
                    }
                );
                _useZeroBasedBodyIndex = DetectZeroBasedBodyIndex(CurrentDocument, timepoints);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"加载有声字幕正文失败: chapterId={chapter.Id}");
        }
    }

    private async Task<MpvClient> EnsureClientAsync(CancellationToken ct)
    {
        if (_client is { IsDisposed: false })
        {
            EnsureSmtcInitialized();
            return _client;
        }

        await _clientGate.WaitAsync(ct);
        try
        {
            if (_client is { IsDisposed: false })
            {
                EnsureSmtcInitialized();
                return _client;
            }

            string arch = RuntimeInformation.ProcessArchitecture switch
            {
                Architecture.Arm64 => "arm64",
                Architecture.X86 => "x86",
                _ => "x64",
            };
            string dllPath = Path.Combine(
                AppContext.BaseDirectory,
                "Assets",
                "Player",
                arch,
                "libmpv-2.dll"
            );
            MpvClient.InitializeLibrary(File.Exists(dllPath) ? dllPath : "libmpv-2.dll");

            MpvClient client = await MpvClient.CreateAsync();
            await client.UseIdleAsync(true);
            await client.SetVideoOutputAsync(VideoOutputType.Null);
            await client.SetVideoEnabledAsync(false);
            await client.SetAudioDisplayAsync(false);

            client.DataNotify += OnClientDataNotify;
            client.ReachFileEnd += OnClientReachFileEnd;
            client.FileFailed += OnClientFileFailed;
            _client = client;
            EnsureSmtcInitialized();
            return client;
        }
        finally
        {
            _clientGate.Release();
        }
    }

    private void EnsureSmtcInitialized()
    {
        if (_smtcInitialized)
        {
            return;
        }

        Window? host = _windowService.GetWindow<MainWindow>() ?? _windowService.ActiveWindow;
        if (host is null)
        {
            return;
        }

        nint hwnd = WindowNative.GetWindowHandle(host);
        if (hwnd != 0)
        {
            _smtcService.Initialize(hwnd);
            _smtcInitialized = true;
        }
    }

    private void OnClientDataNotify(object? sender, MpvClientNotifyEventArgs e)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (_isDisposed || !HasActiveSession)
            {
                return;
            }

            switch (e.Id)
            {
                case MpvClientEventId.PositionChanged
                    when e.Data is double posSec && double.IsFinite(posSec):
                    Position = TimeSpan.FromSeconds(Math.Max(0d, posSec));
                    _smtcService.UpdateTimeline((int)posSec, (int)Duration.TotalSeconds);
                    UpdateHighlightForPosition(Position, force: false);
                    PositionChanged?.Invoke(this, EventArgs.Empty);
                    long now = Environment.TickCount64;
                    if (now - _lastProgressReportTicks >= ProgressReportIntervalMs)
                    {
                        _lastProgressReportTicks = now;
                        _ = ReportProgressSnapshotAsync(force: false);
                    }
                    break;
                case MpvClientEventId.DurationChanged
                    when e.Data is double durSec && durSec > 0 && double.IsFinite(durSec):
                    Duration = TimeSpan.FromSeconds(durSec);
                    _smtcService.UpdateTimeline((int)Position.TotalSeconds, (int)durSec);
                    RaiseStateChanged();
                    break;
                case MpvClientEventId.StateChanged when e.Data is MpvPlayerState state:
                    IsBuffering = state == MpvPlayerState.Buffering;
                    IsPlaying = state == MpvPlayerState.Playing;
                    IsPaused =
                        state is MpvPlayerState.Paused or MpvPlayerState.Idle or MpvPlayerState.End;
                    _smtcService.UpdatePlaybackStatus(
                        IsBuffering
                            ? MediaPlaybackStatus.Changing
                            : (IsPlaying ? MediaPlaybackStatus.Playing : MediaPlaybackStatus.Paused)
                    );
                    RaiseStateChanged();
                    break;
            }
        });
    }

    private void OnClientReachFileEnd(object? sender, EventArgs e)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (_isDisposed || !HasActiveSession || IsLoadingChapter)
            {
                return;
            }

            if (AutoPlayNextChapter && CanNextChapter)
            {
                _ = NextChapterAsync();
            }
            else
            {
                IsPlaying = false;
                IsPaused = true;
                _smtcService.UpdatePlaybackStatus(MediaPlaybackStatus.Stopped);
                RaiseStateChanged();
                _ = ReportProgressSnapshotAsync(force: true);
            }
        });
    }

    private void OnClientFileFailed(object? sender, MpvError err)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (_isDisposed || !HasActiveSession)
            {
                return;
            }

            _logger.ZLogError($"无头音频播放失败: err={err}, chapterId={CurrentChapterId}");
            ErrorMessage = Resources.AudiobookPlayFailed;
            IsPlaying = false;
            IsPaused = true;
            IsLoadingChapter = false;
            RaiseStateChanged();
        });
    }

    private void UpdateHighlightForPosition(TimeSpan position, bool force)
    {
        if (CurrentTimepoints.Count == 0)
        {
            return;
        }

        int tick = Environment.TickCount;
        if (!force && tick - _lastHighlightTick < HighlightThrottleMs)
        {
            return;
        }

        _lastHighlightTick = tick;
        long ms = (long)position.TotalMilliseconds;
        int idx = FindTimepointIndex(CurrentTimepoints, ms);
        if (!force && idx == _lastHighlightIndex)
        {
            return;
        }

        _lastHighlightIndex = idx;
        if (idx < 0)
        {
            CurrentHighlight = null;
            HighlightChanged?.Invoke(this, null);
            return;
        }

        AudiobookTimepoint tp = CurrentTimepoints[idx];
        AudiobookHighlightState state = new(
            SourceAudiobookId,
            PlaybackBookId,
            ReadAlongNovelId,
            CurrentChapterId,
            CurrentChapterNumber,
            CurrentToneId,
            HasTimepoints: true,
            TimepointIndex: idx,
            tp.IsTitle,
            tp.StartParagraphIndex,
            tp.StartParagraphOffset,
            tp.EndParagraphIndex,
            tp.EndParagraphOffset,
            ms,
            _useZeroBasedBodyIndex
        );
        CurrentHighlight = state;
        HighlightChanged?.Invoke(this, state);
    }

    private static int FindTimepointIndex(IReadOnlyList<AudiobookTimepoint> points, long ms)
    {
        int lo = 0;
        int hi = points.Count - 1;
        int match = -1;
        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) / 2);
            AudiobookTimepoint tp = points[mid];
            if (ms < tp.StartOffsetMs)
            {
                hi = mid - 1;
            }
            else if (ms > tp.EndOffsetMs)
            {
                match = mid;
                lo = mid + 1;
            }
            else
            {
                return mid;
            }
        }

        return match;
    }

    private static bool DetectZeroBasedBodyIndex(
        NovelChapterDocument doc,
        IReadOnlyList<AudiobookTimepoint> timepoints
    )
    {
        if (doc.Paragraphs.Count == 0 || doc.Paragraphs[0].RawIndex <= 0)
        {
            return false;
        }

        int minPara = int.MaxValue;
        int maxPara = int.MinValue;
        foreach (AudiobookTimepoint tp in timepoints)
        {
            if (tp.IsTitle)
            {
                continue;
            }

            minPara = Math.Min(minPara, tp.StartParagraphIndex);
            maxPara = Math.Max(maxPara, tp.StartParagraphIndex);
        }

        // 服务端将标题单独编为 10000 时，正文段从 0 编号到 Count-1；若本地因去重标题将 RawIndex 整体 +1，则需按 0 基正文索引对齐
        return minPara == 0 && maxPara < doc.Paragraphs.Count;
    }

    private void UpdateSmtcMetadata()
    {
        _smtcService.UpdateMedia(
            CoverUri,
            CurrentChapterTitle.Length > 0 ? CurrentChapterTitle : BookTitle,
            BookTitle,
            (int)Position.TotalSeconds,
            (int)Duration.TotalSeconds
        );
        _smtcService.UpdateNavigationState(CanPreviousChapter, CanNextChapter);
        _smtcService.UpdatePlaybackStatus(
            IsPlaying ? MediaPlaybackStatus.Playing : MediaPlaybackStatus.Paused
        );
    }

    private async Task ReportProgressSnapshotAsync(bool force)
    {
        if (
            !HasActiveSession
            || string.IsNullOrWhiteSpace(SourceAudiobookId)
            || CurrentChapterIndex < 0
        )
        {
            return;
        }

        if (IsIncognito)
        {
            return;
        }

        double chapterProgressPercent =
            Duration.TotalMilliseconds > 0
                ? Math.Clamp(
                    Position.TotalMilliseconds * 100d / Duration.TotalMilliseconds,
                    0d,
                    100d
                )
                : 0d;
        double overallProgressRate =
            Chapters.Count > 0
                ? Math.Clamp(
                    (CurrentChapterIndex + chapterProgressPercent / 100d) / Chapters.Count,
                    0d,
                    1d
                )
                : 0d;

        try
        {
            await _audiobookStore.SaveProgressAsync(
                new AudiobookListeningProgress
                {
                    AudiobookId = SourceAudiobookId,
                    SourceNovelId = SourceNovelId,
                    PlaybackBookId = PlaybackBookId,
                    ChapterId = CurrentChapterId,
                    ChapterNumber = CurrentChapterNumber,
                    ChapterTitle = CurrentChapterTitle,
                    ToneId = CurrentToneId,
                    CurrentPositionMs = (long)Position.TotalMilliseconds,
                    DurationMs = (long)Duration.TotalMilliseconds,
                    ChapterProgressPercent = chapterProgressPercent,
                    OverallProgressRate = overallProgressRate,
                    UpdatedAtUnixMilliseconds = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                }
            );

            await _historyService.ReportAudiobookHistoryAsync(
                audiobookId: SourceAudiobookId,
                listenBookId: !string.IsNullOrWhiteSpace(PlaybackBookId)
                    ? PlaybackBookId
                    : SourceAudiobookId,
                chapterId: CurrentChapterId,
                chapterIndex: CurrentChapterIndex,
                currentPositionMs: (long)Position.TotalMilliseconds,
                chapterProgressPercent: chapterProgressPercent,
                overallProgressRate: overallProgressRate,
                toneId: CurrentToneId,
                audiobook: Details?.Audiobook,
                reportOnline: !IsLocalMode
            );
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"上报有声听书进度失败: force={force}, id={SourceAudiobookId}");
        }
    }

    private void CancelPendingLoad()
    {
        Interlocked.Increment(ref _loadGeneration);
        CancellationTokenSource? old = Interlocked.Exchange(ref _loadCts, null);
        if (old is not null)
        {
            try
            {
                old.Cancel();
            }
            catch { }
            old.Dispose();
        }
    }

    private void RaiseStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);

    private static int FindChapterIndex(
        IReadOnlyList<AudiobookChapter> chapters,
        string? chapterId,
        int? chapterNumber
    )
    {
        if (!string.IsNullOrWhiteSpace(chapterId))
        {
            for (int i = 0; i < chapters.Count; i++)
            {
                if (string.Equals(chapters[i].Id, chapterId, StringComparison.Ordinal))
                {
                    return i;
                }
            }
        }

        if (chapterNumber is > 0)
        {
            for (int i = 0; i < chapters.Count; i++)
            {
                if (chapters[i].ChapterNumber == chapterNumber.Value)
                {
                    return i;
                }
            }
        }

        return chapters.Count > 0 ? 0 : -1;
    }

    private static int ResolveInitialToneId(
        IReadOnlyList<AudiobookToneOption> tones,
        int? requestedToneId,
        int? preferredToneId,
        bool preferAi
    )
    {
        if (requestedToneId is { } req && tones.Any(t => t.ToneId == req))
        {
            return req;
        }

        if (preferredToneId is { } pref && tones.Any(t => t.ToneId == pref))
        {
            return pref;
        }

        if (preferAi)
        {
            AudiobookToneOption? firstAi = tones.FirstOrDefault(t => !t.IsHuman);
            if (firstAi is not null)
            {
                return firstAi.ToneId;
            }
        }

        return tones.Count > 0 ? tones[0].ToneId : 0;
    }

    private static IReadOnlyList<AudiobookChapter> MapNovelChapters(
        IReadOnlyList<NovelChapter> novelChapters
    ) =>
        [
            .. novelChapters.Select(c => new AudiobookChapter
            {
                Id = c.Id,
                Title = c.Title,
                VolumeName = c.VolumeName,
                ChapterNumber = c.ChapterNumber,
                PublishedAtUnixSeconds = c.PublishedAtUnixSeconds,
            }),
        ];

    private static AudiobookDetails BuildSyntheticAudiobookDetails(NovelDetails novelDetails) =>
        new()
        {
            Audiobook = new Audiobook
            {
                Id = novelDetails.Novel.Id,
                SourceNovelId = novelDetails.Novel.Id,
                Title = !string.IsNullOrWhiteSpace(novelDetails.Novel.Title)
                    ? novelDetails.Novel.Title
                    : novelDetails.Novel.ShortTitle,
                Description = novelDetails.Novel.Description,
                CoverUrl = novelDetails.Novel.CoverUrl,
                Author = novelDetails.Novel.Author,
                Category = novelDetails.Novel.Category,
                Tags = novelDetails.Novel.Tags,
                Status = novelDetails.Novel.Status,
                StatusText = novelDetails.Novel.StatusText,
                ChapterCount = novelDetails.Novel.ChapterCount,
                WordCount = novelDetails.Novel.WordCount,
                Score = novelDetails.Novel.Score,
                ActiveListenerCount = novelDetails.Novel.ActiveReaderCount,
                TotalListenCount = novelDetails.Novel.TotalReadCount,
                FavoriteCount = novelDetails.Novel.FavoriteCount,
                SupportsTextToSpeech = true,
            },
            Chapters = MapNovelChapters(novelDetails.Chapters),
        };

    private static string FormatToneSubtitle(AudiobookTone tone)
    {
        string gender = tone.Gender switch
        {
            ToneGender.Male => Resources.AudiobookToneGenderMale,
            ToneGender.Female => Resources.AudiobookToneGenderFemale,
            _ => Resources.AudiobookAiVoiceLabel,
        };
        return tone.ParentToneId > 0 ? $"{gender} · {Resources.AudiobookToneUpgraded}" : gender;
    }

    public async ValueTask DisposeAsync()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        CancelPendingLoad();
        if (_client is { } client)
        {
            client.DataNotify -= OnClientDataNotify;
            client.ReachFileEnd -= OnClientReachFileEnd;
            client.FileFailed -= OnClientFileFailed;
            await client.DisposeAsync();
            _client = null;
        }

        _smtcService.Dispose();
        _clientGate.Dispose();
    }
}
