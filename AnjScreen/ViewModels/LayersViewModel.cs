using System.Collections.ObjectModel;
using System.ComponentModel;
using AnjScreen.Editing;
using AnjScreen.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnjScreen.ViewModels;

/// <summary>One row of the layers panel: one annotation.</summary>
public sealed partial class LayerItemViewModel : ObservableObject
{
    private const int SnippetLength = 24;
    private readonly LayersViewModel _owner;

    public LayerItemViewModel(LayersViewModel owner, Annotation annotation)
    {
        _owner = owner;
        Annotation = annotation;
        Refresh();
    }

    public Annotation Annotation { get; }

    public AnnotationKind Kind => Annotation.Kind;

    /// <summary>Resource key of the row's icon (the matching tool icon).</summary>
    public string IconKey => Annotation switch
    {
        RedactAnnotation { Mode: RedactMode.Blur } => "IconBlur",
        RedactAnnotation => "IconPixelate",
        StepAnnotation => "IconStep",
        _ => Kind switch
        {
            AnnotationKind.Rectangle => "IconRectangle",
            AnnotationKind.Ellipse => "IconEllipse",
            AnnotationKind.Line => "IconLine",
            AnnotationKind.Arrow => "IconArrow",
            AnnotationKind.Pen => "IconPen",
            AnnotationKind.Highlighter => "IconHighlighter",
            _ => "IconText",
        },
    };

    [ObservableProperty]
    public partial string Label { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial RgbColor Color { get; private set; }

    /// <summary>Bound to the eye toggle: a change here is an undoable command.</summary>
    public bool IsVisible
    {
        get => Annotation.IsVisible;
        set
        {
            if (value != Annotation.IsVisible)
            {
                _owner.SetVisibility(this, value);
            }
        }
    }

    /// <summary>Re-reads the annotation after it changed.</summary>
    public void Refresh()
    {
        Label = Describe(Annotation);
        // A redaction's color is not used; show its icon in grey.
        Color = Annotation is RedactAnnotation ? new RgbColor(0x8A, 0x90, 0x99) : Annotation.Style.Color;
        OnPropertyChanged(nameof(IconKey));
        OnPropertyChanged(nameof(IsVisible));
    }

    public static string Describe(Annotation annotation) => annotation switch
    {
        TextAnnotation t when !string.IsNullOrWhiteSpace(t.Text) => Snippet(t.Text),
        TextAnnotation => "Text",
        RectangleAnnotation => "Rectangle",
        EllipseAnnotation => "Ellipse",
        ArrowAnnotation => "Arrow",
        LineAnnotation => "Line",
        PenAnnotation => "Pen",
        HighlighterAnnotation => "Highlighter",
        RedactAnnotation { Mode: RedactMode.Blur } => "Blur",
        RedactAnnotation => "Pixelate",
        StepAnnotation s => $"Step {s.Number}",
        _ => annotation.Kind.ToString(),
    };

    private static string Snippet(string text)
    {
        string oneLine = string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        return oneLine.Length <= SnippetLength ? $"“{oneLine}”" : $"“{oneLine[..(SnippetLength - 1)].TrimEnd()}…”";
    }
}

/// <summary>
/// The editor's layers panel: one row per annotation, topmost first. Selecting a row selects the
/// annotation (even a hidden or covered one); visibility and order changes are undoable.
/// </summary>
public sealed partial class LayersViewModel : ObservableObject
{
    private readonly DocumentSession _session;
    private bool _syncingSelection;

    public LayersViewModel(DocumentSession session)
    {
        _session = session;
        _session.Document.Changed += OnDocumentChanged;
        _session.PropertyChanged += OnSessionPropertyChanged;
        Rebuild();
    }

    /// <summary>Topmost layer first, as in most editors.</summary>
    public ObservableCollection<LayerItemViewModel> Items { get; } = [];

    public bool IsEmpty => Items.Count == 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MoveUpCommand), nameof(MoveDownCommand))]
    public partial LayerItemViewModel? SelectedItem { get; set; }

    public void Detach()
    {
        _session.Document.Changed -= OnDocumentChanged;
        _session.PropertyChanged -= OnSessionPropertyChanged;
    }

    internal void SetVisibility(LayerItemViewModel item, bool visible)
    {
        _session.CommitPendingEdits();
        var before = item.Annotation.Clone();
        var after = item.Annotation.Clone();
        after.IsVisible = visible;
        _session.UndoStack.Execute(new ModifyAnnotationCommand(_session.Document, item.Annotation, before, after, visible ? "Show" : "Hide"));
    }

    /// <summary>Up in the list = towards the top of the stack.</summary>
    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveUp() => Move(+1);

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveDown() => Move(-1);

    private bool CanMoveUp() => SelectedItem is { } item && _session.Document.IndexOf(item.Annotation) < _session.Document.Annotations.Count - 1;

    private bool CanMoveDown() => SelectedItem is { } item && _session.Document.IndexOf(item.Annotation) > 0;

    private void Move(int step)
    {
        if (SelectedItem is not { } item)
        {
            return;
        }

        _session.CommitPendingEdits();
        int index = _session.Document.IndexOf(item.Annotation);
        int target = index + step;
        if (index >= 0 && target >= 0 && target < _session.Document.Annotations.Count)
        {
            _session.UndoStack.Execute(new ReorderAnnotationCommand(_session.Document, item.Annotation, target));
        }
    }

    partial void OnSelectedItemChanged(LayerItemViewModel? value)
    {
        if (!_syncingSelection)
        {
            _session.SelectedAnnotation = value?.Annotation;
        }
    }

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DocumentSession.SelectedAnnotation))
        {
            SyncSelection();
        }
    }

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        if (e.Kind == DocumentChangeKind.Modified && e.Annotation is not null)
        {
            Items.FirstOrDefault(i => ReferenceEquals(i.Annotation, e.Annotation))?.Refresh();
            return;
        }

        Rebuild();
    }

    private void Rebuild()
    {
        // Annotations compare by reference (they have no value equality), so rows survive a reorder.
        var existing = Items.ToDictionary(i => i.Annotation);
        var wanted = _session.Document.Annotations.Reverse()
            .Select(a => existing.TryGetValue(a, out var item) ? item : new LayerItemViewModel(this, a))
            .ToList();

        _syncingSelection = true;
        try
        {
            Items.Clear();
            foreach (var item in wanted)
            {
                Items.Add(item);
            }
        }
        finally
        {
            _syncingSelection = false;
        }

        OnPropertyChanged(nameof(IsEmpty));
        SyncSelection();
        MoveUpCommand.NotifyCanExecuteChanged();
        MoveDownCommand.NotifyCanExecuteChanged();
    }

    private void SyncSelection()
    {
        _syncingSelection = true;
        try
        {
            SelectedItem = Items.FirstOrDefault(i => ReferenceEquals(i.Annotation, _session.SelectedAnnotation));
        }
        finally
        {
            _syncingSelection = false;
        }
    }
}
