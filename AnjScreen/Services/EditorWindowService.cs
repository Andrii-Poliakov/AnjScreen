using AnjScreen.Editing;
using AnjScreen.ViewModels;
using AnjScreen.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AnjScreen.Services;

public interface IEditorWindowService
{
    /// <summary>
    /// Shows an editor for an in-memory session (e.g. handed over from the capture overlay). With
    /// <paramref name="hidePanels"/> a new editor starts with its panels hidden, sized around the picture.
    /// </summary>
    void Open(DocumentSession session, bool hidePanels = false);

    /// <summary>
    /// Opens an archived capture from disk (or activates its editor if it is already open). Any other PNG, JPG
    /// or BMP becomes a new capture in the history folder.
    /// </summary>
    Task OpenPathAsync(string path);

    /// <summary>Saves every open editor's document (used on exit).</summary>
    Task FlushAllAsync();

    /// <summary>True when an editor is open for this capture.</summary>
    bool IsOpen(ArchiveEntry entry);
}

/// <summary>Creates editor windows and keeps at most one writable editor per capture.</summary>
public sealed class EditorWindowService(
    IServiceProvider services,
    ICaptureArchive archive,
    IDialogService dialogs,
    ILogger<EditorWindowService> logger) : IEditorWindowService
{
    private readonly List<EditorView> _open = [];

    public void Open(DocumentSession session, bool hidePanels = false)
    {
        var existing = _open.FirstOrDefault(w => ReferenceEquals(w.ViewModel.Session, session)
            || (session.Entry is not null && w.ViewModel.Session.Entry?.ProjectFolder == session.Entry.ProjectFolder));
        if (existing is not null)
        {
            existing.BringToFront();
            return;
        }

        var viewModel = ActivatorUtilities.CreateInstance<EditorViewModel>(services, session);
        viewModel.ArePanelsVisible = !hidePanels;
        var view = new EditorView(viewModel);
        view.Closed += (_, _) => _open.Remove(view);
        _open.Add(view);
        view.Show();
        view.BringToFront();
    }

    public bool IsOpen(ArchiveEntry entry) => _open.Any(w => string.Equals(w.ViewModel.Session.Entry?.ProjectFolder, entry.ProjectFolder, StringComparison.OrdinalIgnoreCase));

    public async Task OpenPathAsync(string path)
    {
        try
        {
            if (CaptureArchive.TryResolveProjectFolder(path) is not { } projectFolder)
            {
                if (!CaptureArchive.IsImportableImage(path))
                {
                    throw new NotSupportedException("This is not a PNG, JPG or BMP image or an AnjScreen capture.");
                }

                Open(await archive.ImportImageAsync(path));
                return;
            }

            var existing = _open.FirstOrDefault(w => string.Equals(w.ViewModel.Session.Entry?.ProjectFolder, projectFolder, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                existing.BringToFront();
                return;
            }

            Open(await archive.OpenAsync(projectFolder));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or NotSupportedException or ArgumentException or FileFormatException)
        {
            logger.LogWarning(ex, "Could not open {Path}.", path);
            dialogs.ShowError($"Could not open this file.\n\n{ex.Message}");
        }
    }

    public async Task FlushAllAsync()
    {
        foreach (var view in _open.ToList())
        {
            await archive.SaveNowAsync(view.ViewModel.Session);
        }
    }
}
