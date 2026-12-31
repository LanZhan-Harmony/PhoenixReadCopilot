using Microsoft.UI.Xaml.Media.Imaging;

namespace PhoenixReadCopilot.Helpers.Media;

/// <summary>
/// 轻量级 UI 线程 BitmapImage 复用缓存，避免高频绑定与列表复用反复创建 BitmapImage.
/// </summary>
internal static class BitmapImageCacheHelper
{
    private const int MaxLruEntries = 256;

    private static readonly Dictionary<(string Uri, int Width), BitmapImage> LocalEmojiCache = [];
    private static readonly Dictionary<
        (string Uri, int Width),
        LinkedListNode<CacheEntry>
    > LruMap = [];
    private static readonly LinkedList<CacheEntry> LruList = new();

    /// <summary>
    /// 获取或创建本地固定表情 BitmapImage（集合小且固定，常驻复用）.
    /// </summary>
    public static BitmapImage GetOrCreateLocalEmoji(Uri uri, int decodePixelWidth)
    {
        (string Uri, int Width) key = (uri.AbsoluteUri, decodePixelWidth);
        if (LocalEmojiCache.TryGetValue(key, out BitmapImage? cached))
        {
            return cached;
        }

        BitmapImage bitmap = CreateBitmap(uri, decodePixelWidth, autoPlay: true);
        LocalEmojiCache[key] = bitmap;
        return bitmap;
    }

    /// <summary>
    /// 获取或创建带容量上限 LRU 的 BitmapImage（用于头像、远端表情等）.
    /// </summary>
    public static BitmapImage GetOrCreate(Uri uri, int decodePixelWidth, bool autoPlay = false)
    {
        (string Uri, int Width) key = (uri.AbsoluteUri, decodePixelWidth);
        if (LruMap.TryGetValue(key, out LinkedListNode<CacheEntry>? existing))
        {
            LruList.Remove(existing);
            LruList.AddFirst(existing);
            return existing.Value.Bitmap;
        }

        BitmapImage bitmap = CreateBitmap(uri, decodePixelWidth, autoPlay);
        LinkedListNode<CacheEntry> node = LruList.AddFirst(new CacheEntry(key, bitmap));
        LruMap[key] = node;

        while (LruList.Count > MaxLruEntries && LruList.Last is { } oldest)
        {
            LruList.RemoveLast();
            LruMap.Remove(oldest.Value.Key);
        }

        return bitmap;
    }

    private static BitmapImage CreateBitmap(Uri uri, int decodePixelWidth, bool autoPlay)
    {
        BitmapImage bitmap = new()
        {
            DecodePixelType = DecodePixelType.Logical,
            AutoPlay = autoPlay,
        };
        if (decodePixelWidth > 0)
        {
            bitmap.DecodePixelWidth = decodePixelWidth;
        }

        bitmap.UriSource = uri;
        return bitmap;
    }

    private sealed class CacheEntry((string Uri, int Width) key, BitmapImage bitmap)
    {
        public (string Uri, int Width) Key { get; } = key;
        public BitmapImage Bitmap { get; } = bitmap;
    }
}
