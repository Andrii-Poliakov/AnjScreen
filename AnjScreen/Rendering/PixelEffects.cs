using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AnjScreen.Models;

namespace AnjScreen.Rendering;

/// <summary>
/// Whole-image pixelate and blur, cached per source image and strength. A redaction draws the cached image
/// clipped to its area, so dragging or resizing it is cheap and the blocks stay aligned to the picture.
/// </summary>
public static class PixelEffects
{
    private static readonly ConditionalWeakTable<BitmapSource, ConcurrentDictionary<(RedactMode Mode, int Size), BitmapSource>> Cache = new();

    /// <summary>The effect applied to all of <paramref name="source"/>; same pixel size, frozen.</summary>
    public static BitmapSource Get(BitmapSource source, RedactMode mode, int size)
    {
        var perImage = Cache.GetValue(source, _ => new ConcurrentDictionary<(RedactMode, int), BitmapSource>());
        return perImage.GetOrAdd((mode, size), key => Create(source, key.Mode, key.Size));
    }

    private static BitmapSource Create(BitmapSource source, RedactMode mode, int size)
    {
        int width = source.PixelWidth, height = source.PixelHeight;
        int stride = width * 4;
        var pixels = new byte[stride * height];
        BitmapSource bgra = source.Format == PixelFormats.Bgra32 || source.Format == PixelFormats.Pbgra32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        bgra.CopyPixels(pixels, stride, 0);

        if (mode == RedactMode.Pixelate)
        {
            Pixelate(pixels, width, height, Math.Max(2, size));
        }
        else
        {
            // Three box blurs come close to a Gaussian blur.
            int radius = Math.Max(1, size / 2);
            for (int pass = 0; pass < 3; pass++)
            {
                BoxBlur(pixels, width, height, radius);
            }
        }

        var result = BitmapSource.Create(width, height, 96, 96, bgra.Format, null, pixels, stride);
        result.Freeze();
        return result;
    }

    /// <summary>Each block becomes the average of its pixels. Blocks start at the image's top-left corner.</summary>
    internal static void Pixelate(byte[] pixels, int width, int height, int block)
    {
        for (int by = 0; by < height; by += block)
        {
            int bh = Math.Min(block, height - by);
            for (int bx = 0; bx < width; bx += block)
            {
                int bw = Math.Min(block, width - bx);
                long b = 0, g = 0, r = 0, a = 0;
                for (int y = by; y < by + bh; y++)
                {
                    int i = (y * width + bx) * 4;
                    for (int x = 0; x < bw; x++, i += 4)
                    {
                        b += pixels[i];
                        g += pixels[i + 1];
                        r += pixels[i + 2];
                        a += pixels[i + 3];
                    }
                }

                int n = bw * bh;
                byte ab = (byte)(b / n), ag = (byte)(g / n), ar = (byte)(r / n), aa = (byte)(a / n);
                for (int y = by; y < by + bh; y++)
                {
                    int i = (y * width + bx) * 4;
                    for (int x = 0; x < bw; x++, i += 4)
                    {
                        pixels[i] = ab;
                        pixels[i + 1] = ag;
                        pixels[i + 2] = ar;
                        pixels[i + 3] = aa;
                    }
                }
            }
        }
    }

    /// <summary>One horizontal and one vertical box blur pass; edges repeat the border pixel.</summary>
    internal static void BoxBlur(byte[] pixels, int width, int height, int radius)
    {
        var temp = new byte[pixels.Length];
        BlurLines(pixels, temp, lines: height, length: width, step: 4, lineStep: width * 4, radius);
        BlurLines(temp, pixels, lines: width, length: height, step: width * 4, lineStep: 4, radius);
    }

    private static void BlurLines(byte[] src, byte[] dst, int lines, int length, int step, int lineStep, int radius)
    {
        int window = 2 * radius + 1;
        for (int line = 0; line < lines; line++)
        {
            int start = line * lineStep;
            for (int c = 0; c < 4; c++)
            {
                int sum = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    sum += src[start + Math.Clamp(k, 0, length - 1) * step + c];
                }

                for (int i = 0; i < length; i++)
                {
                    dst[start + i * step + c] = (byte)((sum + window / 2) / window);
                    int add = Math.Min(i + radius + 1, length - 1);
                    int remove = Math.Max(i - radius, 0);
                    sum += src[start + add * step + c] - src[start + remove * step + c];
                }
            }
        }
    }
}
