using System.Windows.Input;
using FluentIcons.Common;
using Microsoft.UI.Xaml;
using PhoenixReadCopilot.Strings;
using Symbol = FluentIcons.Common.Symbol;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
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
}
