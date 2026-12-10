using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    private static readonly Color _videoDurationBadgeColor = Color.FromArgb(0x99, 0x00, 0x00, 0x00);
    private static readonly Color _novelBadgeColor = Color.FromArgb(0xCC, 0x1E, 0x6B, 0x52);
    private static readonly Color _comicBadgeColor = Color.FromArgb(0xCC, 0x7B, 0x3F, 0xA0);
    private static readonly Color _audiobookBadgeColor = Color.FromArgb(0xCC, 0xB4, 0x53, 0x09);

    /// <summary>
    /// 搜索视频卡片角标背景画刷.
    /// </summary>
    public static Brush? SearchVideoBadgeBackground(bool isAlbum) =>
        isAlbum
            ? Application.Current.Resources["AccentFillColorDefaultBrush"] as Brush
            : ColorToBrush(_videoDurationBadgeColor);

    /// <summary>
    /// 书籍左下角角标背景画刷（按小说/漫画区分颜色）.
    /// </summary>
    public static Brush BookBadgeBackground(bool isComic) =>
        ColorToBrush(isComic ? _comicBadgeColor : _novelBadgeColor);

    /// <summary>
    /// 听书左下角角标背景画刷.
    /// </summary>
    public static Brush AudiobookBadgeBackground() => ColorToBrush(_audiobookBadgeColor);
}
