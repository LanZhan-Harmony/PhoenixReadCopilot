using Microsoft.UI.Xaml.Media.Imaging;
using PhoenixReadCopilot.Helpers.Media;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    /// <summary>
    /// 将链接字符串转换为复用的位图.
    /// </summary>
    public static BitmapImage? StringToBitmap(string? url, int decodePixelWidth = 0)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            return BitmapImageCacheHelper.GetOrCreate(uri, decodePixelWidth);
        }
        return null;
    }

    /// <summary>
    /// 将 Uri 转换为复用的位图.
    /// </summary>
    public static BitmapImage? UriToBitmap(Uri? uri, int decodePixelWidth = 0)
    {
        if (uri is null)
        {
            return null;
        }
        return BitmapImageCacheHelper.GetOrCreate(uri, decodePixelWidth);
    }
}
