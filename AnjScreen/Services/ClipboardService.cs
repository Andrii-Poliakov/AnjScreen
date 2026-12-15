using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using AnjScreen.Rendering;
using Microsoft.Extensions.Logging;

namespace AnjScreen.Services;

public interface IClipboardService
{
    /// <summary>Puts an image on the clipboard as PNG and as a standard bitmap. Returns false if the clipboard stayed busy.</summary>
    Task<bool> SetImageAsync(BitmapSource image);

    Task<bool> SetTextAsync(string text);
}

/// <summary>Clipboard access on the UI (STA) thread, retrying while another app holds the clipboard open.</summary>
public sealed class ClipboardService(ILogger<ClipboardService> logger) : IClipboardService
{
    private const int Attempts = 5;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(50);

    public Task<bool> SetImageAsync(BitmapSource image)
    {
        var data = new DataObject();
        // PNG keeps exact pixels for apps that understand it (browsers, Office, chat apps)...
        data.SetData("PNG", new MemoryStream(ImageEncoder.Encode(image)), autoConvert: false);
        // ...and the standard bitmap formats cover everything else (Paint, older apps).
        data.SetImage(image);
        return SetWithRetryAsync(data);
    }

    public Task<bool> SetTextAsync(string text)
    {
        var data = new DataObject();
        data.SetText(text, TextDataFormat.UnicodeText);
        return SetWithRetryAsync(data);
    }

    private async Task<bool> SetWithRetryAsync(DataObject data)
    {
        for (int attempt = 1; attempt <= Attempts; attempt++)
        {
            try
            {
                Clipboard.SetDataObject(data, copy: true);
                return true;
            }
            catch (COMException ex) when (attempt < Attempts)
            {
                logger.LogDebug(ex, "Clipboard busy (attempt {Attempt}).", attempt);
                await Task.Delay(RetryDelay);
            }
            catch (COMException ex)
            {
                logger.LogWarning(ex, "Clipboard stayed busy.");
            }
        }

        return false;
    }
}
