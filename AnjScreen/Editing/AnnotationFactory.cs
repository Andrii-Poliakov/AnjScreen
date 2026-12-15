using AnjScreen.Models;

namespace AnjScreen.Editing;

public enum ToolKind
{
    Select,
    Rectangle,
    Ellipse,
    Line,
    Arrow,
    Pen,
    Highlighter,
    Text,

    /// <summary>Pixelate or blur an area.</summary>
    Redact,

    /// <summary>Numbered step badge: each click places the next number.</summary>
    Step,

    /// <summary>Crop the image (editor only).</summary>
    Crop,
}

/// <summary>Creates annotations from a drag and updates their geometry while the drag continues.</summary>
public static class AnnotationFactory
{
    /// <summary>Points closer than this to the previous one are skipped (light smoothing, smaller files).</summary>
    public const double MinStrokeStep = 1.5;

    public static Annotation? Create(ToolKind tool, AnnotationStyle style, PointD start) => tool switch
    {
        ToolKind.Rectangle => new RectangleAnnotation { Style = style, Bounds = new RectD(start.X, start.Y, 0, 0) },
        ToolKind.Ellipse => new EllipseAnnotation { Style = style, Bounds = new RectD(start.X, start.Y, 0, 0) },
        ToolKind.Line => new LineAnnotation { Style = style, Start = start, End = start },
        ToolKind.Arrow => new ArrowAnnotation { Style = style, Start = start, End = start },
        ToolKind.Pen => new PenAnnotation { Style = style, Points = [start] },
        ToolKind.Highlighter => new HighlighterAnnotation { Style = style, Points = [start] },
        ToolKind.Redact => new RedactAnnotation { Style = style, Bounds = new RectD(start.X, start.Y, 0, 0) },
        _ => null,
    };

    /// <summary>
    /// Updates a shape being drawn. With <paramref name="constrain"/> (Shift): squares and circles,
    /// and lines/arrows snapped to 45° steps.
    /// </summary>
    public static void Update(Annotation annotation, PointD start, PointD current, bool constrain)
    {
        switch (annotation)
        {
            case BoxAnnotation box:
                if (constrain)
                {
                    double size = Math.Max(Math.Abs(current.X - start.X), Math.Abs(current.Y - start.Y));
                    current = new PointD(start.X + Math.CopySign(size, current.X - start.X), start.Y + Math.CopySign(size, current.Y - start.Y));
                }

                box.Bounds = RectD.FromPoints(start, current);
                break;
            case SegmentAnnotation segment:
                segment.End = constrain ? SnapAngle(start, current) : current;
                break;
            case StrokeAnnotation stroke:
                if (stroke.Points.Count == 0 || PointD.Distance(stroke.Points[^1], current) >= MinStrokeStep)
                {
                    stroke.Points.Add(current);
                }

                break;
        }
    }

    /// <summary>True if the finished shape is too small to keep (a click without a real drag).</summary>
    public static bool IsDegenerate(Annotation annotation) => annotation switch
    {
        BoxAnnotation box => box.Bounds.Width < 2 && box.Bounds.Height < 2,
        SegmentAnnotation s => PointD.Distance(s.Start, s.End) < 2,
        _ => false, // a single pen click is a dot, which is intentional
    };

    public static PointD SnapAngle(PointD start, PointD current)
    {
        double dx = current.X - start.X, dy = current.Y - start.Y;
        double length = Math.Sqrt(dx * dx + dy * dy);
        double angle = Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4)) * (Math.PI / 4);
        return new PointD(start.X + length * Math.Cos(angle), start.Y + length * Math.Sin(angle));
    }
}
