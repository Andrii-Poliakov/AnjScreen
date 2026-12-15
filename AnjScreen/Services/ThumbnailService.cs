using System.Collections.Concurrent;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.Logging;

namespace AnjScreen.Services;

/// <summary>A small preview of an image file and the file's full pixel size.</summary>
public sealed record Thumbnail(BitmapSource Image, int PixelWidth, int PixelHeight)
{
    public string SizeText => $"{PixelWidth} × {PixelHeight}";
}

public interface IThumbnailService
{
    /// <summary>
    /// A frozen preview of <paramref name="path"/>, <paramref name="width"/> pixels wide (smaller images keep
    /// their size), decoded off the UI thread. Null if the file is missing or not an image.
    /// </summary>
    Task<Thumbnail?> GetAsync(string path, int width);
}

/// <summary>Decodes previews on a background thread and keeps them until the file changes.</summary>
public sealed class ThumbnailService(ILogger<ThumbnailService> logger) : IThumbnailService
{
    private readonly ConcurrentDictionary<(string Path, int Width), (DateTime Stamp, Thumbnail Thumbnail)> _cache = new();

    public async Task<Thumbnail?> GetAsync(string path, int width)
    {
        var key = (Path.GetFullPath(path).ToUpperInvariant(), width);
        try
        {
            return await Task.Run(() =>
            {
                if (!File.Exists(path))
                {
                    _cache.TryRemove(key, out _);
                    return null;
                }

                var stamp = File.GetLastWriteTimeUtc(path);
                if (_cache.TryGetValue(key, out var cached) && cached.Stamp == stamp)
                {
                    return cached.Thumbnail;
                }

                var thumbnail = Decode(File.ReadAllBytes(path), width);
                _cache[key] = (stamp, thumbnail);
                return thumbnail;
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or InvalidOperationException)
        {
            logger.LogWarning(ex, "No thumbnail for {Path}.", path);
            return null;
        }
    }

    internal static Thumbnail Decode(byte[] data, int width)
    {
        var frame = BitmapFrame.Create(new MemoryStream(data), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        int fullWidth = frame.PixelWidth, fullHeight = frame.PixelHeight;

        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        if (fullWidth > width)
        {
            image.DecodePixelWidth = width;
        }

        image.StreamSource = new MemoryStream(data);
        image.EndInit();
        image.Freeze();
        return new Thumbnail(image, fullWidth, fullHeight);
    }
}
