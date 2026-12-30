using Microsoft.UI.Xaml;
using PhoenixReadCopilot.Strings;
using Symbol = FluentIcons.Common.Symbol;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    /// <summary>
    /// 预约按钮图标（未预约 / 已预约，使用 CheckmarkCircle）.
    /// </summary>
    public static Symbol ReservationActionSymbol(bool isReserved) =>
        isReserved ? Symbol.CheckmarkCircle : Symbol.CalendarClock;

    /// <summary>
    /// 预约按钮文案（未预约 / 已预约）.
    /// </summary>
    public static string ReservationActionText(bool isReserved) =>
        isReserved ? Resources.Reserved : Resources.Reserve;

    /// <summary>
    /// 预约按钮是否可用（提交中禁用）.
    /// </summary>
    public static bool ReservationActionEnabled(bool isReserving) => !isReserving;

    /// <summary>
    /// 预约按钮样式.
    /// </summary>
    public static Style? ReservationActionStyle(bool isReserved) =>
        Application.Current.Resources[isReserved ? "DefaultButtonStyle" : "AccentButtonStyle"]
        as Style;
}
