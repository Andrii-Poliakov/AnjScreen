using AnjScreen.Models;

namespace AnjScreen.Editing;

public interface IUndoableCommand
{
    string Description { get; }

    void Do();

    void Undo();
}

/// <summary>
/// Per-document undo history. The capture overlay and the editor share one instance, so history
/// survives the overlay → editor handoff. It is not persisted.
/// </summary>
public sealed class UndoStack
{
    private readonly Stack<IUndoableCommand> _undo = new();
    private readonly Stack<IUndoableCommand> _redo = new();

    public event EventHandler? Changed;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public int UndoCount => _undo.Count;

    /// <summary>Runs the command and records it.</summary>
    public void Execute(IUndoableCommand command)
    {
        command.Do();
        Push(command);
    }

    /// <summary>Records a command whose effect is already applied (e.g. a finished drag).</summary>
    public void Push(IUndoableCommand command)
    {
        _undo.Push(command);
        _redo.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Undo()
    {
        if (_undo.TryPop(out var command))
        {
            command.Undo();
            _redo.Push(command);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Redo()
    {
        if (_redo.TryPop(out var command))
        {
            command.Do();
            _undo.Push(command);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}

public sealed class AddAnnotationCommand(CaptureDocument document, Annotation annotation, int? index = null) : IUndoableCommand
{
    private readonly int _index = index ?? document.Annotations.Count;

    public string Description => $"Add {annotation.Kind}";

    public Annotation Annotation => annotation;

    public void Do() => document.Insert(_index, annotation);

    public void Undo() => document.RemoveAt(document.IndexOf(annotation));
}

public sealed class RemoveAnnotationCommand(CaptureDocument document, Annotation annotation) : IUndoableCommand
{
    private int _index = -1;

    public string Description => $"Delete {annotation.Kind}";

    public void Do()
    {
        _index = document.IndexOf(annotation);
        document.RemoveAt(_index);
    }

    public void Undo() => document.Insert(_index, annotation);
}

/// <summary>
/// Any change to one annotation's values (move, resize, restyle, text edit, visibility): stores a
/// snapshot before and after, and copies the right one back into the live object.
/// </summary>
public sealed class ModifyAnnotationCommand : IUndoableCommand
{
    private readonly CaptureDocument _document;
    private readonly Annotation _target;
    private readonly Annotation _before;
    private readonly Annotation _after;

    public ModifyAnnotationCommand(CaptureDocument document, Annotation target, Annotation before, Annotation after, string description)
    {
        _document = document;
        _target = target;
        _before = before.Clone();
        _after = after.Clone();
        Description = description;
    }

    public string Description { get; }

    public void Do()
    {
        _target.CopyFrom(_after);
        _document.NotifyModified(_target);
    }

    public void Undo()
    {
        _target.CopyFrom(_before);
        _document.NotifyModified(_target);
    }
}

public sealed class ReorderAnnotationCommand(CaptureDocument document, Annotation annotation, int newIndex) : IUndoableCommand
{
    private int _oldIndex = -1;

    public string Description => "Reorder";

    public void Do()
    {
        _oldIndex = document.IndexOf(annotation);
        document.Move(_oldIndex, newIndex);
    }

    public void Undo() => document.Move(document.IndexOf(annotation), _oldIndex);
}

/// <summary>The visible area of the original: offset inside original.png and size.</summary>
public readonly record struct CropState(int X, int Y, int Width, int Height)
{
    public static CropState Of(CaptureDocument document) => new(document.CropX, document.CropY, document.Width, document.Height);
}

/// <summary>Crops (or un-crops) the image. Layers keep their place on the picture.</summary>
public sealed class CropCommand(CaptureDocument document, CropState before, CropState after) : IUndoableCommand
{
    public string Description => "Crop";

    public void Do() => document.SetCrop(after.X, after.Y, after.Width, after.Height);

    public void Undo() => document.SetCrop(before.X, before.Y, before.Width, before.Height);
}
