using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AnjScreen.Models;

namespace AnjScreen.Rendering;

/// <summary>The unannotated original and where it sits in document coordinates (moved when cropped).</summary>
public sealed record BackgroundSource(BitmapSource Image, Rect Placement)
{
    public static BackgroundSource For(BitmapSource image, CaptureDocument document) =>
        new(image, AnnotationRenderer.BackgroundPlacement(image, document));
}

/// <summary>
/// Draws one annotation in document (image-pixel) coordinates. The on-screen canvas and the exporter
/// both call this, so copies and saved files match what the user sees.
/// </summary>
public static class AnnotationRenderer
{
    private static readonly Typeface TextTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    public const double TextPadding = 4;

    /// <summary>Where the whole original image is drawn: shifted by the crop, at its own pixel size.</summary>
    public static Rect BackgroundPlacement(BitmapSource image, CaptureDocument document) =>
        new(-document.CropX, -document.CropY, image.PixelWidth, image.PixelHeight);

    /// <param name="background">Needed by redactions (they show the original's pixels); without it they draw a grey box.</param>
    public static void Draw(DrawingContext dc, Annotation annotation, double pixelsPerDip = 1.0, BackgroundSource? background = null)
    {
        var style = annotation.Style;
        bool pushedOpacity = style.Opacity < 1.0;
        if (pushedOpacity)
        {
            dc.PushOpacity(Math.Clamp(style.Opacity, 0, 1));
        }

        switch (annotation)
        {
            case RectangleAnnotation r:
                dc.DrawRectangle(null, CreatePen(style, PenLineJoin.Miter), ToRect(r.Bounds));
                break;
            case EllipseAnnotation e:
                var b = e.Bounds;
                dc.DrawEllipse(null, CreatePen(style), new Point(b.X + b.Width / 2, b.Y + b.Height / 2), b.Width / 2, b.Height / 2);
                break;
            case ArrowAnnotation a:
                DrawArrow(dc, a, style);
                break;
            case LineAnnotation l:
                dc.DrawLine(CreatePen(style), ToPoint(l.Start), ToPoint(l.End));
                break;
            case StrokeAnnotation s:
                DrawStroke(dc, s, style);
                break;
            case TextAnnotation t:
                DrawText(dc, t, style, pixelsPerDip);
                break;
            case RedactAnnotation x:
                DrawRedaction(dc, x, style, background);
                break;
            case StepAnnotation n:
                DrawStep(dc, n, style, pixelsPerDip);
                break;
        }

        if (pushedOpacity)
        {
            dc.Pop();
        }
    }

    /// <summary>Layout of a text annotation's text, used for drawing and for sizing the text box.</summary>
    public static FormattedText CreateFormattedText(TextAnnotation t, double pixelsPerDip = 1.0)
    {
        var ft = new FormattedText(
            string.IsNullOrEmpty(t.Text) ? " " : t.Text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            TextTypeface,
            Math.Max(1, t.Style.FontSize),
            CreateBrush(t.Style.Color),
            pixelsPerDip);
        return ft;
    }

    /// <summary>
    /// Sizes a text box to its text: with <see cref="TextAnnotation.AutoSize"/> the width follows the longest
    /// line; otherwise the width stays and lines wrap. The height always fits the lines. The top-left corner stays.
    /// </summary>
    public static void FitText(TextAnnotation t)
    {
        var ft = CreateFormattedText(t);
        double minWidth = Math.Max(1, t.Style.FontSize) + 2 * TextPadding;
        double width;
        if (t.AutoSize)
        {
            // +1: rounding must never make the drawn text wrap.
            width = ft.WidthIncludingTrailingWhitespace + 2 * TextPadding + 1;
        }
        else
        {
            width = t.Bounds.Width;
            ft.MaxTextWidth = Math.Max(1, width - 2 * TextPadding);
        }

        width = Math.Ceiling(Math.Max(minWidth, width));
        double height = Math.Ceiling(ft.Height + 2 * TextPadding);
        t.Bounds = new RectD(t.Bounds.X, t.Bounds.Y, width, height);
    }

    public static Brush CreateBrush(RgbColor color)
    {
        var brush = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }

    public static Pen CreatePen(AnnotationStyle style, PenLineJoin join = PenLineJoin.Round)
    {
        var pen = new Pen(CreateBrush(style.Color), Math.Max(0.5, style.Thickness))
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = join,
        };
        pen.Freeze();
        return pen;
    }

    /// <summary>Arrow head length for a given stroke thickness.</summary>
    public static double ArrowHeadLength(double thickness) => Math.Max(12, thickness * 4);

    private static void DrawArrow(DrawingContext dc, SegmentAnnotation a, AnnotationStyle style)
    {
        var start = ToPoint(a.Start);
        var end = ToPoint(a.End);
        Vector v = end - start;
        double length = v.Length;
        if (length < 0.5)
        {
            return;
        }

        v /= length;
        double head = Math.Min(ArrowHeadLength(style.Thickness), length);
        double halfWidth = head * 0.45;
        var normal = new Vector(-v.Y, v.X);
        Point baseCenter = end - v * head;

        // Shaft stops inside the head so the round cap does not poke out of the tip.
        dc.DrawLine(CreatePen(style), start, baseCenter + v * (head * 0.3));

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(end, isFilled: true, isClosed: true);
            ctx.LineTo(baseCenter + normal * halfWidth, isStroked: true, isSmoothJoin: true);
            ctx.LineTo(baseCenter - normal * halfWidth, isStroked: true, isSmoothJoin: true);
        }

        geometry.Freeze();
        var brush = CreateBrush(style.Color);
        var outline = new Pen(brush, 1) { LineJoin = PenLineJoin.Round };
        outline.Freeze();
        dc.DrawGeometry(brush, outline, geometry);
    }

    private static void DrawStroke(DrawingContext dc, StrokeAnnotation s, AnnotationStyle style)
    {
        if (s.Points.Count == 0)
        {
            return;
        }

        var pen = CreatePen(style);
        if (s.Points.Count == 1)
        {
            double r = style.Thickness / 2;
            dc.DrawEllipse(pen.Brush, null, ToPoint(s.Points[0]), r, r);
            return;
        }

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(ToPoint(s.Points[0]), isFilled: false, isClosed: false);
            ctx.PolyLineTo(s.Points.Skip(1).Select(ToPoint).ToList(), isStroked: true, isSmoothJoin: true);
        }

        geometry.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }

    private static void DrawText(DrawingContext dc, TextAnnotation t, AnnotationStyle style, double pixelsPerDip)
    {
        if (t.HasBackground)
        {
            var plateColor = Luminance(style.Color) > 0.6 ? Color.FromArgb(170, 0, 0, 0) : Color.FromArgb(200, 255, 255, 255);
            var plate = new SolidColorBrush(plateColor);
            plate.Freeze();
            dc.DrawRoundedRectangle(plate, null, ToRect(t.Bounds), 4, 4);
        }

        if (string.IsNullOrEmpty(t.Text))
        {
            return;
        }

        var ft = CreateFormattedText(t, pixelsPerDip);
        ft.MaxTextWidth = Math.Max(1, t.Bounds.Width - 2 * TextPadding);
        ft.MaxTextHeight = Math.Max(1, t.Bounds.Height - 2 * TextPadding + 1000); // never clip lines while typing
        dc.DrawText(ft, new Point(t.Bounds.X + TextPadding, t.Bounds.Y + TextPadding));
    }

    private static void DrawRedaction(DrawingContext dc, RedactAnnotation x, AnnotationStyle style, BackgroundSource? background)
    {
        var rect = ToRect(x.Bounds);
        if (rect.Width < 0.5 || rect.Height < 0.5)
        {
            return;
        }

        if (background is null)
        {
            dc.DrawRectangle(Brushes.Gray, null, rect);
            return;
        }

        var effect = PixelEffects.Get(background.Image, x.Mode, RedactAnnotation.EffectSize(style.Thickness));
        dc.PushClip(new RectangleGeometry(rect));
        dc.DrawImage(effect, background.Placement);
        dc.Pop();
    }

    private static void DrawStep(DrawingContext dc, StepAnnotation n, AnnotationStyle style, double pixelsPerDip)
    {
        var b = n.Bounds;
        double diameter = Math.Min(b.Width, b.Height);
        if (diameter < 1)
        {
            return;
        }

        var center = new Point(b.X + b.Width / 2, b.Y + b.Height / 2);
        var outline = new Pen(CreateBrush(Luminance(style.Color) > 0.6 ? new RgbColor(0, 0, 0) : new RgbColor(255, 255, 255)), Math.Max(1, diameter / 16));
        outline.Freeze();
        dc.DrawEllipse(CreateBrush(style.Color), outline, center, diameter / 2, diameter / 2);

        var textColor = Luminance(style.Color) > 0.6 ? new RgbColor(0, 0, 0) : new RgbColor(255, 255, 255);
        var ft = new FormattedText(
            n.Number.ToString(CultureInfo.CurrentCulture),
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            TextTypeface,
            diameter * (n.Number >= 100 ? 0.4 : n.Number >= 10 ? 0.5 : 0.58),
            CreateBrush(textColor),
            pixelsPerDip);
        dc.DrawText(ft, new Point(center.X - ft.Width / 2, center.Y - ft.Height / 2));
    }

    private static double Luminance(RgbColor c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;

    public static Point ToPoint(PointD p) => new(p.X, p.Y);

    public static Rect ToRect(RectD r) => new(r.X, r.Y, r.Width, r.Height);
}
