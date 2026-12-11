using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.Text;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    private static readonly Color _goldRankColor = Color.FromArgb(0xFF, 0xFF, 0xB8, 0x00);
    private static readonly Color _silverRankColor = Color.FromArgb(0xFF, 0x94, 0xA3, 0xB8);
    private static readonly Color _bronzeRankColor = Color.FromArgb(0xFF, 0xD9, 0x77, 0x06);

    /// <summary>
    /// 演员榜单排名徽章背景画刷.
    /// </summary>
    public static Brush? ActorRankBadgeBackground(int rank) =>
        rank switch
        {
            1 => ColorToBrush(_goldRankColor),
            2 => ColorToBrush(_silverRankColor),
            3 => ColorToBrush(_bronzeRankColor),
            _ => Application.Current.Resources["SubtleFillColorSecondaryBrush"] as Brush,
        };

    /// <summary>
    /// 演员榜单排名徽章前景画刷.
    /// </summary>
    public static Brush? ActorRankBadgeForeground(int rank) =>
        rank is >= 1 and <= 3
            ? ColorToBrush(Colors.White)
            : Application.Current.Resources["TextFillColorSecondaryBrush"] as Brush;

    /// <summary>
    /// 演员榜单排名数字字号.
    /// </summary>
    public static double ActorRankBadgeFontSize(int rank) => rank is >= 1 and <= 3 ? 15d : 14d;

    /// <summary>
    /// 演员榜单排名数字字重.
    /// </summary>
    public static FontWeight ActorRankBadgeFontWeight(int rank) =>
        rank is >= 1 and <= 3 ? FontWeights.Bold : FontWeights.SemiBold;

    /// <summary>
    /// 短剧榜单排名徽章背景画刷.
    /// </summary>
    public static Brush? DramaRankBadgeBackground(int rank) =>
        rank switch
        {
            1 => ColorToBrush(_goldRankColor),
            2 => ColorToBrush(_silverRankColor),
            3 => ColorToBrush(_bronzeRankColor),
            _ => Application.Current.Resources["AccentFillColorDefaultBrush"] as Brush,
        };

    /// <summary>
    /// 短剧榜单排名数字字重.
    /// </summary>
    public static FontWeight DramaRankBadgeFontWeight(int rank) =>
        rank is >= 1 and <= 3 ? FontWeights.Bold : FontWeights.SemiBold;

    /// <summary>
    /// 榜单排名数字文本.
    /// </summary>
    public static string RankToText(int rank) => rank > 0 ? rank.ToString() : string.Empty;
}
