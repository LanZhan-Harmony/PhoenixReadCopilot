namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    /// <summary>
    /// 将字符串转换为 Uri.
    /// </summary>
    public static Uri? StringToUri(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ? uri : null;
}
