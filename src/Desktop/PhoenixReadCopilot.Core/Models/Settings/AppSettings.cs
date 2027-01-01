using CommunityToolkit.Mvvm.ComponentModel;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Reading;

namespace PhoenixReadCopilot.Core.Models.Settings;

/// <summary>
/// 应用程序全局设置模型.
/// </summary>
public sealed partial class AppSettings : ObservableObject
{
    // ================= 播放与行为 =================
    [ObservableProperty]
    public partial bool ShouldAutoPlay { get; set; } = true;

    [ObservableProperty]
    public partial bool AutoPlayNextRecommend { get; set; } = true;

    [ObservableProperty]
    public partial bool AutoPlayNextEpisode { get; set; } = true;

    // ================= MPV 附加设置 =================
    [ObservableProperty]
    public partial MpvDecodeMode MpvDecodeMode { get; set; } = MpvDecodeMode.D3D11;

    [ObservableProperty]
    public partial MpvVideoOutputMode MpvVideoOutput { get; set; } = MpvVideoOutputMode.Gpu;

    [ObservableProperty]
    public partial MpvProfileMode MpvProfile { get; set; } = MpvProfileMode.Fast;

    [ObservableProperty]
    public partial MpvHrSeekMode MpvHrSeek { get; set; } = MpvHrSeekMode.Default;

    [ObservableProperty]
    public partial int MpvMaxCacheMiB { get; set; } = 32;

    [ObservableProperty]
    public partial int MpvMaxBackCacheMiB { get; set; } = 8;

    [ObservableProperty]
    public partial int MpvMaxCacheSeconds { get; set; } = 30;

    [ObservableProperty]
    public partial bool MpvAudioExclusive { get; set; } = false;

    [ObservableProperty]
    public partial MpvLogVerbosity MpvLogVerbosity { get; set; } = MpvLogVerbosity.Warn;

    [ObservableProperty]
    public partial double SingleFastForwardAndRewindSpan { get; set; } = 15.0;

    [ObservableProperty]
    public partial bool IsPlayerSpeedEnhancement { get; set; } = false;

    [ObservableProperty]
    public partial bool IsPlayerSpeedShare { get; set; } = true;

    [ObservableProperty]
    public partial double PlayerSpeed { get; set; } = 1.0;

    [ObservableProperty]
    public partial int PlayerVolume { get; set; } = 100;

    [ObservableProperty]
    public partial bool AutoLoadHistory { get; set; } = true;

    [ObservableProperty]
    public partial bool ShouldReportProgress { get; set; } = true;

    [ObservableProperty]
    public partial PlayerDisplayMode DefaultPlayerDisplayMode { get; set; } =
        PlayerDisplayMode.Default;

    [ObservableProperty]
    public partial VideoQualityPreference PlaybackPreferQuality { get; set; } =
        VideoQualityPreference.P1080;

    [ObservableProperty]
    public partial PlayerType PlayerType { get; set; } = PlayerType.Mpv;

    [ObservableProperty]
    public partial MTCBehavior MTCBehavior { get; set; } = MTCBehavior.Manual;

    [ObservableProperty]
    public partial bool IsBottomProgressVisible { get; set; } = true;

    [ObservableProperty]
    public partial bool CopyAfterScreenshot { get; set; } = true;

    [ObservableProperty]
    public partial bool OpenAfterScreenshot { get; set; } = true;

    [ObservableProperty]
    public partial string ScreenShotFolder { get; set; } =
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            "PhoenixRead Screenshots"
        );

    // ================= 主题与外观 =================
    [ObservableProperty]
    public partial AppTheme AppTheme { get; set; } = AppTheme.Default;

    [ObservableProperty]
    public partial BackdropMaterialType BackdropMaterial { get; set; } =
        BackdropMaterialType.DesktopAcrylic;

    [ObservableProperty]
    public partial bool IsBackdropFallbackEnabled { get; set; } = true;

    [ObservableProperty]
    public partial byte BackdropLuminosityOpacity { get; set; } = 85;

    /// <summary>
    /// 窗口背景着色颜色 ARGB 值 (0xAARRGGBB).
    /// </summary>
    [ObservableProperty]
    public partial uint BackdropTintColor { get; set; } = 0xFF2C2C2C;

    [ObservableProperty]
    public partial bool UseCustomBackdropAppearance { get; set; } = false;

    [ObservableProperty]
    public partial bool IsTopNavBarShown { get; set; } = true;

    [ObservableProperty]
    public partial bool EnableAdvancedVisualEffects { get; set; } = true;

    // ================= 弹幕与字幕 =================
    [ObservableProperty]
    public partial bool IsShowDanmaku { get; set; } = true;

    [ObservableProperty]
    public partial double DanmakuOpacity { get; set; } = 1.0;

    [ObservableProperty]
    public partial double DanmakuArea { get; set; } = 1.0;

    [ObservableProperty]
    public partial double DanmakuFontSize { get; set; } = 1.0;

    [ObservableProperty]
    public partial double DanmakuSpeed { get; set; } = 1.0;

    [ObservableProperty]
    public partial double DanmakuOutlineSize { get; set; } = 1.0;

    [ObservableProperty]
    public partial string DanmakuFontFamily { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsDanmakuBold { get; set; } = true;

    [ObservableProperty]
    public partial string DanmakuColor { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsSubtitleEnabled { get; set; } = false;

    // ================= 库设置 =================
    [ObservableProperty]
    public partial string DownloadFolder { get; set; } =
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            "PhoenixRead Downloads"
        );

    [ObservableProperty]
    public partial VideoQualityPreference DownloadPreferQuality { get; set; } =
        VideoQualityPreference.P1080;

    [ObservableProperty]
    public partial bool OpenFolderAfterDownload { get; set; } = true;

    [ObservableProperty]
    public partial bool DownloadWithDanmaku { get; set; } = false;

    // ================= 交互 =================
    [ObservableProperty]
    public partial bool ShowSearchRecommend { get; set; } = false;

    [ObservableProperty]
    public partial bool HideAiGeneratedContent { get; set; } = true;

    [ObservableProperty]
    public partial bool HideWhenCloseWindow { get; set; } = false;

    /// <summary>
    /// 默认老板键组合.
    /// </summary>
    public const string DefaultBossKey = "Alt+B";

    [ObservableProperty]
    public partial bool IsBossKeyEnabled { get; set; } = false;

    [ObservableProperty]
    public partial string BossKey { get; set; } = DefaultBossKey;

    [ObservableProperty]
    public partial string LastSelectedFeaturePage { get; set; } = string.Empty;

    // ================= 窗口位置与尺寸 =================
    [ObservableProperty]
    public partial int MainWindowPositionLeft { get; set; } = 0;

    [ObservableProperty]
    public partial int MainWindowPositionTop { get; set; } = 0;

    [ObservableProperty]
    public partial double MainWindowWidth { get; set; } = 1120;

    [ObservableProperty]
    public partial double MainWindowHeight { get; set; } = 740;

    [ObservableProperty]
    public partial bool IsMainWindowMaximized { get; set; } = false;

    [ObservableProperty]
    public partial int PlayerWindowPositionLeft { get; set; } = 0;

    [ObservableProperty]
    public partial int PlayerWindowPositionTop { get; set; } = 0;

    [ObservableProperty]
    public partial double PlayerWindowWidth { get; set; } = 1120;

    [ObservableProperty]
    public partial double PlayerWindowHeight { get; set; } = 740;

    [ObservableProperty]
    public partial bool IsPlayerWindowMaximized { get; set; } = false;

    [ObservableProperty]
    public partial int GalleryWindowPositionLeft { get; set; } = 0;

    [ObservableProperty]
    public partial int GalleryWindowPositionTop { get; set; } = 0;

    [ObservableProperty]
    public partial double GalleryWindowWidth { get; set; } = 800;

    [ObservableProperty]
    public partial double GalleryWindowHeight { get; set; } = 600;

    [ObservableProperty]
    public partial bool IsGalleryWindowMaximized { get; set; } = false;

    [ObservableProperty]
    public partial int NovelWindowPositionLeft { get; set; } = 0;

    [ObservableProperty]
    public partial int NovelWindowPositionTop { get; set; } = 0;

    [ObservableProperty]
    public partial double NovelWindowWidth { get; set; } = 1180;

    [ObservableProperty]
    public partial double NovelWindowHeight { get; set; } = 760;

    [ObservableProperty]
    public partial bool IsNovelWindowMaximized { get; set; } = false;

    [ObservableProperty]
    public partial int ComicWindowPositionLeft { get; set; } = 0;

    [ObservableProperty]
    public partial int ComicWindowPositionTop { get; set; } = 0;

    [ObservableProperty]
    public partial double ComicWindowWidth { get; set; } = 1180;

    [ObservableProperty]
    public partial double ComicWindowHeight { get; set; } = 800;

    [ObservableProperty]
    public partial bool IsComicWindowMaximized { get; set; } = false;

    [ObservableProperty]
    public partial int AudiobookWindowPositionLeft { get; set; } = 0;

    [ObservableProperty]
    public partial int AudiobookWindowPositionTop { get; set; } = 0;

    [ObservableProperty]
    public partial double AudiobookWindowWidth { get; set; } = 1120;

    [ObservableProperty]
    public partial double AudiobookWindowHeight { get; set; } = 740;

    [ObservableProperty]
    public partial bool IsAudiobookWindowMaximized { get; set; } = false;

    [ObservableProperty]
    public partial int PostWindowPositionLeft { get; set; } = 0;

    [ObservableProperty]
    public partial int PostWindowPositionTop { get; set; } = 0;

    [ObservableProperty]
    public partial double PostWindowWidth { get; set; } = 1120;

    [ObservableProperty]
    public partial double PostWindowHeight { get; set; } = 760;

    [ObservableProperty]
    public partial bool IsPostWindowMaximized { get; set; } = false;

    // ================= 小说阅读器 =================
    [ObservableProperty]
    public partial NovelReaderSettings GlobalNovelReaderSettings { get; set; } = new();

    // ================= 漫画阅读器 =================
    [ObservableProperty]
    public partial ComicReaderSettings GlobalComicReaderSettings { get; set; } = new();

    // ================= 有声听书 =================
    [ObservableProperty]
    public partial AudiobookReaderSettings GlobalAudiobookReaderSettings { get; set; } = new();

    [ObservableProperty]
    public partial int LastAudiobookToneId { get; set; } = -1;

    // ================= 页面导航与栏宽 =================
    [ObservableProperty]
    public partial double LeaderboardPageNavColumnWidth { get; set; } = 0;

    [ObservableProperty]
    public partial bool IsLeaderboardPageNavColumnManualHide { get; set; } = false;

    [ObservableProperty]
    public partial double CalendarPageNavColumnWidth { get; set; } = 0;

    [ObservableProperty]
    public partial bool IsCalendarPageNavColumnManualHide { get; set; } = false;

    [ObservableProperty]
    public partial double FilterPageNavColumnWidth { get; set; } = 0;

    [ObservableProperty]
    public partial bool IsFilterPageNavColumnManualHide { get; set; } = false;

    [ObservableProperty]
    public partial double UserSpacePageNavColumnWidth { get; set; } = 0;

    [ObservableProperty]
    public partial bool IsUserSpacePageNavColumnManualHide { get; set; } = false;

    [ObservableProperty]
    public partial string UserSpacePageLastSelectedSectionId { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double SearchPageNavColumnWidth { get; set; } = 0;

    [ObservableProperty]
    public partial bool IsSearchPageNavColumnManualHide { get; set; } = false;

    [ObservableProperty]
    public partial string SearchPageLastSelectedSectionId { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double VideoPlayerPageNavColumnWidth { get; set; } = 0;

    [ObservableProperty]
    public partial bool IsVideoPlayerPageNavColumnManualHide { get; set; } = false;

    [ObservableProperty]
    public partial string VideoPlayerPageLastSelectedSectionId { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double NovelPageNavColumnWidth { get; set; } = 0;

    [ObservableProperty]
    public partial bool IsNovelPageNavColumnManualHide { get; set; } = false;

    [ObservableProperty]
    public partial string NovelPageLastSelectedSectionId { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double ComicPageNavColumnWidth { get; set; } = 0;

    [ObservableProperty]
    public partial bool IsComicPageNavColumnManualHide { get; set; } = false;

    [ObservableProperty]
    public partial string ComicPageLastSelectedSectionId { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double AudiobookPageNavColumnWidth { get; set; } = 0;

    [ObservableProperty]
    public partial bool IsAudiobookPageNavColumnManualHide { get; set; } = false;

    [ObservableProperty]
    public partial string AudiobookPageLastSelectedSectionId { get; set; } = string.Empty;

    // ================= 导航项可见性 =================
    [ObservableProperty]
    public partial bool IsHomePageVisible { get; set; } = true;

    [ObservableProperty]
    public partial bool IsLeaderboardPageVisible { get; set; } = true;

    [ObservableProperty]
    public partial bool IsCalendarPageVisible { get; set; } = true;

    [ObservableProperty]
    public partial bool IsFilterPageVisible { get; set; } = true;

    [ObservableProperty]
    public partial bool IsCommunityPageVisible { get; set; } = true;

    [ObservableProperty]
    public partial bool IsNovelDiscoverPageVisible { get; set; } = true;

    [ObservableProperty]
    public partial double NovelDiscoverPageNavColumnWidth { get; set; } = 0;

    [ObservableProperty]
    public partial bool IsNovelDiscoverPageNavColumnManualHide { get; set; } = false;

    [ObservableProperty]
    public partial bool IsComicDiscoverPageVisible { get; set; } = true;

    [ObservableProperty]
    public partial double ComicDiscoverPageNavColumnWidth { get; set; } = 0;

    [ObservableProperty]
    public partial bool IsComicDiscoverPageNavColumnManualHide { get; set; } = false;

    [ObservableProperty]
    public partial bool IsAudiobookDiscoverPageVisible { get; set; } = true;

    [ObservableProperty]
    public partial bool IsClassicDiscoverPageVisible { get; set; } = true;

    [ObservableProperty]
    public partial double ClassicDiscoverPageNavColumnWidth { get; set; } = 0;

    [ObservableProperty]
    public partial bool IsClassicDiscoverPageNavColumnManualHide { get; set; } = false;

    [ObservableProperty]
    public partial bool IsKnowledgeDiscoverPageVisible { get; set; } = true;

    [ObservableProperty]
    public partial double KnowledgeDiscoverPageNavColumnWidth { get; set; } = 0;

    [ObservableProperty]
    public partial bool IsKnowledgeDiscoverPageNavColumnManualHide { get; set; } = false;

    /// ================= 版本信息 =================
    [ObservableProperty]
    public partial string AppVersion { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string IgnoredUpdateVersion { get; set; } = string.Empty;

    /// <summary>
    /// 获取导航栏宽度.
    /// </summary>
    public double GetNavColumnWidth(string pageKey, double defaultValue) =>
        pageKey switch
        {
            "LeaderboardPage" => LeaderboardPageNavColumnWidth <= 0
                ? defaultValue
                : LeaderboardPageNavColumnWidth,
            "CalendarPage" => CalendarPageNavColumnWidth <= 0
                ? defaultValue
                : CalendarPageNavColumnWidth,
            "FilterPage" => FilterPageNavColumnWidth <= 0 ? defaultValue : FilterPageNavColumnWidth,
            "NovelDiscoverPage" => NovelDiscoverPageNavColumnWidth <= 0
                ? defaultValue
                : NovelDiscoverPageNavColumnWidth,
            "ComicDiscoverPage" => ComicDiscoverPageNavColumnWidth <= 0
                ? defaultValue
                : ComicDiscoverPageNavColumnWidth,
            "ClassicDiscoverPage" => ClassicDiscoverPageNavColumnWidth <= 0
                ? defaultValue
                : ClassicDiscoverPageNavColumnWidth,
            "KnowledgeDiscoverPage" => KnowledgeDiscoverPageNavColumnWidth <= 0
                ? defaultValue
                : KnowledgeDiscoverPageNavColumnWidth,
            "UserSpacePage" => UserSpacePageNavColumnWidth <= 0
                ? defaultValue
                : UserSpacePageNavColumnWidth,
            "SearchPage" => SearchPageNavColumnWidth <= 0 ? defaultValue : SearchPageNavColumnWidth,
            "VideoPlayerPage" => VideoPlayerPageNavColumnWidth <= 0
                ? defaultValue
                : VideoPlayerPageNavColumnWidth,
            "NovelPage" => NovelPageNavColumnWidth <= 0 ? defaultValue : NovelPageNavColumnWidth,
            "ComicPage" => ComicPageNavColumnWidth <= 0 ? defaultValue : ComicPageNavColumnWidth,
            "AudiobookPage" => AudiobookPageNavColumnWidth <= 0
                ? defaultValue
                : AudiobookPageNavColumnWidth,
            _ => defaultValue,
        };

    /// <summary>
    /// 设置导航栏宽度.
    /// </summary>
    public void SetNavColumnWidth(string pageKey, double value)
    {
        switch (pageKey)
        {
            case "LeaderboardPage":
                LeaderboardPageNavColumnWidth = value;
                break;
            case "CalendarPage":
                CalendarPageNavColumnWidth = value;
                break;
            case "FilterPage":
                FilterPageNavColumnWidth = value;
                break;
            case "NovelDiscoverPage":
                NovelDiscoverPageNavColumnWidth = value;
                break;
            case "ComicDiscoverPage":
                ComicDiscoverPageNavColumnWidth = value;
                break;
            case "ClassicDiscoverPage":
                ClassicDiscoverPageNavColumnWidth = value;
                break;
            case "KnowledgeDiscoverPage":
                KnowledgeDiscoverPageNavColumnWidth = value;
                break;
            case "UserSpacePage":
                UserSpacePageNavColumnWidth = value;
                break;
            case "SearchPage":
                SearchPageNavColumnWidth = value;
                break;
            case "VideoPlayerPage":
                VideoPlayerPageNavColumnWidth = value;
                break;
            case "NovelPage":
                NovelPageNavColumnWidth = value;
                break;
            case "ComicPage":
                ComicPageNavColumnWidth = value;
                break;
            case "AudiobookPage":
                AudiobookPageNavColumnWidth = value;
                break;
        }
    }

    /// <summary>
    /// 获取导航栏是否手动隐藏.
    /// </summary>
    public bool GetNavColumnManualHide(string pageKey, bool defaultValue) =>
        pageKey switch
        {
            "LeaderboardPage" => IsLeaderboardPageNavColumnManualHide,
            "CalendarPage" => IsCalendarPageNavColumnManualHide,
            "FilterPage" => IsFilterPageNavColumnManualHide,
            "NovelDiscoverPage" => IsNovelDiscoverPageNavColumnManualHide,
            "ComicDiscoverPage" => IsComicDiscoverPageNavColumnManualHide,
            "ClassicDiscoverPage" => IsClassicDiscoverPageNavColumnManualHide,
            "KnowledgeDiscoverPage" => IsKnowledgeDiscoverPageNavColumnManualHide,
            "UserSpacePage" => IsUserSpacePageNavColumnManualHide,
            "SearchPage" => IsSearchPageNavColumnManualHide,
            "VideoPlayerPage" => IsVideoPlayerPageNavColumnManualHide,
            "NovelPage" => IsNovelPageNavColumnManualHide,
            "ComicPage" => IsComicPageNavColumnManualHide,
            "AudiobookPage" => IsAudiobookPageNavColumnManualHide,
            _ => defaultValue,
        };

    /// <summary>
    /// 设置导航栏是否手动隐藏.
    /// </summary>
    public void SetNavColumnManualHide(string pageKey, bool value)
    {
        switch (pageKey)
        {
            case "LeaderboardPage":
                IsLeaderboardPageNavColumnManualHide = value;
                break;
            case "CalendarPage":
                IsCalendarPageNavColumnManualHide = value;
                break;
            case "FilterPage":
                IsFilterPageNavColumnManualHide = value;
                break;
            case "NovelDiscoverPage":
                IsNovelDiscoverPageNavColumnManualHide = value;
                break;
            case "ComicDiscoverPage":
                IsComicDiscoverPageNavColumnManualHide = value;
                break;
            case "ClassicDiscoverPage":
                IsClassicDiscoverPageNavColumnManualHide = value;
                break;
            case "KnowledgeDiscoverPage":
                IsKnowledgeDiscoverPageNavColumnManualHide = value;
                break;
            case "UserSpacePage":
                IsUserSpacePageNavColumnManualHide = value;
                break;
            case "SearchPage":
                IsSearchPageNavColumnManualHide = value;
                break;
            case "VideoPlayerPage":
                IsVideoPlayerPageNavColumnManualHide = value;
                break;
            case "NovelPage":
                IsNovelPageNavColumnManualHide = value;
                break;
            case "ComicPage":
                IsComicPageNavColumnManualHide = value;
                break;
            case "AudiobookPage":
                IsAudiobookPageNavColumnManualHide = value;
                break;
        }
    }

    /// <summary>
    /// 获取页面是否可见.
    /// </summary>
    public bool GetPageVisible(Type pageType)
    {
        string name = pageType.Name;
        return name switch
        {
            "HomePage" => IsHomePageVisible,
            "LeaderboardPage" => IsLeaderboardPageVisible,
            "CalendarPage" => IsCalendarPageVisible,
            "FilterPage" => IsFilterPageVisible,
            "CommunityPage" => IsCommunityPageVisible,
            "NovelDiscoverPage" => IsNovelDiscoverPageVisible,
            "ComicDiscoverPage" => IsComicDiscoverPageVisible,
            "AudiobookDiscoverPage" => IsAudiobookDiscoverPageVisible,
            "ClassicDiscoverPage" => IsClassicDiscoverPageVisible,
            "KnowledgeDiscoverPage" => IsKnowledgeDiscoverPageVisible,
            _ => true,
        };
    }
}
