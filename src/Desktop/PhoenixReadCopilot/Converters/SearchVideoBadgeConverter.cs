using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    private static readonly Color _videoDurationBadgeColor = Color.FromArgb(0x99, 0x00, 0x00, 0x00);

    /// <summary>
    /// 搜索视频卡片角标背景画刷.
    /// </summary>
    public static Brush? SearchVideoBadgeBackground(bool isAlbum) =>
        isAlbum
            ? Application.Current.Resources["AccentFillColorDefaultBrush"] as Brush
            : ColorToBrush(_videoDurationBadgeColor);
}
