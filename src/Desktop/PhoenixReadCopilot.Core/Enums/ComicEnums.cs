namespace PhoenixReadCopilot.Core.Enums;

/// <summary>
/// 漫画显示宽度模式.
/// </summary>
public enum ComicWidthMode
{
    FitWidth = 0,
    CustomPercent = 1,
    MaxPixelWidth = 2,
}

/// <summary>
/// 漫画阅读画布背景主题.
/// </summary>
public enum ComicCanvasTheme
{
    System = 0,
    Light = 1,
    Dark = 2,
    Black = 3,
    Custom = 4,
}

/// <summary>
/// 漫画页右栏分区类型.
/// </summary>
public enum ComicSectionType
{
    Catalog = 0,
    Detail = 1,
    Bookmark = 2,
    Recommended = 3,
    RelatedNovel = 4,
}
