using System.Collections.ObjectModel;
using AnjScreen.Editing;
using AnjScreen.Models;
using AnjScreen.Rendering;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnjScreen.ViewModels;

public sealed partial class SwatchViewModel(RgbColor color) : ObservableObject
{
    public RgbColor Color { get; } = color;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

public sealed partial class ThicknessOptionViewModel(double value) : ObservableObject
{
    public double Value { get; } = value;

    /// <summary>Size of the preview dot on the button.</summary>
    public double DotSize => Math.Min(16, Value + 2);

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

public sealed partial class FontSizeOptionViewModel(double value) : ObservableObject
{
    public double Value { get; } = value;

    /// <summary>Size of the "A" on the button.</summary>
    public double GlyphSize => Math.Clamp(Value * 0.6, 10, 20);

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>
/// Active tool, color and thickness. Shared by the capture overlay and the editor. A style change
/// restyles the selected annotation (undoable) or, with nothing selected, sets the next annotation's style.
/// </summary>
public sealed partial class AnnotationToolbarViewModel : ObservableObject
{
    public static readonly IReadOnlyList<RgbColor> PresetColors =
    [
        new(0xE5, 0x39, 0x35), // red
        new(0xFB, 0x8C, 0x00), // orange
        new(0xFD, 0xD8, 0x35), // yellow
        new(0x43, 0xA0, 0x47), // green
        new(0x1E, 0x88, 0xE5), // blue
        new(0x8E, 0x24, 0xAA), // purple
        new(0x21, 0x21, 0x21), // black
        new(0xFF, 0xFF, 0xFF), // white
    ];

    public static readonly IReadOnlyList<double> PresetThicknesses = [2, 4, 8];

    public static readonly IReadOnlyList<double> PresetFontSizes = [14, 20, 32];

    public const double HighlighterOpacity = 0.4;

    public AnnotationToolbarViewModel(RgbColor color, double thickness, double fontSize)
    {
        Swatches = new ObservableCollection<SwatchViewModel>(PresetColors.Select(c => new SwatchViewModel(c)));
        Thicknesses = new ObservableCollection<ThicknessOptionViewModel>(PresetThicknesses.Select(t => new ThicknessOptionViewModel(t)));
        FontSizes = new ObservableCollection<FontSizeOptionViewModel>(PresetFontSizes.Select(f => new FontSizeOptionViewModel(f)));
        Color = color;
        Thickness = thickness;
        FontSize = fontSize;
        UpdateSwatchSelection();
        UpdateThicknessSelection();
        UpdateFontSizeSelection();
    }

    public ObservableCollection<SwatchViewModel> Swatches { get; }

    public ObservableCollection<ThicknessOptionViewModel> Thicknesses { get; }

    public ObservableCollection<FontSizeOptionViewModel> FontSizes { get; }

    /// <summary>The document the style commands apply to (null while no capture exists yet).</summary>
    [ObservableProperty]
    public partial DocumentSession? Session { get; set; }

    [ObservableProperty]
    public partial ToolKind ActiveTool { get; set; } = ToolKind.Select;

    [ObservableProperty]
    public partial RgbColor Color { get; set; }

    [ObservableProperty]
    public partial double Thickness { get; set; }

    [ObservableProperty]
    public partial double FontSize { get; set; }

    /// <summary>New text gets a semi-transparent plate behind it.</summary>
    [ObservableProperty]
    public partial bool TextBackground { get; set; }

    /// <summary>New redactions blur instead of pixelating.</summary>
    [ObservableProperty]
    public partial bool RedactBlur { get; set; }

    /// <summary>The window offers cropping (the editor; not the capture overlay).</summary>
    public bool AllowsCrop { get; init; }

    /// <summary>True while the Text tool is active or a text is selected (shows the text background switch).</summary>
    public bool IsTextContext => ActiveTool == ToolKind.Text || Session?.SelectedAnnotation is TextAnnotation;

    /// <summary>True while the Step tool is active or a badge is selected.</summary>
    public bool IsStepContext => ActiveTool == ToolKind.Step || Session?.SelectedAnnotation is StepAnnotation;

    /// <summary>True while the Pixelate tool is active or a redaction is selected (shows the pixelate/blur switch).</summary>
    public bool IsRedactContext => ActiveTool == ToolKind.Redact || Session?.SelectedAnnotation is RedactAnnotation;

    /// <summary>Text and step badges are sized by text size; everything else by thickness (strength for redactions).</summary>
    public bool ShowsFontSizes => IsTextContext || IsStepContext;

    public RedactMode NewRedactMode => RedactBlur ? RedactMode.Blur : RedactMode.Pixelate;

    /// <summary>Style for a new annotation made with <paramref name="tool"/>.</summary>
    public AnnotationStyle StyleFor(ToolKind tool) => tool == ToolKind.Highlighter
        ? new AnnotationStyle(Color, HighlighterThickness(Thickness), HighlighterOpacity, FontSize)
        : new AnnotationStyle(Color, Thickness, 1.0, FontSize);

    [RelayCommand]
    private void SelectTool(ToolKind tool)
    {
        if (tool == ToolKind.Crop && !AllowsCrop)
        {
            return;
        }

        ActiveTool = tool;
        if (tool != ToolKind.Select && Session is not null)
        {
            Session.SelectedAnnotation = null;
        }
    }

    [RelayCommand]
    private void SetColor(SwatchViewModel? swatch)
    {
        if (swatch is null)
        {
            return;
        }

        Color = swatch.Color;
        Restyle(s => s with { Color = swatch.Color });
    }

    /// <summary>Opens the color dialog for a custom color (set by the window that owns the toolbar).</summary>
    public Func<RgbColor, RgbColor?>? ColorChooser { get; init; }

    public bool CanChooseColor => ColorChooser is not null;

    [RelayCommand(CanExecute = nameof(CanChooseColor))]
    private void MoreColors()
    {
        var initial = Session?.SelectedAnnotation?.Style.Color ?? Color;
        if (ColorChooser?.Invoke(initial) is { } chosen)
        {
            Color = chosen;
            Restyle(s => s with { Color = chosen });
        }
    }

    [RelayCommand]
    private void SetThickness(ThicknessOptionViewModel? option)
    {
        if (option is null)
        {
            return;
        }

        double thickness = option.Value;
        Thickness = thickness;
        Restyle(s => s.Opacity < 1 ? s with { Thickness = HighlighterThickness(thickness) } : s with { Thickness = thickness });
    }

    [RelayCommand]
    private void SetFontSize(FontSizeOptionViewModel? option)
    {
        if (option is null)
        {
            return;
        }

        FontSize = option.Value;
        Restyle(s => s with { FontSize = option.Value });
    }

    /// <summary>Turns the plate behind text on or off: for the selected text, or for new text.</summary>
    [RelayCommand]
    private void ToggleTextBackground()
    {
        if (Session?.SelectedAnnotation is TextAnnotation text)
        {
            TextBackground = !text.HasBackground;
            if (ReferenceEquals(text, Session.EditingText))
            {
                // Being typed: change it live; finishing the edit records one undo step with everything.
                text.HasBackground = TextBackground;
                Session.Document.NotifyModified(text);
                return;
            }

            var before = text.Clone();
            var after = (TextAnnotation)text.Clone();
            after.HasBackground = TextBackground;
            Session.UndoStack.Execute(new ModifyAnnotationCommand(Session.Document, text, before, after, "Text background"));
            return;
        }

        TextBackground = !TextBackground;
    }

    /// <summary>Switches between pixelate and blur: for the selected redaction, or for new ones.</summary>
    [RelayCommand]
    private void ToggleRedactMode()
    {
        if (Session?.SelectedAnnotation is RedactAnnotation redaction)
        {
            var before = redaction.Clone();
            var after = (RedactAnnotation)redaction.Clone();
            after.Mode = redaction.Mode == RedactMode.Blur ? RedactMode.Pixelate : RedactMode.Blur;
            RedactBlur = after.Mode == RedactMode.Blur;
            Session.UndoStack.Execute(new ModifyAnnotationCommand(Session.Document, redaction, before, after, "Pixelate or blur"));
            return;
        }

        RedactBlur = !RedactBlur;
    }

    /// <summary>Moves the selected annotation one layer up (Ctrl+]).</summary>
    [RelayCommand]
    private void BringForward() => MoveSelection(+1);

    /// <summary>Moves the selected annotation one layer down (Ctrl+[).</summary>
    [RelayCommand]
    private void SendBackward() => MoveSelection(-1);

    private void MoveSelection(int step)
    {
        Session?.CommitPendingEdits();
        if (Session?.SelectedAnnotation is not { } selected)
        {
            return;
        }

        var doc = Session.Document;
        int index = doc.IndexOf(selected);
        int target = index + step;
        if (index < 0 || target < 0 || target >= doc.Annotations.Count)
        {
            return;
        }

        Session.UndoStack.Execute(new ReorderAnnotationCommand(doc, selected, target));
    }

    partial void OnActiveToolChanged(ToolKind value) => NotifyContext();

    private void NotifyContext()
    {
        OnPropertyChanged(nameof(IsTextContext));
        OnPropertyChanged(nameof(IsStepContext));
        OnPropertyChanged(nameof(IsRedactContext));
        OnPropertyChanged(nameof(ShowsFontSizes));
    }

    partial void OnSessionChanged(DocumentSession? oldValue, DocumentSession? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= OnSessionPropertyChanged;
        }

        if (newValue is not null)
        {
            newValue.PropertyChanged += OnSessionPropertyChanged;
        }

        NotifyContext();
    }

    private void OnSessionPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DocumentSession.SelectedAnnotation))
        {
            if (Session?.SelectedAnnotation is TextAnnotation text)
            {
                TextBackground = text.HasBackground;
            }
            else if (Session?.SelectedAnnotation is RedactAnnotation redaction)
            {
                RedactBlur = redaction.Mode == RedactMode.Blur;
            }

            NotifyContext();
        }
    }

    partial void OnRedactBlurChanged(bool value) => OnPropertyChanged(nameof(NewRedactMode));

    partial void OnFontSizeChanged(double value) => UpdateFontSizeSelection();

    private void UpdateFontSizeSelection()
    {
        if (FontSizes is null)
        {
            return;
        }

        foreach (var f in FontSizes)
        {
            f.IsSelected = Math.Abs(f.Value - FontSize) < 0.001;
        }
    }

    private static double HighlighterThickness(double thickness) => Math.Max(12, thickness * 4);

    partial void OnColorChanged(RgbColor value) => UpdateSwatchSelection();

    partial void OnThicknessChanged(double value) => UpdateThicknessSelection();

    private void UpdateThicknessSelection()
    {
        if (Thicknesses is null)
        {
            return;
        }

        foreach (var t in Thicknesses)
        {
            t.IsSelected = Math.Abs(t.Value - Thickness) < 0.001;
        }
    }

    private void UpdateSwatchSelection()
    {
        foreach (var s in Swatches)
        {
            s.IsSelected = s.Color == Color;
        }
    }

    private void Restyle(Func<AnnotationStyle, AnnotationStyle> change)
    {
        if (Session?.SelectedAnnotation is not { } target)
        {
            return;
        }

        if (ReferenceEquals(target, Session.EditingText))
        {
            // Being typed: restyle live; finishing the edit records one undo step with everything.
            target.Style = change(target.Style);
            AnnotationRenderer.FitText(Session.EditingText);
            Session.Document.NotifyModified(target);
            return;
        }

        var before = target.Clone();
        var after = target.Clone();
        after.Style = change(after.Style);
        if (after is TextAnnotation text)
        {
            AnnotationRenderer.FitText(text); // a new font size changes the box size
        }
        else if (after is StepAnnotation step && after.Style.FontSize != before.Style.FontSize)
        {
            var b = step.Bounds;
            step.Bounds = StepAnnotation.BoundsAt(new PointD(b.X + b.Width / 2, b.Y + b.Height / 2), after.Style.FontSize);
        }

        if (after.Style != before.Style)
        {
            Session.UndoStack.Execute(new ModifyAnnotationCommand(Session.Document, target, before, after, "Restyle"));
        }
    }
}
