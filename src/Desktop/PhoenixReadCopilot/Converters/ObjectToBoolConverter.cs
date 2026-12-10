namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    /// <summary>
    /// 对布尔值取反.
    /// </summary>
    public static bool InvertBool(bool value) => !value;

    /// <summary>
    /// 数量大于 0 时转换为布尔值.
    /// </summary>
    public static bool IntCountToBool(int count) => count > 0;

    /// <summary>
    /// 数量大于 0 时转换为布尔值.
    /// </summary>
    public static bool LongCountToBool(long count) => count > 0;
}
