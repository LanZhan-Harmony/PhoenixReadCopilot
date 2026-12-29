using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Windows.Foundation;
using Windows.Graphics;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.UI;

namespace PhoenixReadCopilot.Helpers.Media;

/// <summary>
/// 封面八叉树取色与高斯模糊背景生成工具（基于项目已传递引入的 Win2D 1.4.0，兼容 NativeAOT）.
/// </summary>
internal static class CoverVisualHelper
{
    /// <summary>
    /// 从图片字节数组中通过八叉树算法提取主色调列表.
    /// </summary>
    public static async Task<List<Color>> ExtractColorsAsync(
        byte[] imageBytes,
        int maxColors = 6,
        CancellationToken cancellationToken = default
    )
    {
        if (imageBytes.Length == 0)
        {
            return [];
        }

        try
        {
            CanvasDevice device = CanvasDevice.GetSharedDevice();
            using MemoryStream stream = new(imageBytes, writable: false);
            using IRandomAccessStream randomStream = stream.AsRandomAccessStream();
            using CanvasBitmap bitmap = await CanvasBitmap
                .LoadAsync(device, randomStream)
                .AsTask(cancellationToken)
                .ConfigureAwait(false);

            SizeInt32 scaled = GetScaledSize(
                new SizeInt32
                {
                    Width = Math.Max(1, (int)bitmap.SizeInPixels.Width),
                    Height = Math.Max(1, (int)bitmap.SizeInPixels.Height),
                },
                96
            );

            using CanvasRenderTarget target = new(device, scaled.Width, scaled.Height, 96);
            using (CanvasDrawingSession session = target.CreateDrawingSession())
            {
                session.DrawImage(bitmap, new Rect(0, 0, scaled.Width, scaled.Height));
            }

            Color[] pixels = target.GetPixelColors();
            return ExtractColorsUsingOctree(pixels, Math.Clamp(maxColors, 2, 12));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"[CoverVisualHelper] ExtractColorsAsync failed: {ex}"
            );
            return [];
        }
    }

    /// <summary>
    /// 从提取出的主色列表生成适合背景展示的渐变色（根据深浅主题钳制明度与饱和度保证文字可读且色调明显）.
    /// </summary>
    public static List<Color> BuildBackgroundGradientColors(
        IReadOnlyList<Color> colors,
        bool isDarkTheme
    )
    {
        if (colors.Count == 0)
        {
            return isDarkTheme
                ? [Color.FromArgb(255, 42, 46, 62), Color.FromArgb(255, 22, 24, 34)]
                : [Color.FromArgb(255, 214, 224, 240), Color.FromArgb(255, 236, 240, 248)];
        }

        Color[] sorted = [.. colors.OrderBy(CalculateLuminance)];
        int count = Math.Min(sorted.Length, 3);
        int startIndex = Math.Max(0, (sorted.Length - count) / 2);
        List<Color> result = [with(count)];

        for (int i = 0; i < count; i++)
        {
            Color c = sorted[startIndex + i];
            (float h, float s, float v) = ColorToHsv(c);
            if (isDarkTheme)
            {
                s = Math.Clamp(s * 0.85f, 0.22f, 0.65f);
                v = Math.Clamp(v * 0.58f, 0.20f, 0.44f);
            }
            else
            {
                s = Math.Clamp(s * 0.65f, 0.18f, 0.48f);
                v = Math.Clamp(v * 0.20f + 0.74f, 0.74f, 0.92f);
            }

            result.Add(HsvToColor(h, s, v));
        }

        if (result.Count == 1)
        {
            result.Add(result[0]);
        }

        return result;
    }

    /// <summary>
    /// 使用 Win2D GaussianBlurEffect 生成低分辨率高半径模糊封面像素数据，供 SoftwareBitmapSource 渲染.
    /// </summary>
    public static async Task<SoftwareBitmap?> CreateBlurredCoverBitmapAsync(
        byte[] imageBytes,
        int maxDimension = 180,
        float blurAmount = 22f,
        CancellationToken cancellationToken = default
    )
    {
        if (imageBytes.Length == 0)
        {
            return null;
        }

        try
        {
            CanvasDevice device = CanvasDevice.GetSharedDevice();
            using MemoryStream stream = new(imageBytes, writable: false);
            using IRandomAccessStream randomStream = stream.AsRandomAccessStream();
            using CanvasBitmap bitmap = await CanvasBitmap
                .LoadAsync(device, randomStream)
                .AsTask(cancellationToken)
                .ConfigureAwait(false);

            SizeInt32 scaled = GetScaledSize(
                new SizeInt32
                {
                    Width = Math.Max(1, (int)bitmap.SizeInPixels.Width),
                    Height = Math.Max(1, (int)bitmap.SizeInPixels.Height),
                },
                maxDimension
            );

            using CanvasRenderTarget scaledTarget = new(device, scaled.Width, scaled.Height, 96);
            using (CanvasDrawingSession session = scaledTarget.CreateDrawingSession())
            {
                session.DrawImage(bitmap, new Rect(0, 0, scaled.Width, scaled.Height));
            }

            using CanvasRenderTarget blurredTarget = new(device, scaled.Width, scaled.Height, 96);
            using (GaussianBlurEffect blur = new())
            {
                blur.Source = scaledTarget;
                blur.BlurAmount = blurAmount;
                blur.BorderMode = EffectBorderMode.Hard;
                blur.Optimization = EffectOptimization.Speed;

                using CanvasDrawingSession session = blurredTarget.CreateDrawingSession();
                session.DrawImage(blur);
            }

            byte[] bgraBytes = blurredTarget.GetPixelBytes();
            SoftwareBitmap softwareBitmap = new(
                BitmapPixelFormat.Bgra8,
                scaled.Width,
                scaled.Height,
                BitmapAlphaMode.Premultiplied
            );
            softwareBitmap.CopyFromBuffer(bgraBytes.AsBuffer());
            return softwareBitmap;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"[CoverVisualHelper] CreateBlurredCoverBitmapAsync failed: {ex}"
            );
            return null;
        }
    }

    private static SizeInt32 GetScaledSize(SizeInt32 originalSize, int maxDimension)
    {
        float scale = Math.Min(
            (float)maxDimension / originalSize.Width,
            (float)maxDimension / originalSize.Height
        );
        return scale >= 1f
            ? originalSize
            : new SizeInt32
            {
                Width = Math.Max(1, (int)(originalSize.Width * scale)),
                Height = Math.Max(1, (int)(originalSize.Height * scale)),
            };
    }

    private static List<Color> ExtractColorsUsingOctree(Color[] pixels, int maxColors)
    {
        OctreeQuantizer quantizer = new();
        foreach (Color pixel in pixels)
        {
            if (pixel.A < 128)
            {
                continue;
            }

            // 过滤极黑极白像素以获得更具代表性的封面主色
            double lum = CalculateLuminance(pixel);
            if (lum is < 0.04 or > 0.96)
            {
                continue;
            }

            quantizer.AddColor(pixel);
        }

        List<Color> palette = quantizer.GetPalette(maxColors);
        if (palette.Count == 0 && pixels.Length > 0)
        {
            OctreeQuantizer fallback = new();
            foreach (Color pixel in pixels)
            {
                if (pixel.A >= 128)
                {
                    fallback.AddColor(pixel);
                }
            }

            palette = fallback.GetPalette(maxColors);
        }

        return palette;
    }

    private static double CalculateLuminance(Color c) =>
        (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255d;

    private static (float H, float S, float V) ColorToHsv(Color color)
    {
        float r = color.R / 255f;
        float g = color.G / 255f;
        float b = color.B / 255f;
        float max = Math.Max(r, Math.Max(g, b));
        float min = Math.Min(r, Math.Min(g, b));
        float delta = max - min;

        float hue = 0f;
        if (delta > 0f)
        {
            if (max == r)
            {
                hue = ((g - b) / delta) % 6f;
            }
            else if (max == g)
            {
                hue = (b - r) / delta + 2f;
            }
            else
            {
                hue = (r - g) / delta + 4f;
            }

            hue *= 60f;
            if (hue < 0f)
            {
                hue += 360f;
            }
        }

        float sat = max == 0f ? 0f : delta / max;
        return (hue, sat, max);
    }

    private static Color HsvToColor(float h, float s, float v)
    {
        float c = v * s;
        float x = c * (1f - Math.Abs((h / 60f) % 2f - 1f));
        float m = v - c;

        (float r, float g, float b) = h switch
        {
            < 60f => (c, x, 0f),
            < 120f => (x, c, 0f),
            < 180f => (0f, c, x),
            < 240f => (0f, x, c),
            < 300f => (x, 0f, c),
            _ => (c, 0f, x),
        };

        return Color.FromArgb(
            255,
            (byte)Math.Clamp((r + m) * 255f, 0f, 255f),
            (byte)Math.Clamp((g + m) * 255f, 0f, 255f),
            (byte)Math.Clamp((b + m) * 255f, 0f, 255f)
        );
    }

    private sealed class OctreeQuantizer
    {
        private const int MaxDepth = 7;
        private readonly Node _root = new();
        private readonly List<Node>[] _reducible =
        [
            .. Enumerable.Range(0, MaxDepth + 1).Select(_ => new List<Node>()),
        ];
        private int _leafCount;

        public void AddColor(Color color)
        {
            AddColorInternal(_root, color, 0);
        }

        public List<Color> GetPalette(int maxColors)
        {
            while (_leafCount > maxColors && Reduce()) { }

            List<Node> leaves = [];
            CollectLeaves(_root, leaves);
            return
            [
                .. leaves
                    .Where(n => n.PixelCount > 0)
                    .OrderByDescending(n => n.PixelCount)
                    .Take(maxColors)
                    .Select(n =>
                        Color.FromArgb(
                            255,
                            (byte)(n.Red / n.PixelCount),
                            (byte)(n.Green / n.PixelCount),
                            (byte)(n.Blue / n.PixelCount)
                        )
                    ),
            ];
        }

        private void AddColorInternal(Node node, Color color, int level)
        {
            if (node.IsLeaf)
            {
                node.Red += color.R;
                node.Green += color.G;
                node.Blue += color.B;
                node.PixelCount++;
                return;
            }

            int shift = 7 - level;
            int index =
                (((color.R >> shift) & 1) << 2)
                | (((color.G >> shift) & 1) << 1)
                | ((color.B >> shift) & 1);

            if (node.Children[index] is null)
            {
                Node child = new() { IsLeaf = level == MaxDepth - 1 };
                node.Children[index] = child;
                if (child.IsLeaf)
                {
                    _leafCount++;
                }
                else
                {
                    _reducible[level + 1].Add(child);
                }
            }

            AddColorInternal(node.Children[index]!, color, level + 1);
        }

        private bool Reduce()
        {
            int level = MaxDepth - 1;
            while (level >= 0 && _reducible[level].Count == 0)
            {
                level--;
            }

            if (level < 0)
            {
                return false;
            }

            List<Node> bucket = _reducible[level];
            Node node = bucket[^1];
            bucket.RemoveAt(bucket.Count - 1);

            int removed = 0;
            for (int i = 0; i < 8; i++)
            {
                if (node.Children[i] is { } child)
                {
                    node.Red += child.Red;
                    node.Green += child.Green;
                    node.Blue += child.Blue;
                    node.PixelCount += child.PixelCount;
                    node.Children[i] = null;
                    removed++;
                }
            }

            node.IsLeaf = true;
            _leafCount -= Math.Max(0, removed - 1);
            return true;
        }

        private static void CollectLeaves(Node node, List<Node> output)
        {
            if (node.IsLeaf)
            {
                output.Add(node);
                return;
            }

            for (int i = 0; i < 8; i++)
            {
                if (node.Children[i] is { } child)
                {
                    CollectLeaves(child, output);
                }
            }
        }

        private sealed class Node
        {
            public bool IsLeaf { get; set; }
            public long Red { get; set; }
            public long Green { get; set; }
            public long Blue { get; set; }
            public int PixelCount { get; set; }
            public Node?[] Children { get; } = new Node?[8];
        }
    }
}
