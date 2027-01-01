using CommunityToolkit.Mvvm.ComponentModel;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Download;

namespace PhoenixReadCopilot.Core.Models.Reading;

/// <summary>
/// 有声听书全局与播放设置.
/// </summary>
public sealed partial class AudiobookReaderSettings : ObservableObject
{
    [ObservableProperty]
    public partial AudiobookBackgroundMode BackgroundMode { get; set; } =
        AudiobookBackgroundMode.System;

    [ObservableProperty]
    public partial double SubtitleFontSize { get; set; } = 22d;

    [ObservableProperty]
    public partial bool AutoScrollSubtitle { get; set; } = true;

    [ObservableProperty]
    public partial bool AutoPlayNextChapter { get; set; } = true;

    [ObservableProperty]
    public partial double PlaybackSpeed { get; set; } = 1.0d;

    [ObservableProperty]
    public partial int Volume { get; set; } = 100;

    /// <summary>
    /// 深拷贝当前设置.
    /// </summary>
    public AudiobookReaderSettings Clone() =>
        new()
        {
            BackgroundMode = BackgroundMode,
            SubtitleFontSize = SubtitleFontSize,
            AutoScrollSubtitle = AutoScrollSubtitle,
            AutoPlayNextChapter = AutoPlayNextChapter,
            PlaybackSpeed = PlaybackSpeed,
            Volume = Volume,
        };
}

/// <summary>
/// 本地有声听书精细进度记录.
/// </summary>
public sealed class AudiobookListeningProgress
{
    public string AudiobookId { get; init; } = string.Empty;
    public string SourceNovelId { get; init; } = string.Empty;
    public string PlaybackBookId { get; init; } = string.Empty;
    public string ChapterId { get; init; } = string.Empty;
    public int ChapterNumber { get; init; }
    public string ChapterTitle { get; init; } = string.Empty;
    public int ToneId { get; init; }
    public long CurrentPositionMs { get; init; }
    public long DurationMs { get; init; }
    public double ChapterProgressPercent { get; init; }
    public double OverallProgressRate { get; init; }
    public long UpdatedAtUnixMilliseconds { get; init; }
}

/// <summary>
/// 单本有声书偏好的音色记忆.
/// </summary>
public sealed class AudiobookBookSettingsEntry
{
    public string AudiobookId { get; init; } = string.Empty;
    public int PreferredToneId { get; init; } = -1;
}

/// <summary>
/// 本地离线有声章节清单（对应 chapters/{toneId}/001.json，不含任何解密密钥）.
/// </summary>
public sealed class AudiobookChapterLocalManifest
{
    public string AudiobookId { get; init; } = string.Empty;
    public string SourceNovelId { get; init; } = string.Empty;
    public string PlaybackBookId { get; init; } = string.Empty;
    public string ChapterId { get; init; } = string.Empty;
    public int ChapterNumber { get; init; }
    public string Title { get; init; } = string.Empty;
    public string VolumeName { get; init; } = string.Empty;
    public int ToneId { get; init; }
    public string ToneTitle { get; init; } = string.Empty;
    public string AudioFileName { get; init; } = string.Empty;
    public long DurationMs { get; init; }
    public long PublishedAtUnixSeconds { get; init; }
    public List<AudiobookTimepoint> Timepoints { get; init; } = [];
    public NovelChapterContent? ChapterContent { get; init; }
}

/// <summary>
/// 可选朗读音色选项（统一表达真人讲书与 AI 智能朗读）.
/// </summary>
public sealed class AudiobookToneOption
{
    public int ToneId { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public bool IsHuman { get; init; }
    public int ParentToneId { get; init; }
    public ToneGender Gender { get; init; } = ToneGender.Unknown;
    public long DurationMs { get; init; }
    public string IconUrl { get; init; } = string.Empty;
    public bool IsUpgraded => ParentToneId > 0;
}

/// <summary>
/// 实时同步高亮快照（供 AudiobookStage 与 NovelReaderBody 共享订阅）.
/// </summary>
public sealed record AudiobookHighlightState(
    string SourceAudiobookId,
    string PlaybackBookId,
    string SourceNovelId,
    string ChapterId,
    int ChapterNumber,
    int ToneId,
    bool HasTimepoints,
    int TimepointIndex,
    bool IsTitle,
    int StartParagraphIndex,
    int StartParagraphOffset,
    int EndParagraphIndex,
    int EndParagraphOffset,
    long CurrentPositionMs,
    bool UseZeroBasedBodyIndex = false
);

/// <summary>
/// 导航至 AudiobookPage 或在 AudiobookWindow 打开的参数.
/// </summary>
public sealed record AudiobookNavigationArgs(
    string AudiobookId,
    string Title = "",
    Uri? CoverUri = null,
    Audiobook? Audiobook = null,
    string? SourceNovelId = null,
    string? InitialChapterId = null,
    int? InitialChapterNumber = null,
    int? InitialToneId = null,
    long? InitialPositionMs = null,
    bool IsIncognito = false,
    bool PreferAiMode = false,
    bool AutoStartPlayback = true,
    LocalLibraryEntry? LocalEntry = null,
    bool PreferSavedProgress = false
)
{
    public static AudiobookNavigationArgs FromAudiobook(
        Audiobook audiobook,
        string? initialChapterId = null,
        int? initialChapterNumber = null,
        int? initialToneId = null,
        long? initialPositionMs = null,
        bool isIncognito = false,
        LocalLibraryEntry? localEntry = null,
        bool preferSavedProgress = false
    ) =>
        new(
            audiobook.Id,
            audiobook.Title,
            Uri.TryCreate(audiobook.CoverUrl, UriKind.Absolute, out Uri? uri) ? uri : null,
            audiobook,
            !string.IsNullOrWhiteSpace(audiobook.SourceNovelId) ? audiobook.SourceNovelId : null,
            initialChapterId,
            initialChapterNumber,
            initialToneId,
            initialPositionMs,
            isIncognito,
            PreferAiMode: false,
            AutoStartPlayback: true,
            LocalEntry: localEntry,
            PreferSavedProgress: preferSavedProgress
        );

    public static AudiobookNavigationArgs FromNovel(
        Novel novel,
        string? initialChapterId = null,
        int? initialChapterNumber = null,
        int? initialToneId = null,
        bool isIncognito = false
    ) =>
        new(
            novel.Id,
            !string.IsNullOrWhiteSpace(novel.Title) ? novel.Title : novel.ShortTitle,
            Uri.TryCreate(novel.CoverUrl, UriKind.Absolute, out Uri? uri) ? uri : null,
            Audiobook: null,
            SourceNovelId: novel.Id,
            initialChapterId,
            initialChapterNumber,
            initialToneId,
            InitialPositionMs: null,
            isIncognito,
            PreferAiMode: true,
            AutoStartPlayback: true
        );
}
