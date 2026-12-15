using System.Globalization;
using AnjScreen.Editing;
using AnjScreen.Models;
using AnjScreen.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace AnjScreen.ViewModels;

public enum OverlayStage
{
    /// <summary>Dragging out the region; nothing is written yet.</summary>
    Selecting,

    /// <summary>A capture exists (already archived); annotate, copy, save or hand over to the editor.</summary>
    Annotating,
}

/// <summary>
/// State of one region capture. One instance is shared by the overlay windows of all monitors.
/// The selection is kept in physical virtual-screen pixels.
/// </summary>
public sealed partial class CaptureOverlayViewModel : ObservableObject
{
    private readonly ICaptureArchive _archive;
    private readonly IExportService _export;
    private readonly IEditorWindowService _editors;
    private readonly IScreenCaptureService _screen;
    private readonly ILogger<CaptureOverlayViewModel> _logger;
    private bool _closed;
    private PixelRect _committedSelection;

    public CaptureOverlayViewModel(
        ScreenSnapshot snapshot,
        ICaptureArchive archive,
        IExportService export,
        IEditorWindowService editors,
        IScreenCaptureService screen,
        ISettingsService settings,
        IColorPickerService colors,
        ILogger<CaptureOverlayViewModel> logger)
    {
        Snapshot = snapshot;
        _logger = logger;
        _archive = archive;
        _export = export;
        _editors = editors;
        _screen = screen;
        var s = settings.Current;
        Tools = new AnnotationToolbarViewModel(s.AnnotationColor, s.AnnotationThickness, s.FontSize) { ColorChooser = colors.ChooseColor };
        ShowMagnifier = s.ShowMagnifier;
        Pointer = screen.GetCursorPosition();
    }

    public ScreenSnapshot Snapshot { get; }

    public IReadOnlyList<MonitorInfo> Monitors => Snapshot.Monitors;

    /// <summary>Show the pixel magnifier next to the cursor while selecting (a setting).</summary>
    public bool ShowMagnifier { get; }

    /// <summary>The mouse position in physical pixels, shared by all overlay windows (for the magnifier).</summary>
    public (int X, int Y) Pointer { get; private set; }

    public void MovePointer(int x, int y)
    {
        if (Pointer != (x, y))
        {
            Pointer = (x, y);
            OnPropertyChanged(nameof(Pointer));
        }
    }

    public AnnotationToolbarViewModel Tools { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToolbarMonitor))]
    [NotifyPropertyChangedFor(nameof(SizeText))]
    public partial PixelRect Selection { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeText))]
    public partial OverlayStage Stage { get; set; } = OverlayStage.Selecting;

    /// <summary>Ctrl was held when the drag started: copy and close as soon as the mouse is released.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeText))]
    public partial bool QuickCopy { get; set; }

    [ObservableProperty]
    public partial DocumentSession? Session { get; set; }

    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    /// <summary>"640 × 360" in physical pixels, plus a reminder while a quick copy is armed.</summary>
    public string SizeText => string.Create(CultureInfo.CurrentCulture, $"{Selection.Width} × {Selection.Height}")
        + (QuickCopy && Stage == OverlayStage.Selecting ? QuickCopySuffix : string.Empty);

    public const string QuickCopySuffix = "  ·  copy on release";

    /// <summary>The monitor whose overlay shows the tool and action panels (the one holding the selection's bottom-right corner).</summary>
    public MonitorInfo ToolbarMonitor => CoordinateMapper.MonitorAt(Monitors, Selection.Right - 1, Selection.Bottom - 1);

    /// <summary>The region can be moved/resized until the first annotation is drawn.</summary>
    public bool CanAdjustSelection => Stage == OverlayStage.Selecting || Session is { Document.Annotations.Count: 0 };

    /// <summary>Raised once; every overlay window closes.</summary>
    public event EventHandler? CloseRequested;

    partial void OnSessionChanged(DocumentSession? value) => Tools.Session = value;

    /// <summary>Mouse released on a valid region: crop, archive the original, and start annotating.</summary>
    public async Task CommitSelectionAsync()
    {
        if (Stage != OverlayStage.Selecting)
        {
            return;
        }

        if (Selection.IsEmpty)
        {
            RequestClose(); // zero-area click: cancel, nothing written
            return;
        }

        _logger.LogInformation("Selection committed: {Selection}.", Selection);
        _committedSelection = Selection;
        var original = Snapshot.Crop(Selection);
        var session = _archive.CreateSession(original, DateTimeOffset.Now);
        Session = session;
        Stage = OverlayStage.Annotating;
        if (!await _archive.CreateEntryAsync(session))
        {
            StatusMessage = $"Not saved: {session.SaveError}";
        }

        if (QuickCopy)
        {
            // Copy works even if archiving failed; on a clipboard error the overlay stays open.
            _logger.LogInformation("Quick copy on release.");
            await Copy();
        }
    }

    /// <summary>The region was moved/resized after it was committed (still no annotations): re-crop.</summary>
    public async Task CommitSelectionAdjustmentAsync()
    {
        if (Session is not { } session || Selection.IsEmpty || !CanAdjustSelection)
        {
            return;
        }

        if (Selection == _committedSelection)
        {
            return;
        }

        _logger.LogInformation("Selection adjusted: {Selection}.", Selection);
        _committedSelection = Selection;
        if (!await _archive.ReplaceOriginalAsync(session, Snapshot.Crop(Selection)))
        {
            StatusMessage = $"Not saved: {session.SaveError}";
        }
    }

    /// <summary>Arrow-key nudge. Parameter: "dx,dy,dw,dh" in physical pixels.</summary>
    [RelayCommand]
    private async Task NudgeSelection(string? parameter)
    {
        if (Stage != OverlayStage.Annotating || !CanAdjustSelection || parameter is null)
        {
            return;
        }

        var parts = parameter.Split(',').Select(p => int.Parse(p, CultureInfo.InvariantCulture)).ToArray();
        var r = Selection;
        var next = new PixelRect(r.X + parts[0], r.Y + parts[1], Math.Max(1, r.Width + parts[2]), Math.Max(1, r.Height + parts[3]));
        Selection = next.Intersect(Snapshot.Bounds) is { IsEmpty: false } clipped ? clipped : r;
        await CommitSelectionAdjustmentAsync();
    }

    /// <summary>Ctrl+A: select the whole monitor under the cursor.</summary>
    [RelayCommand]
    private async Task SelectMonitor()
    {
        if (!CanAdjustSelection)
        {
            return;
        }

        var (x, y) = _screen.GetCursorPosition();
        Selection = CoordinateMapper.MonitorAt(Monitors, x, y).Bounds;
        if (Stage == OverlayStage.Selecting)
        {
            await CommitSelectionAsync();
        }
        else
        {
            await CommitSelectionAdjustmentAsync();
        }
    }

    [RelayCommand]
    private async Task Copy()
    {
        if (Session is not { } session)
        {
            return;
        }

        string? error = await _export.CopyAsync(session);
        if (error is not null)
        {
            StatusMessage = error; // keep the overlay open so the user can retry
            return;
        }

        RequestClose();
        await _archive.SaveNowAsync(session);
    }

    [RelayCommand]
    private async Task Save()
    {
        if (Session is not { } session)
        {
            return;
        }

        StatusMessage = await _archive.SaveNowAsync(session) ? "Saved to history" : $"Not saved: {session.SaveError}";
    }

    [RelayCommand]
    private async Task SaveAs()
    {
        if (Session is { } session)
        {
            StatusMessage = await _export.SaveAsAsync(session) ?? StatusMessage;
        }
    }

    [RelayCommand]
    private void OpenEditor()
    {
        if (Session is not { } session)
        {
            return;
        }

        session.CommitPendingEdits();
        RequestClose();
        _editors.Open(session, hidePanels: true);
    }

    [RelayCommand]
    private void Undo()
    {
        Session?.CommitPendingEdits();
        Session?.UndoStack.Undo();
    }

    [RelayCommand]
    private void Redo()
    {
        Session?.CommitPendingEdits();
        Session?.UndoStack.Redo();
    }

    [RelayCommand]
    private void Delete()
    {
        Session?.CommitPendingEdits();
        if (Session is { SelectedAnnotation: { } selected } session)
        {
            session.UndoStack.Execute(new RemoveAnnotationCommand(session.Document, selected));
        }
    }

    /// <summary>Esc / Ctrl+X. Before a capture exists nothing is written; afterwards completed edits are saved.</summary>
    [RelayCommand]
    private async Task Close()
    {
        RequestClose();
        if (Session is { } session)
        {
            await _archive.SaveNowAsync(session);
        }
    }

    private void RequestClose()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }
}
