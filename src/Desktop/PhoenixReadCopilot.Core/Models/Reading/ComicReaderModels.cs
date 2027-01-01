using CommunityToolkit.Mvvm.ComponentModel;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Download;

namespace PhoenixReadCopilot.Core.Models.Reading;

/// <summary>
/// 漫画阅读排版与行为设置（全局默认与单书覆盖共用）.
/// </summary>
public sealed partial class ComicReaderSettings : ObservableObject
{
    [ObservableProperty]
    public partial bool UseGlobalSettings { get; set; } = true;

    [ObservableProperty]
    public partial ComicWidthMode WidthMode { get; set; } = ComicWidthMode.FitWidth;

    [ObservableProperty]
    public partial double WidthPercent { get; set; } = 75d;

    [ObservableProperty]
    public partial double MaxPixelWidth { get; set; } = 900d;

    [ObservableProperty]
    public partial bool UseCustomCanvasTheme { get; set; } = false;

    [ObservableProperty]
    public partial ComicCanvasTheme CanvasTheme { get; set; } = ComicCanvasTheme.System;

    /// <summary>
    /// 自定义画布背景色 ARGB（0xAARRGGBB，默认 0x00000000 透明）.
    /// </summary>
    [ObservableProperty]
    public partial uint CustomCanvasBackgroundColor { get; set; } = 0x00000000;

    /// <summary>
    /// 夜间暗化遮罩不透明度（0.0–0.7，覆盖在漫画画面上方以压暗刺眼白底）.
    /// </summary>
    [ObservableProperty]
    public partial double NightDimOpacity { get; set; } = 0d;

    /// <summary>
    /// 鼠标滚轮滚动速度倍率（1.0–6.0，默认 3.0）.
    /// </summary>
    [ObservableProperty]
    public partial double WheelScrollSpeed { get; set; } = 3d;

    [ObservableProperty]
    public partial bool ClickToScroll { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowBottomChapterTitle { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowCatalogThumbnails { get; set; } = true;

    /// <summary>
    /// 深拷贝当前设置对象.
    /// </summary>
    public ComicReaderSettings Clone() =>
        new()
        {
            UseGlobalSettings = UseGlobalSettings,
            WidthMode = WidthMode,
            WidthPercent = WidthPercent,
            MaxPixelWidth = MaxPixelWidth,
            UseCustomCanvasTheme = UseCustomCanvasTheme,
            CanvasTheme = CanvasTheme,
            CustomCanvasBackgroundColor = CustomCanvasBackgroundColor,
            NightDimOpacity = NightDimOpacity,
            WheelScrollSpeed = WheelScrollSpeed,
            ClickToScroll = ClickToScroll,
            ShowBottomChapterTitle = ShowBottomChapterTitle,
            ShowCatalogThumbnails = ShowCatalogThumbnails,
        };
}

/// <summary>
/// 本地漫画书签记录.
/// </summary>
public sealed class ComicBookmark
{
    public string Id { get; init; } = string.Empty;
    public string ComicId { get; init; } = string.Empty;
    public string ChapterId { get; init; } = string.Empty;
    public int ChapterNumber { get; init; }
    public string ChapterTitle { get; init; } = string.Empty;
    public int ImageIndex { get; init; }
    public int ImageCount { get; init; }
    public long CreatedAtUnixMilliseconds { get; init; }
}

/// <summary>
/// 本地漫画精细阅读进度记录.
/// </summary>
public sealed class ComicReadingProgress
{
    public string ComicId { get; init; } = string.Empty;
    public string ChapterId { get; init; } = string.Empty;
    public int ChapterNumber { get; init; }
    public string ChapterTitle { get; init; } = string.Empty;
    public int ImageIndex { get; init; }
    public int ImageCount { get; init; }
    public double ChapterProgressPercent { get; init; }
    public double OverallProgressRate { get; init; }
    public long UpdatedAtUnixMilliseconds { get; init; }
}

/// <summary>
/// 漫画单书设置覆盖记录.
/// </summary>
public sealed class ComicBookSettingsEntry
{
    public string ComicId { get; init; } = string.Empty;
    public ComicReaderSettings Settings { get; init; } = new();
}

/// <summary>
/// 离线漫画话次清单（保存于 chapters/001/chapter.json，图片已解密，不含密钥）.
/// </summary>
public sealed class ComicChapterLocalManifest
{
    public string Id { get; init; } = string.Empty;
    public string ComicId { get; init; } = string.Empty;
    public int ChapterNumber { get; init; }
    public string Title { get; init; } = string.Empty;
    public string VolumeName { get; init; } = string.Empty;
    public long PublishedAtUnixSeconds { get; init; }
    public List<ComicLocalImageEntry> Images { get; init; } = [];
}

/// <summary>
/// 离线漫画单张图片元数据.
/// </summary>
public sealed class ComicLocalImageEntry
{
    public string FileName { get; init; } = string.Empty;
    public int Width { get; init; }
    public int Height { get; init; }
    public string Md5 { get; init; } = string.Empty;
}

/// <summary>
/// 导航至 ComicPage 的参数.
/// </summary>
public sealed record ComicNavigationArgs(
    string ComicId,
    string Title = "",
    Uri? CoverUri = null,
    Comic? Comic = null,
    string? InitialChapterId = null,
    int? InitialChapterNumber = null,
    bool IsIncognito = false,
    LocalLibraryEntry? LocalEntry = null,
    bool PreferSavedProgress = false
)
{
    public static ComicNavigationArgs FromComic(
        Comic comic,
        string? initialChapterId = null,
        int? initialChapterNumber = null,
        bool isIncognito = false,
        LocalLibraryEntry? localEntry = null,
        bool preferSavedProgress = false
    ) =>
        new(
            comic.Id,
            !string.IsNullOrWhiteSpace(comic.Title) ? comic.Title : comic.ShortTitle,
            Uri.TryCreate(comic.CoverUrl, UriKind.Absolute, out Uri? uri) ? uri : null,
            comic,
            initialChapterId,
            initialChapterNumber,
            isIncognito,
            localEntry,
            preferSavedProgress
        );
}
