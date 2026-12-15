using AnjScreen.Models;
using AnjScreen.Rendering;

namespace AnjScreen.Editing;

/// <summary>Which part of an annotation a handle drags.</summary>
public enum HandleKind
{
    None,
    TopLeft,
    Top,
    TopRight,
    Right,
    BottomRight,
    Bottom,
    BottomLeft,
    Left,
    Start,
    End,
}

/// <summary>Geometry-only hit testing in document pixels. Pure math, so it is unit-testable.</summary>
public static class HitTesting
{
    /// <summary>The topmost visible annotation at <paramref name="p"/>, or null.</summary>
    public static Annotation? FindTopmost(CaptureDocument document, PointD p, double tolerance)
    {
        for (int i = document.Annotations.Count - 1; i >= 0; i--)
        {
            var a = document.Annotations[i];
            if (a.IsVisible && Hit(a, p, tolerance))
            {
                return a;
            }
        }

        return null;
    }

    public static bool Hit(Annotation annotation, PointD p, double tolerance)
    {
        double reach = annotation.Style.Thickness / 2 + tolerance;
        switch (annotation)
        {
            case RectangleAnnotation r:
                return NearRectEdge(r.Bounds, p, reach);
            case EllipseAnnotation e:
                return NearEllipse(e.Bounds, p, reach);
            case TextAnnotation or RedactAnnotation:
                return ((BoxAnnotation)annotation).Bounds.Inflate(tolerance).Contains(p);
            case StepAnnotation n:
                return InsideEllipse(n.Bounds.Inflate(tolerance), p);
            case ArrowAnnotation a:
                // The shaft, or anywhere near the head.
                return DistanceToSegment(p, a.Start, a.End) <= reach
                    || PointD.Distance(p, a.End) <= AnnotationRenderer.ArrowHeadLength(a.Style.Thickness) * 0.7 + tolerance;
            case SegmentAnnotation s:
                return DistanceToSegment(p, s.Start, s.End) <= reach;
            case StrokeAnnotation s:
                if (s.Points.Count == 1)
                {
                    return PointD.Distance(p, s.Points[0]) <= reach;
                }

                for (int i = 1; i < s.Points.Count; i++)
                {
                    if (DistanceToSegment(p, s.Points[i - 1], s.Points[i]) <= reach)
                    {
                        return true;
                    }
                }

                return false;
            default:
                return false;
        }
    }

    /// <summary>Resize/endpoint handles in document pixels, for the annotation types that have them.</summary>
    public static IEnumerable<(HandleKind Kind, PointD Position)> GetHandles(Annotation annotation)
    {
        switch (annotation)
        {
            case BoxAnnotation box:
                var b = box.Bounds;
                double cx = b.X + b.Width / 2, cy = b.Y + b.Height / 2;
                yield return (HandleKind.TopLeft, new PointD(b.X, b.Y));
                yield return (HandleKind.Top, new PointD(cx, b.Y));
                yield return (HandleKind.TopRight, new PointD(b.Right, b.Y));
                yield return (HandleKind.Right, new PointD(b.Right, cy));
                yield return (HandleKind.BottomRight, new PointD(b.Right, b.Bottom));
                yield return (HandleKind.Bottom, new PointD(cx, b.Bottom));
                yield return (HandleKind.BottomLeft, new PointD(b.X, b.Bottom));
                yield return (HandleKind.Left, new PointD(b.X, cy));
                break;
            case SegmentAnnotation s:
                yield return (HandleKind.Start, s.Start);
                yield return (HandleKind.End, s.End);
                break;
        }
    }

    public static HandleKind FindHandle(Annotation annotation, PointD p, double handleRadius)
    {
        foreach (var (kind, pos) in GetHandles(annotation))
        {
            if (Math.Abs(p.X - pos.X) <= handleRadius && Math.Abs(p.Y - pos.Y) <= handleRadius)
            {
                return kind;
            }
        }

        return HandleKind.None;
    }

    /// <summary>Applies a handle drag. <paramref name="original"/> is the state when the drag began.</summary>
    public static void ApplyHandle(Annotation target, Annotation original, HandleKind handle, PointD p)
    {
        switch (target)
        {
            case BoxAnnotation box when original is BoxAnnotation o:
                double left = o.Bounds.X, top = o.Bounds.Y, right = o.Bounds.Right, bottom = o.Bounds.Bottom;
                switch (handle)
                {
                    case HandleKind.TopLeft: left = p.X; top = p.Y; break;
                    case HandleKind.Top: top = p.Y; break;
                    case HandleKind.TopRight: right = p.X; top = p.Y; break;
                    case HandleKind.Right: right = p.X; break;
                    case HandleKind.BottomRight: right = p.X; bottom = p.Y; break;
                    case HandleKind.Bottom: bottom = p.Y; break;
                    case HandleKind.BottomLeft: left = p.X; bottom = p.Y; break;
                    case HandleKind.Left: left = p.X; break;
                }

                box.Bounds = RectD.FromPoints(new PointD(left, top), new PointD(right, bottom));
                break;
            case SegmentAnnotation s:
                if (handle == HandleKind.Start) s.Start = p;
                else if (handle == HandleKind.End) s.End = p;
                break;
        }
    }

    public static double DistanceToSegment(PointD p, PointD a, PointD b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double lengthSquared = dx * dx + dy * dy;
        if (lengthSquared < 1e-9)
        {
            return PointD.Distance(p, a);
        }

        double t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lengthSquared, 0, 1);
        return PointD.Distance(p, new PointD(a.X + t * dx, a.Y + t * dy));
    }

    private static bool NearRectEdge(RectD r, PointD p, double reach)
    {
        if (!r.Inflate(reach).Contains(p))
        {
            return false;
        }

        // Inside the outer band but outside the inner rectangle = on the border.
        return r.Width <= 2 * reach || r.Height <= 2 * reach || !r.Inflate(-reach).Contains(p);
    }

    private static bool InsideEllipse(RectD r, PointD p)
    {
        double rx = Math.Max(0.5, r.Width / 2), ry = Math.Max(0.5, r.Height / 2);
        double nx = (p.X - (r.X + rx)) / rx, ny = (p.Y - (r.Y + ry)) / ry;
        return nx * nx + ny * ny <= 1.05;
    }

    private static bool NearEllipse(RectD r, PointD p, double reach)
    {
        double rx = r.Width / 2, ry = r.Height / 2;
        if (rx < 1 || ry < 1)
        {
            return r.Inflate(reach).Contains(p);
        }

        double cx = r.X + rx, cy = r.Y + ry;
        double nx = (p.X - cx) / rx, ny = (p.Y - cy) / ry;
        double d = Math.Sqrt(nx * nx + ny * ny);
        // Approximate distance to the outline in pixels.
        double distance = Math.Abs(d - 1) * Math.Min(rx, ry);
        return distance <= reach;
    }
}
