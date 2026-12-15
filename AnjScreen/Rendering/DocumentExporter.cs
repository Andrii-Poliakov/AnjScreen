using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AnjScreen.Models;

namespace AnjScreen.Rendering;

/// <summary>Flattens a capture (background + visible layers) at the original pixel size.</summary>
public static class DocumentExporter
{
    /// <summary>
    /// Renders on the calling (UI/STA) thread. The result is frozen, so it can be encoded on any thread.
    /// Zoom, window size and display scaling never affect the output: it is always Width × Height pixels.
    /// </summary>
    public static BitmapSource Flatten(BitmapSource background, CaptureDocument document)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var bounds = new Rect(0, 0, document.Width, document.Height);
            dc.PushClip(new RectangleGeometry(bounds));
            var source = BackgroundSource.For(background, document);
            dc.DrawImage(background, source.Placement);
            foreach (var annotation in document.Annotations)
            {
                if (annotation.IsVisible)
                {
                    AnnotationRenderer.Draw(dc, annotation, background: source);
                }
            }

            dc.Pop();
        }

        var rtb = new RenderTargetBitmap(document.Width, document.Height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        return rtb;
    }
}

public static class ImageEncoder
{
    public static byte[] Encode(BitmapSource image, ImageFileFormat format = ImageFileFormat.Png, int jpegQuality = 90)
    {
        BitmapEncoder encoder = format switch
        {
            ImageFileFormat.Jpeg => new JpegBitmapEncoder { QualityLevel = Math.Clamp(jpegQuality, 1, 100) },
            ImageFileFormat.Bmp => new BmpBitmapEncoder(),
            _ => new PngBitmapEncoder(),
        };

        BitmapSource source = image;
        if (format != ImageFileFormat.Png && image.Format != PixelFormats.Bgr24)
        {
            // JPEG/BMP have no alpha; captures are opaque, so a plain conversion is exact.
            source = new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0);
            source.Freeze();
        }

        encoder.Frames.Add(BitmapFrame.Create(source));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    public static ImageFileFormat FormatFromExtension(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => ImageFileFormat.Jpeg,
        ".bmp" => ImageFileFormat.Bmp,
        _ => ImageFileFormat.Png,
    };

    /// <summary>Loads an image fully into memory (no file lock) as a frozen bitmap.</summary>
    public static BitmapSource Load(byte[] data)
    {
        using var ms = new MemoryStream(data);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile;
        image.StreamSource = ms;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
