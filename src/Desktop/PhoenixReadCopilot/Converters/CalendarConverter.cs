using System.Windows.Input;
using FluentIcons.Common;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using PhoenixReadCopilot.Strings;
using Windows.UI;
using Symbol = FluentIcons.Common.Symbol;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    private static readonly Color _upcomingBadgeBackgroundColor = Color.FromArgb(
        0xB0,
        0x00,
        0x00,
        0x00
    );

    /// <summary>
    /// 上新日历状态徽章背景画刷.
    /// </summary>
    public static Brush? CalendarBadgeBackground(bool isOnline) =>
        isOnline
            ? Application.Current.Resources["AccentFillColorDefaultBrush"] as Brush
            : ColorToBrush(_upcomingBadgeBackgroundColor);

    /// <summary>
    /// 上新日历状态徽章前景画刷.
    /// </summary>
    public static Brush? CalendarBadgeForeground(bool isOnline) =>
        isOnline
            ? Application.Current.Resources["TextOnAccentFillColorPrimaryBrush"] as Brush
            : ColorToBrush(Colors.White);

    /// <summary>
    /// 上新日历操作按钮命令.
    /// </summary>
    public static ICommand CalendarActionCommand(
        bool isOnline,
        ICommand playCommand,
        ICommand toggleReservationCommand
    ) => isOnline ? playCommand : toggleReservationCommand;

    /// <summary>
    /// 上新日历操作按钮是否可用.
    /// </summary>
    public static bool CalendarActionEnabled(bool isOnline, bool isReserving) =>
        isOnline || !isReserving;

    /// <summary>
    /// 上新日历操作按钮图标.
    /// </summary>
    public static Symbol CalendarActionSymbol(bool isOnline, bool isReserved) =>
        isOnline ? Symbol.Play : (isReserved ? Symbol.CheckmarkCircle : Symbol.CalendarClock);

    /// <summary>
    /// 上新日历操作按钮图标填充样式.
    /// </summary>
    public static IconVariant CalendarActionIconVariant(bool isOnline) =>
        isOnline ? IconVariant.Filled : IconVariant.Regular;

    /// <summary>
    /// 上新日历操作按钮文案.
    /// </summary>
    public static string CalendarActionText(bool isOnline, bool isReserved) =>
        isOnline ? Resources.PlayNow : (isReserved ? Resources.Reserved : Resources.Reserve);

    /// <summary>
    /// 上新日历操作按钮样式.
    /// </summary>
    public static Style? CalendarActionStyle(bool isOnline, bool isReserved) =>
        Application.Current.Resources[
            isOnline || !isReserved ? "AccentButtonStyle" : "DefaultButtonStyle"
        ] as Style;

    /// <summary>
    /// 上新日历操作按钮内容前景画刷（仅已预约状态覆盖，其余回退至 Button 默认前景）.
    /// </summary>
    public static Brush? CalendarActionContentBrush(bool isOnline, bool isReserved) =>
        !isOnline && isReserved
            ? Application.Current.Resources["AccentTextFillColorPrimaryBrush"] as Brush
            : Application.Current.Resources["TextOnAccentFillColorPrimaryBrush"] as Brush;
}
