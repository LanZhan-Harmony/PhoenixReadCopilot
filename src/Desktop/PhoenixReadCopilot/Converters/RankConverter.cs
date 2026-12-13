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
    /// 是否为榜单前三名的可见性.
    /// </summary>
    public static Visibility TopThreeRankToVisibility(int rank) =>
        rank is >= 1 and <= 3 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// 是否为前三名之外排名的可见性.
    /// </summary>
    public static Visibility OtherRankToVisibility(int rank) =>
        rank is >= 1 and <= 3 ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>
    /// 榜单前三名金/银/铜徽章背景画刷.
    /// </summary>
    public static Brush? TopRankBadgeBackground(int rank) =>
        rank switch
        {
            1 => ColorToBrush(_goldRankColor),
            2 => ColorToBrush(_silverRankColor),
            3 => ColorToBrush(_bronzeRankColor),
            _ => null,
        };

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
    /// 短剧榜单排名数字字重.
    /// </summary>
    public static FontWeight DramaRankBadgeFontWeight(int rank) =>
        rank is >= 1 and <= 3 ? FontWeights.Bold : FontWeights.SemiBold;

    /// <summary>
    /// 榜单排名数字文本.
    /// </summary>
    public static string RankToText(int rank) => rank > 0 ? rank.ToString() : string.Empty;
}
