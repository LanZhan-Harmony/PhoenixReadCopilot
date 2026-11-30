using Microsoft.UI.Xaml.Media.Imaging;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    /// <summary>
    /// 将链接字符串转换为位图.
    /// </summary>
    public static BitmapImage? StringToBitmap(string? url, int decodePixelWidth = 0)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            if (decodePixelWidth > 0)
            {
                return new BitmapImage(uri)
                {
                    DecodePixelType = DecodePixelType.Logical,
                    DecodePixelWidth = decodePixelWidth,
                };
            }
            return new BitmapImage(uri) { DecodePixelType = DecodePixelType.Logical };
        }
        return null;
    }

    /// <summary>
    /// 将 Uri 转换为位图.
    /// </summary>
    public static BitmapImage? UriToBitmap(Uri? uri, int decodePixelWidth = 0)
    {
        if (uri is null)
        {
            return null;
        }
        if (decodePixelWidth > 0)
        {
            return new BitmapImage(uri)
            {
                DecodePixelType = DecodePixelType.Logical,
                DecodePixelWidth = decodePixelWidth,
            };
        }
        return new BitmapImage(uri) { DecodePixelType = DecodePixelType.Logical };
    }
}
