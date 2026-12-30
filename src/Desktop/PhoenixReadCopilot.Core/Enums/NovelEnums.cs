namespace PhoenixReadCopilot.Core.Enums;

/// <summary>
/// 小说阅读模式.
/// </summary>
public enum NovelReaderMode
{
    Paged = 0,
    Scroll = 1,
}

/// <summary>
/// 小说分页栏数布局.
/// </summary>
public enum NovelColumnLayout
{
    Auto = 0,
    Single = 1,
    Double = 2,
}

/// <summary>
/// 小说翻页过渡效果.
/// </summary>
public enum NovelPageTransition
{
    Slide = 0,
    Fade = 1,
    None = 2,
}

/// <summary>
/// 小说正文预设主题.
/// </summary>
public enum NovelThemePreset
{
    System = 0,
    Parchment = 1,
    Mint = 2,
    Sepia = 3,
    Dark = 4,
    White = 5,
    Custom = 6,
}

/// <summary>
/// 小说正文对齐方式.
/// </summary>
public enum NovelTextAlignment
{
    Justify = 0,
    Left = 1,
}

/// <summary>
/// 小说页右栏分区类型.
/// </summary>
public enum NovelSectionType
{
    Catalog = 0,
    Detail = 1,
    Bookmark = 2,
    SameAuthor = 3,
    Related = 4,
    Adaptation = 5,
    SameCopyrightOwner = 6,
}
