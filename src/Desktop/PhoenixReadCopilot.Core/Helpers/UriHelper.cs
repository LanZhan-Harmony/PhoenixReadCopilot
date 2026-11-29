namespace PhoenixReadCopilot.Core.Helpers;

/// <summary>
/// Uri 解析辅助类.
/// </summary>
public static class UriHelper
{
    /// <summary>
    /// 尝试将字符串解析为绝对路径的 <see cref="Uri"/>，无效或为空时返回 <see langword="null"/>.
    /// </summary>
    public static Uri? TryCreateAbsolute(string? url) =>
        !string.IsNullOrWhiteSpace(url) && Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
            ? uri
            : null;
}
