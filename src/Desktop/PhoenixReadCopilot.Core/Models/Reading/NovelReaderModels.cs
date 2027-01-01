using CommunityToolkit.Mvvm.ComponentModel;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;

namespace PhoenixReadCopilot.Core.Models.Reading;

/// <summary>
/// 小说阅读排版与行为设置（全局默认与单书覆盖共用）.
/// </summary>
public sealed partial class NovelReaderSettings : ObservableObject
{
    [ObservableProperty]
    public partial bool UseGlobalSettings { get; set; } = true;

    [ObservableProperty]
    public partial NovelReaderMode Mode { get; set; } = NovelReaderMode.Paged;

    [ObservableProperty]
    public partial NovelColumnLayout ColumnLayout { get; set; } = NovelColumnLayout.Auto;

    [ObservableProperty]
    public partial NovelPageTransition PageTransition { get; set; } = NovelPageTransition.Slide;

    [ObservableProperty]
    public partial NovelTextAlignment TextAlignment { get; set; } = NovelTextAlignment.Justify;

    [ObservableProperty]
    public partial string FontFamily { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double FontSize { get; set; } = 18d;

    [ObservableProperty]
    public partial bool IsBold { get; set; } = false;

    [ObservableProperty]
    public partial double LineHeightMultiplier { get; set; } = 1.8d;

    [ObservableProperty]
    public partial double ParagraphSpacing { get; set; } = 10d;

    [ObservableProperty]
    public partial double FirstLineIndentChars { get; set; } = 2d;

    [ObservableProperty]
    public partial double HorizontalPadding { get; set; } = 56d;

    [ObservableProperty]
    public partial double VerticalPadding { get; set; } = 32d;

    [ObservableProperty]
    public partial double MaxColumnWidth { get; set; } = 680d;

    [ObservableProperty]
    public partial double ColumnGap { get; set; } = 72d;

    [ObservableProperty]
    public partial bool UseCustomTheme { get; set; } = false;

    [ObservableProperty]
    public partial NovelThemePreset ThemePreset { get; set; } = NovelThemePreset.System;

    /// <summary>
    /// 自定义背景色 ARGB（0xAARRGGBB）.
    /// </summary>
    [ObservableProperty]
    public partial uint CustomBackgroundColor { get; set; } = 0xFFF4ECD8;

    /// <summary>
    /// 自定义前景色 ARGB（0xAARRGGBB）.
    /// </summary>
    [ObservableProperty]
    public partial uint CustomForegroundColor { get; set; } = 0xFF2E261C;

    [ObservableProperty]
    public partial bool ClickToTurnPage { get; set; } = true;

    [ObservableProperty]
    public partial bool WheelToTurnPage { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowBottomNavButtons { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowBottomChapterTitle { get; set; } = true;

    /// <summary>
    /// 深拷贝当前设置对象.
    /// </summary>
    public NovelReaderSettings Clone() =>
        new()
        {
            UseGlobalSettings = UseGlobalSettings,
            Mode = Mode,
            ColumnLayout = ColumnLayout,
            PageTransition = PageTransition,
            TextAlignment = TextAlignment,
            FontFamily = FontFamily,
            FontSize = FontSize,
            IsBold = IsBold,
            LineHeightMultiplier = LineHeightMultiplier,
            ParagraphSpacing = ParagraphSpacing,
            FirstLineIndentChars = FirstLineIndentChars,
            HorizontalPadding = HorizontalPadding,
            VerticalPadding = VerticalPadding,
            MaxColumnWidth = MaxColumnWidth,
            ColumnGap = ColumnGap,
            UseCustomTheme = UseCustomTheme,
            ThemePreset = ThemePreset,
            CustomBackgroundColor = CustomBackgroundColor,
            CustomForegroundColor = CustomForegroundColor,
            ClickToTurnPage = ClickToTurnPage,
            WheelToTurnPage = WheelToTurnPage,
            ShowBottomNavButtons = ShowBottomNavButtons,
            ShowBottomChapterTitle = ShowBottomChapterTitle,
        };

    /// <summary>
    /// 生成排版布局缓存签名（变更时触发分页/滚动重排）.
    /// </summary>
    public string BuildTypographySignature() =>
        $"{Mode}|{ColumnLayout}|{TextAlignment}|{FontFamily}|{FontSize:F1}|{IsBold}|{LineHeightMultiplier:F2}|{ParagraphSpacing:F1}|{FirstLineIndentChars:F1}|{HorizontalPadding:F0}|{VerticalPadding:F0}|{MaxColumnWidth:F0}|{ColumnGap:F0}";
}

/// <summary>
/// 本地小说书签记录.
/// </summary>
public sealed class NovelBookmark
{
    public string Id { get; init; } = string.Empty;
    public string NovelId { get; init; } = string.Empty;
    public string ChapterId { get; init; } = string.Empty;
    public int ChapterNumber { get; init; }
    public string ChapterTitle { get; init; } = string.Empty;
    public int ParagraphIndex { get; init; }
    public int CharOffset { get; init; }
    public string PreviewText { get; init; } = string.Empty;
    public long CreatedAtUnixMilliseconds { get; init; }
}

/// <summary>
/// 本地精细阅读进度记录.
/// </summary>
public sealed class NovelReadingProgress
{
    public string NovelId { get; init; } = string.Empty;
    public string ChapterId { get; init; } = string.Empty;
    public int ChapterNumber { get; init; }
    public string ChapterTitle { get; init; } = string.Empty;
    public int ParagraphIndex { get; init; }
    public int CharOffset { get; init; }
    public double ChapterProgressPercent { get; init; }
    public double OverallProgressRate { get; init; }
    public long UpdatedAtUnixMilliseconds { get; init; }
}

/// <summary>
/// 小说单书设置覆盖记录.
/// </summary>
public sealed class NovelBookSettingsEntry
{
    public string NovelId { get; init; } = string.Empty;
    public NovelReaderSettings Settings { get; init; } = new();
}

/// <summary>
/// 章节正文磁盘缓存包装.
/// </summary>
public sealed class NovelCachedChapter
{
    public NovelChapterContent Content { get; init; } = new();
    public long CachedAtUnixMilliseconds { get; init; }
}

/// <summary>
/// 导航至 NovelPage 的参数.
/// </summary>
public sealed record NovelNavigationArgs(
    string NovelId,
    string Title = "",
    Uri? CoverUri = null,
    Novel? Novel = null,
    string? InitialChapterId = null,
    int? InitialChapterNumber = null,
    bool IsIncognito = false,
    PhoenixReadCopilot.Core.Models.Download.LocalLibraryEntry? LocalEntry = null,
    bool PreferSavedProgress = false
)
{
    public static NovelNavigationArgs FromNovel(
        Novel novel,
        string? initialChapterId = null,
        int? initialChapterNumber = null,
        bool isIncognito = false,
        PhoenixReadCopilot.Core.Models.Download.LocalLibraryEntry? localEntry = null,
        bool preferSavedProgress = false
    ) =>
        new(
            novel.Id,
            !string.IsNullOrWhiteSpace(novel.Title) ? novel.Title : novel.ShortTitle,
            Uri.TryCreate(novel.CoverUrl, UriKind.Absolute, out Uri? uri) ? uri : null,
            novel,
            initialChapterId,
            initialChapterNumber,
            isIncognito,
            localEntry,
            preferSavedProgress
        );
}
