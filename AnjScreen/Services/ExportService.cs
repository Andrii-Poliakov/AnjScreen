using AnjScreen.Editing;
using AnjScreen.Rendering;
using Microsoft.Extensions.Logging;

namespace AnjScreen.Services;

public interface IExportService
{
    /// <summary>Copies the flattened image. Returns an error message, or null on success.</summary>
    Task<string?> CopyAsync(DocumentSession session);

    /// <summary>Asks for a path and exports PNG/JPG/BMP. Returns a status message, or null if cancelled.</summary>
    Task<string?> SaveAsAsync(DocumentSession session);
}

/// <summary>Clipboard copy and Save As, shared by the capture overlay and the editor.</summary>
public sealed class ExportService(
    IClipboardService clipboard,
    IDialogService dialogs,
    ICaptureArchive archive,
    ISettingsService settings,
    ILogger<ExportService> logger) : IExportService
{
    public async Task<string?> CopyAsync(DocumentSession session)
    {
        session.CommitPendingEdits();
        var image = DocumentExporter.Flatten(session.Background, session.Document);
        return await clipboard.SetImageAsync(image)
            ? null
            : "The clipboard is busy (another app is using it). Try again.";
    }

    public async Task<string?> SaveAsAsync(DocumentSession session)
    {
        session.CommitPendingEdits();
        var current = settings.Current;
        string? path = dialogs.PickSaveImagePath(session.Document.Id, current.SaveAsFormat);
        if (path is null)
        {
            return null;
        }

        if (archive.IsInternalPath(path))
        {
            return "That folder holds AnjScreen's editable captures. Choose another location.";
        }

        var image = DocumentExporter.Flatten(session.Background, session.Document);
        var format = ImageEncoder.FormatFromExtension(path);
        try
        {
            await Task.Run(() => AtomicFile.WriteAllBytesAsync(path, ImageEncoder.Encode(image, format, current.JpegQuality)));
            return $"Saved {Path.GetFileName(path)}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Save As to {Path} failed.", path);
            return $"Could not save: {ex.Message}";
        }
    }
}
