using System.Text.Json.Serialization;

namespace AnjScreen.Models;

public enum AnnotationKind
{
    Rectangle,
    Ellipse,
    Line,
    Arrow,
    Pen,
    Highlighter,
    Text,
    Redact,
    Step,
}

/// <summary>How a redaction hides what is under it.</summary>
public enum RedactMode
{
    Pixelate,
    Blur,
}

/// <summary>How an annotation is drawn. Immutable: a restyle replaces the whole style.</summary>
public sealed record AnnotationStyle(RgbColor Color, double Thickness, double Opacity = 1.0, double FontSize = 20)
{
    public static AnnotationStyle Default { get; } = new(RgbColor.Red, 4);
}

/// <summary>
/// One editable layer of a capture. Geometry is in source-image pixels, so zoom and display scaling
/// never change stored data. Z-order is the position in <see cref="CaptureDocument.Annotations"/>.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(RectangleAnnotation), "rectangle")]
[JsonDerivedType(typeof(EllipseAnnotation), "ellipse")]
[JsonDerivedType(typeof(LineAnnotation), "line")]
[JsonDerivedType(typeof(ArrowAnnotation), "arrow")]
[JsonDerivedType(typeof(PenAnnotation), "pen")]
[JsonDerivedType(typeof(HighlighterAnnotation), "highlighter")]
[JsonDerivedType(typeof(TextAnnotation), "text")]
[JsonDerivedType(typeof(RedactAnnotation), "redact")]
[JsonDerivedType(typeof(StepAnnotation), "step")]
public abstract class Annotation
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public bool IsVisible { get; set; } = true;

    public AnnotationStyle Style { get; set; } = AnnotationStyle.Default;

    [JsonIgnore]
    public abstract AnnotationKind Kind { get; }

    /// <summary>Axis-aligned bounds of the geometry, not including stroke thickness.</summary>
    public abstract RectD GetBounds();

    public abstract void Offset(double dx, double dy);

    /// <summary>A deep copy with the same <see cref="Id"/>.</summary>
    public Annotation Clone()
    {
        var copy = CreateEmpty();
        copy.CopyFrom(this);
        return copy;
    }

    /// <summary>Copies every value (including the ID) from an annotation of the same type.</summary>
    public virtual void CopyFrom(Annotation other)
    {
        if (other.GetType() != GetType())
        {
            throw new ArgumentException($"Cannot copy {other.GetType().Name} into {GetType().Name}.", nameof(other));
        }

        Id = other.Id;
        IsVisible = other.IsVisible;
        Style = other.Style;
    }

    protected abstract Annotation CreateEmpty();
}

/// <summary>An annotation defined by a rectangle: rectangle, ellipse, text box.</summary>
public abstract class BoxAnnotation : Annotation
{
    public RectD Bounds { get; set; }

    public override RectD GetBounds() => Bounds;

    public override void Offset(double dx, double dy) => Bounds = Bounds.Offset(dx, dy);

    public override void CopyFrom(Annotation other)
    {
        base.CopyFrom(other);
        Bounds = ((BoxAnnotation)other).Bounds;
    }
}

public sealed class RectangleAnnotation : BoxAnnotation
{
    public override AnnotationKind Kind => AnnotationKind.Rectangle;
    protected override Annotation CreateEmpty() => new RectangleAnnotation();
}

public sealed class EllipseAnnotation : BoxAnnotation
{
    public override AnnotationKind Kind => AnnotationKind.Ellipse;
    protected override Annotation CreateEmpty() => new EllipseAnnotation();
}

public sealed class TextAnnotation : BoxAnnotation
{
    public string Text { get; set; } = string.Empty;

    /// <summary>Draws a semi-transparent plate behind the text for readability.</summary>
    public bool HasBackground { get; set; }

    /// <summary>
    /// True: the box grows with the text and lines only break at Enter. False (after the box was resized):
    /// lines wrap at the box width.
    /// </summary>
    public bool AutoSize { get; set; } = true;

    public override AnnotationKind Kind => AnnotationKind.Text;

    public override void CopyFrom(Annotation other)
    {
        base.CopyFrom(other);
        var t = (TextAnnotation)other;
        Text = t.Text;
        HasBackground = t.HasBackground;
        AutoSize = t.AutoSize;
    }

    protected override Annotation CreateEmpty() => new TextAnnotation();
}

/// <summary>
/// Hides an area by pixelating or blurring it. The pixels come from the unannotated original, so moving or
/// resizing the area, or undoing it, always shows the right result. Strength follows the line thickness.
/// </summary>
public sealed class RedactAnnotation : BoxAnnotation
{
    [JsonConverter(typeof(JsonStringEnumConverter<RedactMode>))]
    public RedactMode Mode { get; set; }

    public override AnnotationKind Kind => AnnotationKind.Redact;

    /// <summary>Pixel block size (pixelate) or blur radius for a toolbar thickness: 2, 4, 8 → 6, 12, 24 px.</summary>
    public static int EffectSize(double thickness) => (int)Math.Clamp(Math.Round(thickness * 3), 4, 64);

    public override void CopyFrom(Annotation other)
    {
        base.CopyFrom(other);
        Mode = ((RedactAnnotation)other).Mode;
    }

    protected override Annotation CreateEmpty() => new RedactAnnotation();
}

/// <summary>A numbered circle (1, 2, 3…) for step-by-step instructions. Its size follows the text size.</summary>
public sealed class StepAnnotation : BoxAnnotation
{
    public int Number { get; set; } = 1;

    public override AnnotationKind Kind => AnnotationKind.Step;

    /// <summary>Circle diameter for a toolbar text size: 14, 20, 32 → 24, 34, 54 px.</summary>
    public static double Diameter(double fontSize) => Math.Round(Math.Max(8, fontSize) * 1.7);

    /// <summary>A square of <see cref="Diameter"/> centred on <paramref name="center"/>.</summary>
    public static RectD BoundsAt(PointD center, double fontSize)
    {
        double d = Diameter(fontSize);
        return new RectD(center.X - d / 2, center.Y - d / 2, d, d);
    }

    /// <summary>The next number for a new badge: one more than the highest so far.</summary>
    public static int NextNumber(CaptureDocument document) =>
        document.Annotations.OfType<StepAnnotation>().Select(s => s.Number).DefaultIfEmpty(0).Max() + 1;

    public override void CopyFrom(Annotation other)
    {
        base.CopyFrom(other);
        Number = ((StepAnnotation)other).Number;
    }

    protected override Annotation CreateEmpty() => new StepAnnotation();
}

/// <summary>An annotation defined by two endpoints: line, arrow.</summary>
public abstract class SegmentAnnotation : Annotation
{
    public PointD Start { get; set; }
    public PointD End { get; set; }

    public override RectD GetBounds() => RectD.FromPoints(Start, End);

    public override void Offset(double dx, double dy)
    {
        Start = Start.Offset(dx, dy);
        End = End.Offset(dx, dy);
    }

    public override void CopyFrom(Annotation other)
    {
        base.CopyFrom(other);
        var s = (SegmentAnnotation)other;
        Start = s.Start;
        End = s.End;
    }
}

public sealed class LineAnnotation : SegmentAnnotation
{
    public override AnnotationKind Kind => AnnotationKind.Line;
    protected override Annotation CreateEmpty() => new LineAnnotation();
}

public sealed class ArrowAnnotation : SegmentAnnotation
{
    public override AnnotationKind Kind => AnnotationKind.Arrow;
    protected override Annotation CreateEmpty() => new ArrowAnnotation();
}

/// <summary>A freehand stroke stored as a point list: pen, highlighter.</summary>
public abstract class StrokeAnnotation : Annotation
{
    public List<PointD> Points { get; set; } = [];

    public override RectD GetBounds()
    {
        if (Points.Count == 0)
        {
            return default;
        }

        double minX = Points.Min(p => p.X), minY = Points.Min(p => p.Y);
        double maxX = Points.Max(p => p.X), maxY = Points.Max(p => p.Y);
        return new RectD(minX, minY, maxX - minX, maxY - minY);
    }

    public override void Offset(double dx, double dy)
    {
        for (int i = 0; i < Points.Count; i++)
        {
            Points[i] = Points[i].Offset(dx, dy);
        }
    }

    public override void CopyFrom(Annotation other)
    {
        base.CopyFrom(other);
        Points = [.. ((StrokeAnnotation)other).Points];
    }
}

public sealed class PenAnnotation : StrokeAnnotation
{
    public override AnnotationKind Kind => AnnotationKind.Pen;
    protected override Annotation CreateEmpty() => new PenAnnotation();
}

public sealed class HighlighterAnnotation : StrokeAnnotation
{
    public override AnnotationKind Kind => AnnotationKind.Highlighter;
    protected override Annotation CreateEmpty() => new HighlighterAnnotation();
}
