using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AnjScreen.Editing;
using AnjScreen.Interop;
using AnjScreen.Models;
using AnjScreen.Rendering;
using Microsoft.Extensions.Logging;

namespace AnjScreen.Services;

public interface ICaptureArchive
{
    /// <summary>The folder new captures go to (from settings).</summary>
    string Root { get; }

    /// <summary>Raised after an entry is created or saved, so "Recent" lists can refresh.</summary>
    event EventHandler? EntriesChanged;

    /// <summary>A new capture was written to the archive for the first time.</summary>
    event EventHandler<ArchiveEntry>? EntryCreated;

    /// <summary>Raised when a write fails. The document stays in memory.</summary>
    event EventHandler<DocumentSession>? SaveFailed;

    /// <summary>Creates a new document for freshly captured pixels (not yet written).</summary>
    DocumentSession CreateSession(BitmapSource original, DateTimeOffset created);

    /// <summary>Writes a new capture entry (original + document + flattened image). Call once per capture.</summary>
    Task<bool> CreateEntryAsync(DocumentSession session);

    /// <summary>Saves after a short delay; repeated calls coalesce.</summary>
    void ScheduleSave(DocumentSession session);

    /// <summary>Cancels any pending delayed save and writes now. Returns false if the write failed.</summary>
    Task<bool> SaveNowAsync(DocumentSession session);

    /// <summary>
    /// Writes the capture as a new entry in <paramref name="folder"/> (after a write error, when the user picks
    /// another folder). The document keeps saving there from now on. Returns false if that write fails too.
    /// </summary>
    Task<bool> SaveToFolderAsync(DocumentSession session, string folder);

    /// <summary>Replaces original.png while the capture region is still being adjusted (no layers yet).</summary>
    Task<bool> ReplaceOriginalAsync(DocumentSession session, BitmapSource original);

    /// <summary>Opens an archived capture from its project folder, its capture.json, or its flattened PNG.</summary>
    Task<DocumentSession> OpenAsync(string path);

    /// <summary>
    /// Makes a new capture from any PNG, JPG or BMP file (the file itself is not changed) and writes it to
    /// the archive. If the write fails the session is still returned, kept in memory.
    /// </summary>
    Task<DocumentSession> ImportImageAsync(string imagePath);

    /// <summary>The newest entries in <see cref="Root"/>, newest first.</summary>
    IReadOnlyList<ArchiveEntry> GetRecent(int count);

    /// <summary>True when <paramref name="path"/> is inside an archive's internal folder (Save As must refuse it).</summary>
    bool IsInternalPath(string path);

    /// <summary>
    /// Moves a capture (its PNG and its editable data) to the Recycle Bin. Returns false if that failed;
    /// nothing is deleted for good.
    /// </summary>
    Task<bool> DeleteAsync(ArchiveEntry entry);
}

/// <summary>
/// Local history folder:
/// <code>
/// &lt;root&gt;\&lt;id&gt;.png                       latest flattened image
/// &lt;root&gt;\.anjscreen\&lt;id&gt;\original.png     immutable cropped capture
/// &lt;root&gt;\.anjscreen\&lt;id&gt;\capture.json     editable document
/// </code>
/// original.png + capture.json are authoritative; the flattened PNG is regenerated if missing or stale.
/// </summary>
public sealed class CaptureArchive(ISettingsService settings, ILogger<CaptureArchive> logger) : ICaptureArchive
{
    public const string InternalFolderName = ".anjscreen";
    private const string StagingFolderName = ".staging";

    /// <summary>Delay used to coalesce edit saves.</summary>
    public TimeSpan SaveDelay { get; init; } = TimeSpan.FromMilliseconds(500);

    public string Root => settings.Current.CaptureFolder;

    public event EventHandler? EntriesChanged;

    public event EventHandler<ArchiveEntry>? EntryCreated;

    public event EventHandler<DocumentSession>? SaveFailed;

    public DocumentSession CreateSession(BitmapSource original, DateTimeOffset created)
    {
        var document = new CaptureDocument
        {
            Id = NewId(created.LocalDateTime),
            Created = created,
            Width = original.PixelWidth,
            Height = original.PixelHeight,
        };
        return WithAutosave(new DocumentSession(document, original));
    }

    /// <summary>Every completed edit (an undo-stack step, or an undo/redo) schedules a coalesced save.</summary>
    private DocumentSession WithAutosave(DocumentSession session)
    {
        session.UndoStack.Changed += (_, _) =>
        {
            if (session.HasUnsavedChanges)
            {
                ScheduleSave(session);
            }
        };
        return session;
    }

    /// <summary><c>yyyy-MM-dd_HHmmss_xxxx</c>: sorts chronologically, readable, and unlikely to collide.</summary>
    public static string NewId(DateTime localTime) =>
        $"{localTime:yyyy-MM-dd_HHmmss}_{RandomNumberGenerator.GetInt32(0x10000):x4}";

    public async Task<bool> CreateEntryAsync(DocumentSession session)
    {
        await session.SaveLock.WaitAsync();
        try
        {
            return await CreateEntryCoreAsync(session, Root);
        }
        finally
        {
            session.SaveLock.Release();
        }
    }

    public async Task<bool> SaveToFolderAsync(DocumentSession session, string folder)
    {
        session.CommitPendingEdits();
        session.PendingSave?.Cancel();
        session.PendingSave = null;
        await session.SaveLock.WaitAsync();
        try
        {
            logger.LogInformation("Saving capture {Id} to another folder: {Folder}.", session.Document.Id, folder);
            return await CreateEntryCoreAsync(session, folder);
        }
        finally
        {
            session.SaveLock.Release();
        }
    }

    private async Task<bool> CreateEntryCoreAsync(DocumentSession session, string root)
    {
        string internalRoot = Path.Combine(root, InternalFolderName);
        try
        {
            var created = session.Document.Created;
            string proposedId = session.Document.Id;
            string id = await Task.Run(() =>
            {
                EnsureInternalFolder(internalRoot);
                string candidate = proposedId;
                while (Directory.Exists(Path.Combine(internalRoot, candidate)) || File.Exists(Path.Combine(root, candidate + ".png")))
                {
                    candidate = NewId(created.LocalDateTime);
                }

                return candidate;
            });

            // Snapshot the document on the UI thread (it is only mutated there); write on the thread pool.
            session.Document.Id = id;
            string json = session.Document.ToJson();
            var background = session.Background;
            var flattened = DocumentExporter.Flatten(background, session.Document);
            long revision = session.Revision;

            var entry = await Task.Run(async () =>
            {
                string staging = Path.Combine(internalRoot, StagingFolderName, id);
                Directory.CreateDirectory(staging);
                await File.WriteAllBytesAsync(Path.Combine(staging, ArchiveEntry.OriginalFileName), ImageEncoder.Encode(background));
                await File.WriteAllTextAsync(Path.Combine(staging, ArchiveEntry.DocumentFileName), json);

                string projectFolder = Path.Combine(internalRoot, id);
                Directory.Move(staging, projectFolder); // publish the complete entry in one step
                TryDeleteEmptyFolder(Path.GetDirectoryName(staging)!);

                var newEntry = new ArchiveEntry(id, projectFolder, Path.Combine(root, id + ".png"), created);
                await AtomicFile.WriteAllBytesAsync(newEntry.ImagePath, ImageEncoder.Encode(flattened));
                return newEntry;
            });

            session.Entry = entry;
            session.SavedRevision = revision;
            session.SaveError = null;
            EntriesChanged?.Invoke(this, EventArgs.Empty);
            EntryCreated?.Invoke(this, entry);
            return true;
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            Fail(session, ex, internalRoot);
            return false;
        }
    }

    public void ScheduleSave(DocumentSession session)
    {
        session.PendingSave?.Cancel();
        var cts = new CancellationTokenSource();
        session.PendingSave = cts;
        _ = SaveAfterDelayAsync(session, cts.Token);
    }

    private async Task SaveAfterDelayAsync(DocumentSession session, CancellationToken token)
    {
        try
        {
            await Task.Delay(SaveDelay, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await SaveCoreLockedAsync(session);
    }

    public Task<bool> SaveNowAsync(DocumentSession session)
    {
        session.CommitPendingEdits(); // text being typed becomes part of what is saved
        session.PendingSave?.Cancel();
        session.PendingSave = null;
        return SaveCoreLockedAsync(session);
    }

    private async Task<bool> SaveCoreLockedAsync(DocumentSession session)
    {
        await session.SaveLock.WaitAsync();
        try
        {
            if (session.Entry is null)
            {
                // The first write failed earlier (e.g. folder not writable): retry the whole entry.
                return await CreateEntryCoreAsync(session, Root);
            }

            if (!session.HasUnsavedChanges && File.Exists(session.Entry.ImagePath))
            {
                return true;
            }

            var entry = session.Entry;
            long revision = session.Revision;
            string json = session.Document.ToJson();
            var flattened = DocumentExporter.Flatten(session.Background, session.Document);
            try
            {
                await Task.Run(async () =>
                {
                    // Document first: it is authoritative, the PNG can always be regenerated from it.
                    await AtomicFile.WriteAllTextAsync(entry.DocumentPath, json);
                    await AtomicFile.WriteAllBytesAsync(entry.ImagePath, ImageEncoder.Encode(flattened));
                });
            }
            catch (Exception ex) when (IsStorageError(ex))
            {
                Fail(session, ex, entry.ProjectFolder);
                return false;
            }

            session.SavedRevision = revision;
            session.SaveError = null;
            EntriesChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }
        finally
        {
            session.SaveLock.Release();
        }
    }

    public async Task<bool> ReplaceOriginalAsync(DocumentSession session, BitmapSource original)
    {
        session.PendingSave?.Cancel();
        await session.SaveLock.WaitAsync();
        try
        {
            session.ReplaceBackground(original);
            if (session.Entry is null)
            {
                return await CreateEntryCoreAsync(session, Root);
            }

            var entry = session.Entry;
            long revision = session.Revision;
            string json = session.Document.ToJson();
            var flattened = DocumentExporter.Flatten(original, session.Document);
            try
            {
                await Task.Run(async () =>
                {
                    await AtomicFile.WriteAllBytesAsync(entry.OriginalPath, ImageEncoder.Encode(original));
                    await AtomicFile.WriteAllTextAsync(entry.DocumentPath, json);
                    await AtomicFile.WriteAllBytesAsync(entry.ImagePath, ImageEncoder.Encode(flattened));
                });
            }
            catch (Exception ex) when (IsStorageError(ex))
            {
                Fail(session, ex, entry.ProjectFolder);
                return false;
            }

            session.SavedRevision = revision;
            session.SaveError = null;
            return true;
        }
        finally
        {
            session.SaveLock.Release();
        }
    }

    public async Task<DocumentSession> OpenAsync(string path)
    {
        string projectFolder = ResolveProjectFolder(path);
        var (document, background, imageStale) = await Task.Run(async () =>
        {
            string docPath = Path.Combine(projectFolder, ArchiveEntry.DocumentFileName);
            string json = await File.ReadAllTextAsync(docPath);
            var doc = CaptureDocument.FromJson(json);
            var bg = ImageEncoder.Load(await File.ReadAllBytesAsync(Path.Combine(projectFolder, ArchiveEntry.OriginalFileName)));
            string imagePath = FlattenedPathFor(projectFolder, doc.Id);
            bool stale = !File.Exists(imagePath) || File.GetLastWriteTimeUtc(imagePath) < File.GetLastWriteTimeUtc(docPath);
            return (doc, bg, stale);
        });

        // The archive folder name is the source of truth for the ID.
        document.Id = Path.GetFileName(projectFolder);
        var session = new DocumentSession(document, background)
        {
            Entry = new ArchiveEntry(document.Id, projectFolder, FlattenedPathFor(projectFolder, document.Id), document.Created),
        };
        session.SavedRevision = session.Revision;
        WithAutosave(session);

        if (imageStale)
        {
            // Recovery: an interrupted save left the flattened PNG missing or older than the document.
            logger.LogInformation("Regenerating flattened image for {Id}.", document.Id);
            session.SavedRevision = -1;
            await SaveNowAsync(session);
        }

        return session;
    }

    public IReadOnlyList<ArchiveEntry> GetRecent(int count)
    {
        string root = Root;
        string internalRoot = Path.Combine(root, InternalFolderName);
        try
        {
            if (!Directory.Exists(internalRoot))
            {
                return [];
            }

            return new DirectoryInfo(internalRoot)
                .EnumerateDirectories()
                .Where(d => d.Name != StagingFolderName && File.Exists(Path.Combine(d.FullName, ArchiveEntry.DocumentFileName)))
                .OrderByDescending(d => d.Name, StringComparer.Ordinal)
                .Take(count)
                .Select(d => new ArchiveEntry(d.Name, d.FullName, Path.Combine(root, d.Name + ".png"), d.CreationTime))
                .ToList();
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            logger.LogWarning(ex, "Could not list captures in {Root}.", root);
            return [];
        }
    }

    public bool IsInternalPath(string path)
    {
        string full = Path.GetFullPath(path);
        return full.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(part => string.Equals(part, InternalFolderName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Accepts a project folder, its capture.json, or the flattened <c>&lt;root&gt;\&lt;id&gt;.png</c>.</summary>
    public async Task<DocumentSession> ImportImageAsync(string imagePath)
    {
        var image = await Task.Run(async () => NormalizeImported(ImageEncoder.Load(await File.ReadAllBytesAsync(imagePath))));
        var session = CreateSession(image, DateTimeOffset.Now);
        logger.LogInformation("Importing {Path} ({Width}×{Height}).", imagePath, image.PixelWidth, image.PixelHeight);
        await CreateEntryAsync(session);
        return session;
    }

    /// <summary>The file extensions <see cref="ImportImageAsync"/> accepts.</summary>
    public static bool IsImportableImage(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp";

    /// <summary>
    /// 32-bit BGRA at 96 DPI, like a screen capture, so 1 image pixel = 1 DIP whatever DPI the file declared.
    /// Transparency is kept.
    /// </summary>
    internal static BitmapSource NormalizeImported(BitmapSource image)
    {
        BitmapSource converted = image.Format == PixelFormats.Bgra32 ? image : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        int stride = converted.PixelWidth * 4;
        var pixels = new byte[stride * converted.PixelHeight];
        converted.CopyPixels(pixels, stride, 0);
        var result = BitmapSource.Create(converted.PixelWidth, converted.PixelHeight, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        result.Freeze();
        return result;
    }

    /// <summary>Like <see cref="ResolveProjectFolder"/>, but returns null for a file that is not part of a capture.</summary>
    public static string? TryResolveProjectFolder(string path)
    {
        try
        {
            return ResolveProjectFolder(path);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    public static string ResolveProjectFolder(string path)
    {
        if (Directory.Exists(path))
        {
            return Path.GetFullPath(path);
        }

        if (string.Equals(Path.GetFileName(path), ArchiveEntry.DocumentFileName, StringComparison.OrdinalIgnoreCase))
        {
            return Path.GetDirectoryName(Path.GetFullPath(path))!;
        }

        // original.png inside a project folder.
        string? folder = Path.GetDirectoryName(Path.GetFullPath(path));
        if (folder is not null
            && string.Equals(Path.GetFileName(path), ArchiveEntry.OriginalFileName, StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.Combine(folder, ArchiveEntry.DocumentFileName)))
        {
            return folder;
        }

        string full = Path.GetFullPath(path);
        string candidate = Path.Combine(Path.GetDirectoryName(full)!, InternalFolderName, Path.GetFileNameWithoutExtension(full));
        if (Directory.Exists(candidate))
        {
            return candidate;
        }

        throw new FileNotFoundException("No editable AnjScreen capture was found for this file.", path);
    }

    private static string FlattenedPathFor(string projectFolder, string id)
    {
        // <root>\.anjscreen\<id>  →  <root>\<id>.png
        string root = Path.GetDirectoryName(Path.GetDirectoryName(projectFolder)!)!;
        return Path.Combine(root, id + ".png");
    }

    private static void TryDeleteEmptyFolder(string path)
    {
        try
        {
            if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
            {
                Directory.Delete(path);
            }
        }
        catch (IOException)
        {
            // Another capture is staging right now; the folder is reused next time.
        }
    }

    private static void EnsureInternalFolder(string internalRoot)
    {
        var dir = Directory.CreateDirectory(internalRoot);
        if (!dir.Attributes.HasFlag(FileAttributes.Hidden))
        {
            dir.Attributes |= FileAttributes.Hidden;
        }
    }

    private void Fail(DocumentSession session, Exception ex, string path)
    {
        logger.LogError(ex, "Saving capture {Id} to {Path} failed.", session.Document.Id, path);
        session.SaveError = $"{ex.Message} ({path})";
        SaveFailed?.Invoke(this, session);
    }

    /// <summary>Sends paths to the Recycle Bin. Replaceable so tests do not fill the real Recycle Bin.</summary>
    internal Func<IReadOnlyList<string>, bool> Recycle { get; init; } = RecycleBin.Send;

    public async Task<bool> DeleteAsync(ArchiveEntry entry)
    {
        var paths = new List<string>();
        if (File.Exists(entry.ImagePath))
        {
            paths.Add(entry.ImagePath);
        }

        if (Directory.Exists(entry.ProjectFolder))
        {
            paths.Add(entry.ProjectFolder);
        }

        if (paths.Count == 0)
        {
            return true;
        }

        bool ok;
        try
        {
            ok = await Task.Run(() => Recycle(paths));
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            logger.LogWarning(ex, "Could not delete capture {Id}.", entry.Id);
            ok = false;
        }

        if (ok)
        {
            logger.LogInformation("Capture {Id} moved to the Recycle Bin.", entry.Id);
            EntriesChanged?.Invoke(this, EventArgs.Empty);
        }

        return ok;
    }

    private static bool IsStorageError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException or ArgumentException;
}
