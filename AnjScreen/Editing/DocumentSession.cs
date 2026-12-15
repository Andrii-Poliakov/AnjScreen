using System.Windows.Media.Imaging;
using AnjScreen.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AnjScreen.Editing;

/// <summary>Where a capture lives on disk.</summary>
/// <param name="Id">Archive name, e.g. <c>2026-12-11_093512_7f3a</c>.</param>
/// <param name="ProjectFolder"><c>&lt;root&gt;\.anjscreen\&lt;id&gt;</c>, holding original.png and capture.json.</param>
/// <param name="ImagePath"><c>&lt;root&gt;\&lt;id&gt;.png</c>, the latest flattened image.</param>
public sealed record ArchiveEntry(string Id, string ProjectFolder, string ImagePath, DateTimeOffset Created)
{
    public const string OriginalFileName = "original.png";
    public const string DocumentFileName = "capture.json";

    public string OriginalPath => Path.Combine(ProjectFolder, OriginalFileName);

    public string DocumentPath => Path.Combine(ProjectFolder, DocumentFileName);
}

/// <summary>
/// One open capture: the document, its background pixels, its undo history and the current selection.
/// The capture overlay and the editor window share the same instance.
/// </summary>
public sealed partial class DocumentSession : ObservableObject
{
    public DocumentSession(CaptureDocument document, BitmapSource background)
    {
        if (!background.IsFrozen)
        {
            throw new ArgumentException("The background bitmap must be frozen.", nameof(background));
        }

        Document = document;
        Background = background;
        Document.Changed += (_, e) =>
        {
            if (e.Kind == DocumentChangeKind.Removed && ReferenceEquals(e.Annotation, SelectedAnnotation))
            {
                SelectedAnnotation = null;
            }

            Revision++;
            Modified?.Invoke(this, EventArgs.Empty);
        };
    }

    public CaptureDocument Document { get; }

    /// <summary>The unannotated capture (frozen, any thread).</summary>
    public BitmapSource Background { get; private set; }

    public UndoStack UndoStack { get; } = new();

    /// <summary>Serializes archive writes for this document.</summary>
    internal SemaphoreSlim SaveLock { get; } = new(1, 1);

    internal CancellationTokenSource? PendingSave { get; set; }

    /// <summary>Increments on every document change; used to skip saves when nothing changed.</summary>
    public long Revision { get; private set; }

    public long SavedRevision { get; set; } = -1;

    public bool HasUnsavedChanges => Revision != SavedRevision;

    [ObservableProperty]
    public partial ArchiveEntry? Entry { get; set; }

    [ObservableProperty]
    public partial Annotation? SelectedAnnotation { get; set; }

    /// <summary>The text being typed in place, if any. Its changes become one undo step when the edit ends.</summary>
    [ObservableProperty]
    public partial TextAnnotation? EditingText { get; set; }

    /// <summary>Asks the views to finish any in-place edit (before undo, export, handoff and so on).</summary>
    public event EventHandler? CommitRequested;

    public void CommitPendingEdits() => CommitRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>The last archive write error, or null after a successful save.</summary>
    [ObservableProperty]
    public partial string? SaveError { get; set; }

    /// <summary>Raised after any change to the document's layers.</summary>
    public event EventHandler? Modified;

    /// <summary>Swaps the background (only used while the capture region is still being adjusted).</summary>
    internal void ReplaceBackground(BitmapSource background)
    {
        Background = background;
        Document.Width = background.PixelWidth;
        Document.Height = background.PixelHeight;
        Revision++;
        OnPropertyChanged(nameof(Background));
        Modified?.Invoke(this, EventArgs.Empty);
    }
}
