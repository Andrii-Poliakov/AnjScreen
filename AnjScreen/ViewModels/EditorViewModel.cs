using System.ComponentModel;
using AnjScreen.Editing;
using AnjScreen.Models;
using AnjScreen.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnjScreen.ViewModels;

/// <summary>The separate, resizable editor for one capture. Edits auto-save to the capture's archive entry.</summary>
public sealed partial class EditorViewModel : ObservableObject
{
    private readonly ICaptureArchive _archive;
    private readonly IExportService _export;
    private readonly IDialogService _dialogs;
    private readonly IEditorWindowService _editors;

    public EditorViewModel(
        DocumentSession session,
        ICaptureArchive archive,
        IExportService export,
        IDialogService dialogs,
        IEditorWindowService editors,
        ISettingsService settings,
        IColorPickerService colors)
    {
        Session = session;
        _archive = archive;
        _export = export;
        _dialogs = dialogs;
        _editors = editors;
        var s = settings.Current;
        Tools = new AnnotationToolbarViewModel(s.AnnotationColor, s.AnnotationThickness, s.FontSize) { Session = session, ColorChooser = colors.ChooseColor, AllowsCrop = true };
        Layers = new LayersViewModel(session);
        Session.PropertyChanged += OnSessionPropertyChanged;
        Session.Document.Changed += OnDocumentChanged;
        Tools.PropertyChanged += OnToolsPropertyChanged;
    }

    /// <summary>Zoom presets, used by zoom in and out.</summary>
    public static IReadOnlyList<double> ZoomSteps { get; } = [0.1, 0.25, 0.33, 0.5, 0.67, 0.75, 1, 1.25, 1.5, 2, 3, 4, 6, 8];

    public const double MinZoom = 0.05;

    public const double MaxZoom = 8;

    public DocumentSession Session { get; }

    public AnnotationToolbarViewModel Tools { get; }

    public LayersViewModel Layers { get; }

    /// <summary>Image pixels per screen pixel: 1 = 100 %, independent of Windows display scaling.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZoomText))]
    public partial double Zoom { get; set; } = 1;

    /// <summary>While true the view keeps the image fitted to the window as it resizes.</summary>
    [ObservableProperty]
    public partial bool IsFitMode { get; set; }

    /// <summary>Whether the toolbar, command bar and layers are shown (the "Hide editor panels" button).</summary>
    [ObservableProperty]
    public partial bool ArePanelsVisible { get; set; } = true;

    public string ZoomText => $"{Math.Round(Zoom * 100):0} %";

    public string Title => $"{Session.Document.Id} — AnjScreen";

    public string SizeText => $"{Session.Document.Width} × {Session.Document.Height} px";

    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    /// <summary>Flushes pending edits when the window closes.</summary>
    public Task OnClosedAsync()
    {
        Session.PropertyChanged -= OnSessionPropertyChanged;
        Session.Document.Changed -= OnDocumentChanged;
        Tools.PropertyChanged -= OnToolsPropertyChanged;
        Layers.Detach();
        return _archive.SaveNowAsync(Session);
    }

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(DocumentSession.Entry):
                OnPropertyChanged(nameof(Title));
                break;
            case nameof(DocumentSession.SaveError) when Session.SaveError is { } error:
                StatusMessage = $"Not saved: {error}";
                break;
        }
    }

    /// <summary>True when only part of the original is shown.</summary>
    public bool IsCropped
    {
        get
        {
            var doc = Session.Document;
            return doc.CropX != 0 || doc.CropY != 0
                || doc.Width != Session.Background.PixelWidth || doc.Height != Session.Background.PixelHeight;
        }
    }

    /// <summary>The Crop tool is active (drag the area to keep).</summary>
    public bool IsCropping => Tools.ActiveTool == ToolKind.Crop;

    /// <summary>Raised after a crop changed the image size, so the view can fit it again.</summary>
    public event EventHandler? ImageSizeChanged;

    [RelayCommand]
    private void ToggleCrop()
    {
        Session.CommitPendingEdits();
        Tools.SelectToolCommand.Execute(IsCropping ? ToolKind.Select : ToolKind.Crop);
        if (IsCropping)
        {
            StatusMessage = "Drag over the area to keep. Esc cancels.";
        }
    }

    /// <summary>Shows the whole original again (undoable). Layers outside the old crop come back too.</summary>
    [RelayCommand(CanExecute = nameof(IsCropped))]
    private void RemoveCrop()
    {
        Session.CommitPendingEdits();
        var full = new CropState(0, 0, Session.Background.PixelWidth, Session.Background.PixelHeight);
        Session.UndoStack.Execute(new CropCommand(Session.Document, CropState.Of(Session.Document), full));
    }

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        if (e.Kind != DocumentChangeKind.Reset)
        {
            return;
        }

        OnPropertyChanged(nameof(SizeText));
        OnPropertyChanged(nameof(IsCropped));
        RemoveCropCommand.NotifyCanExecuteChanged();
        StatusMessage = IsCropped ? "Cropped. The original is kept: Remove crop brings back the whole image." : null;
        ImageSizeChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnToolsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AnnotationToolbarViewModel.ActiveTool))
        {
            OnPropertyChanged(nameof(IsCropping));
        }
    }

    /// <summary>The next zoom preset above (<paramref name="direction"/> &gt; 0) or below the current zoom.</summary>
    public static double NextZoom(double current, int direction)
    {
        const double epsilon = 0.001;
        double next = direction > 0
            ? ZoomSteps.FirstOrDefault(z => z > current + epsilon, MaxZoom)
            : ZoomSteps.LastOrDefault(z => z < current - epsilon, MinZoom);
        return Math.Clamp(next, MinZoom, MaxZoom);
    }

    [RelayCommand]
    private void ZoomIn()
    {
        IsFitMode = false;
        Zoom = NextZoom(Zoom, +1);
    }

    [RelayCommand]
    private void ZoomOut()
    {
        IsFitMode = false;
        Zoom = NextZoom(Zoom, -1);
    }

    [RelayCommand]
    private void ActualSize()
    {
        IsFitMode = false;
        Zoom = 1;
    }

    [RelayCommand]
    private void FitToWindow() => IsFitMode = true;

    /// <summary>Called by the view with the zoom that fits the image in the window.</summary>
    public void ApplyFitZoom(double zoom) => Zoom = Math.Clamp(zoom, MinZoom, MaxZoom);

    [RelayCommand]
    private async Task Save() =>

        StatusMessage = await _archive.SaveNowAsync(Session) ? "Saved to history" : $"Not saved: {Session.SaveError}";

    [RelayCommand]
    private async Task SaveAs() => StatusMessage = await _export.SaveAsAsync(Session) ?? StatusMessage;

    [RelayCommand]
    private async Task Copy() => StatusMessage = await _export.CopyAsync(Session) ?? "Copied to the clipboard";

    [RelayCommand]
    private void Undo()
    {
        Session.CommitPendingEdits();
        Session.UndoStack.Undo();
    }

    [RelayCommand]
    private void Redo()
    {
        Session.CommitPendingEdits();
        Session.UndoStack.Redo();
    }

    [RelayCommand]
    private void Delete()
    {
        Session.CommitPendingEdits();
        if (Session.SelectedAnnotation is { } selected)
        {
            Session.UndoStack.Execute(new RemoveAnnotationCommand(Session.Document, selected));
        }
    }

    [RelayCommand]
    private void ShowInFolder()
    {
        if (Session.Entry is { } entry)
        {
            _dialogs.RevealInExplorer(File.Exists(entry.ImagePath) ? entry.ImagePath : _archive.Root);
        }
    }

    [RelayCommand]
    private async Task Open()
    {
        string? path = _dialogs.PickOpenImagePath(_archive.Root);
        if (path is not null)
        {
            await _editors.OpenPathAsync(path);
        }
    }
}
