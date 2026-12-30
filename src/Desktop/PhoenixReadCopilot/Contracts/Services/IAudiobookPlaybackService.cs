using PhoenixReadApi;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.Core.Models.Reading;

namespace PhoenixReadCopilot.Contracts.Services;

/// <summary>
/// 全局单例有声听书播放会话服务契约（与页面生命周期解耦，供 AudiobookPage、StandaloneWindow、NovelPage 及迷你播控条共享）.
/// </summary>
internal interface IAudiobookPlaybackService : IAsyncDisposable
{
    event EventHandler? StateChanged;
    event EventHandler? PositionChanged;
    event EventHandler<AudiobookHighlightState?>? HighlightChanged;
    event EventHandler? TonesChanged;
    event EventHandler? ChapterChanged;
    event EventHandler? SessionClosed;
    event EventHandler? PlaybackStarted;

    bool HasActiveSession { get; }
    bool IsPlaying { get; }
    bool IsPaused { get; }
    bool IsBuffering { get; }
    bool IsLoadingChapter { get; }
    bool IsLocalMode { get; }
    bool IsIncognito { get; }

    string SourceAudiobookId { get; }
    string RelatedNovelId { get; }
    string PlaybackBookId { get; }
    string ReadAlongNovelId { get; }
    string BookTitle { get; }
    string AuthorName { get; }
    Uri? CoverUri { get; }

    AudiobookDetails? Details { get; }
    LocalLibraryEntry? LocalEntry { get; }
    IReadOnlyList<AudiobookChapter> Chapters { get; }
    int CurrentChapterIndex { get; }
    int CurrentChapterNumber { get; }
    string CurrentChapterId { get; }
    string CurrentChapterTitle { get; }

    IReadOnlyList<AudiobookToneOption> AvailableTones { get; }
    AudiobookToneOption? CurrentTone { get; }
    int CurrentToneId { get; }
    string CurrentToneTitle { get; }
    bool IsAiMode { get; }

    NovelChapterDocument? CurrentDocument { get; }
    IReadOnlyList<AudiobookTimepoint> CurrentTimepoints { get; }
    bool HasTimepoints { get; }
    bool CanReadAlong { get; }
    AudiobookHighlightState? CurrentHighlight { get; }

    TimeSpan Position { get; }
    TimeSpan Duration { get; }
    double ProgressPercent { get; }
    double Speed { get; }
    int Volume { get; }
    bool IsMuted { get; }
    bool AutoPlayNextChapter { get; }

    bool CanPreviousChapter { get; }
    bool CanNextChapter { get; }
    string ErrorMessage { get; }

    /// <summary>
    /// 打开有声书会话（若已播放同一本书且未指定跳章/切音色则保持连续播放）.
    /// </summary>
    Task OpenSessionAsync(
        AudiobookNavigationArgs args,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 从小说阅读页直接启动朗读当前章节（不跳转页面）.
    /// </summary>
    Task StartFromNovelAsync(
        NovelDetails novelDetails,
        NovelChapter chapter,
        int? toneId = null,
        bool isIncognito = false,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 确保加载指定章节的可用音色列表（供 NovelSpeechPanel 在起播前展示）.
    /// </summary>
    Task<IReadOnlyList<AudiobookToneOption>> LoadTonesForChapterAsync(
        string chapterId,
        string? sourceAudiobookId = null,
        Audiobook? sourceAudiobook = null,
        CancellationToken cancellationToken = default
    );

    Task PlayChapterAsync(
        int chapterIndex,
        long startPositionMs = 0,
        bool autoPlay = true,
        CancellationToken cancellationToken = default
    );

    Task SwitchToneAsync(AudiobookToneOption tone, CancellationToken cancellationToken = default);

    Task TogglePlayPauseAsync();
    Task PauseAsync();
    Task ResumeAsync();
    void PauseIfPlaying();
    Task SeekAsync(TimeSpan position);
    Task SeekRelativeAsync(double deltaSeconds);
    Task PreviousChapterAsync();
    Task NextChapterAsync();
    Task SetSpeedAsync(double speed);
    Task SetVolumeAsync(int volume);
    Task ToggleMuteAsync();
    void SetAutoPlayNextChapter(bool enabled);
    Task StopAndClearAsync();
}
