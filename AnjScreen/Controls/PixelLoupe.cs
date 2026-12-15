using System.Globalization;
using System.Windows;
using System.Windows.Media;
using AnjScreen.Models;
using AnjScreen.Services;

namespace AnjScreen.Controls;

/// <summary>
/// Magnifier for a frozen <see cref="ScreenSnapshot"/>: an 11 × 11 grid of source pixels drawn with
/// nearest-neighbor squares, a center-pixel marker, and a footer with a live swatch and the HEX value. Pure view code; all sizes and brushes come from resources.
/// </summary>
public sealed class PixelLoupe : FrameworkElement
{
    public const int Radius = 5;
    private const int Cells = (Radius * 2) + 1;

    private ScreenSnapshot? _snapshot;
    private int _x;
    private int _y;

    private double CellSize => (double)FindResource("LoupeCellSize");

    private double FooterHeight => (double)FindResource("LoupeFooterHeight");

    /// <summary>The sampled center pixel (physical virtual-screen coordinates).</summary>
    public RgbColor CenterColor => _snapshot?.GetPixel(_x, _y) ?? RgbColor.Black;

    /// <summary>Shows the pixels around physical point (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public void Show(ScreenSnapshot snapshot, int x, int y)
    {
        if (ReferenceEquals(snapshot, _snapshot) && x == _x && y == _y)
        {
            return;
        }

        _snapshot = snapshot;
        _x = x;
        _y = y;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => new(Cells * CellSize, (Cells * CellSize) + FooterHeight);

    protected override void OnRender(DrawingContext dc)
    {
        if (_snapshot is null)
        {
            return;
        }

        double cell = CellSize;
        double grid = Cells * cell;
        var border = (Brush)FindResource("LoupeBorderBrush");
        var gridBrush = (Brush)FindResource("LoupeGridBrush");

        // Pixels. Points outside the desktop read as black (GetPixel clamps; mark them explicitly instead).
        var bounds = _snapshot.Bounds;
        for (int row = 0; row < Cells; row++)
        {
            for (int col = 0; col < Cells; col++)
            {
                int px = _x + col - Radius, py = _y + row - Radius;
                var color = bounds.Contains(px, py) ? _snapshot.GetPixel(px, py) : RgbColor.Black;
                var brush = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B));
                brush.Freeze();
                dc.DrawRectangle(brush, null, new Rect(col * cell, row * cell, cell, cell));
            }
        }

        // Grid lines.
        var gridPen = new Pen(gridBrush, 1);
        gridPen.Freeze();
        for (int i = 1; i < Cells; i++)
        {
            double o = (i * cell) + 0.5;
            dc.DrawLine(gridPen, new Point(o, 0), new Point(o, grid));
            dc.DrawLine(gridPen, new Point(0, o), new Point(grid, o));
        }

        // Center marker: black and white outline, visible on any color.
        var center = new Rect(Radius * cell, Radius * cell, cell, cell);
        dc.DrawRectangle(null, new Pen((Brush)FindResource("LoupeCenterOuterBrush"), 3), center);
        dc.DrawRectangle(null, new Pen((Brush)FindResource("LoupeCenterInnerBrush"), 1), center);

        // Footer: swatch + HEX.
        var footer = new Rect(0, grid, grid, FooterHeight);
        dc.DrawRectangle((Brush)FindResource("PanelBackgroundBrush"), null, footer);
        var sample = CenterColor;
        double swatch = FooterHeight - 8;
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(sample.R, sample.G, sample.B)), new Pen(border, 1),
            new Rect(4, grid + 4, swatch, swatch));
        var text = new FormattedText(
            sample.ToHex(),
            CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Consolas"),
            (double)FindResource("LoupeFontSize"), (Brush)FindResource("PanelForegroundBrush"),
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text, new Point(swatch + 10, grid + ((FooterHeight - text.Height) / 2)));

        dc.DrawRectangle(null, new Pen(border, 1), new Rect(0.5, 0.5, grid - 1, grid + FooterHeight - 1));
    }

    /// <summary>Top-left position (window DIPs) that keeps the loupe next to the cursor and inside the window.</summary>
    public Point PlaceNear(Point cursor, Size window)
    {
        double offset = (double)FindResource("LoupeOffset");
        var size = MeasureOverride(Size.Empty);
        double x = cursor.X + offset, y = cursor.Y + offset;
        if (x + size.Width > window.Width)
        {
            x = cursor.X - offset - size.Width;
        }

        if (y + size.Height > window.Height)
        {
            y = cursor.Y - offset - size.Height;
        }

        return new Point(Math.Max(0, x), Math.Max(0, y));
    }
}
