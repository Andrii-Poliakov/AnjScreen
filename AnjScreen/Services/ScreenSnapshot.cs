using System.Windows.Media;
using System.Windows.Media.Imaging;
using AnjScreen.Models;

namespace AnjScreen.Services;

/// <summary>
/// A frozen copy of the whole virtual desktop, taken once per capture or color-pick invocation,
/// before any of our UI is shown. Pixels are 32-bit BGR (the alpha byte is ignored), top-down.
/// </summary>
public sealed class ScreenSnapshot
{
    private BitmapSource? _bitmap;

    public ScreenSnapshot(PixelRect bounds, byte[] pixels, IReadOnlyList<MonitorInfo> monitors)
    {
        if (pixels.Length < bounds.Width * bounds.Height * 4)
        {
            throw new ArgumentException("Pixel buffer is smaller than the bounds.", nameof(pixels));
        }

        Bounds = bounds;
        Pixels = pixels;
        Monitors = monitors;
    }

    /// <summary>The virtual-screen rectangle in physical pixels. Its origin can be negative.</summary>
    public PixelRect Bounds { get; }

    public IReadOnlyList<MonitorInfo> Monitors { get; }

    public byte[] Pixels { get; }

    public int Stride => Bounds.Width * 4;

    /// <summary>The whole snapshot as one frozen bitmap (created on first use).</summary>
    public BitmapSource Bitmap => _bitmap ??= CreateBitmap(Pixels, Bounds.Width, Bounds.Height, Stride);

    /// <summary>Color of the physical pixel at (x, y); coordinates outside the desktop are clamped.</summary>
    public RgbColor GetPixel(int x, int y)
    {
        int px = Math.Clamp(x - Bounds.X, 0, Bounds.Width - 1);
        int py = Math.Clamp(y - Bounds.Y, 0, Bounds.Height - 1);
        int i = py * Stride + px * 4;
        return new RgbColor(Pixels[i + 2], Pixels[i + 1], Pixels[i]);
    }

    /// <summary>
    /// Copies a physical rectangle into a new frozen 96-DPI bitmap, so 1 image pixel = 1 DIP.
    /// Parts outside the desktop (gaps between monitors of different sizes) stay black.
    /// </summary>
    public BitmapSource Crop(PixelRect rect)
    {
        if (rect.IsEmpty)
        {
            throw new ArgumentException("Empty crop rectangle.", nameof(rect));
        }

        var target = new byte[rect.Width * rect.Height * 4];
        var src = rect.Intersect(Bounds);
        if (!src.IsEmpty)
        {
            int rowBytes = src.Width * 4;
            for (int row = 0; row < src.Height; row++)
            {
                int srcOffset = (src.Y - Bounds.Y + row) * Stride + (src.X - Bounds.X) * 4;
                int dstOffset = (src.Y - rect.Y + row) * rect.Width * 4 + (src.X - rect.X) * 4;
                Buffer.BlockCopy(Pixels, srcOffset, target, dstOffset, rowBytes);
            }
        }

        return CreateBitmap(target, rect.Width, rect.Height, rect.Width * 4);
    }

    private static BitmapSource CreateBitmap(byte[] pixels, int width, int height, int stride)
    {
        var bmp = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, stride);
        bmp.Freeze();
        return bmp;
    }
}
