using System.Text.Json.Serialization;

namespace AnjScreen.Models;

/// <summary>A point in document (source-image) pixels.</summary>
public readonly record struct PointD(double X, double Y)
{
    public PointD Offset(double dx, double dy) => new(X + dx, Y + dy);

    public static double Distance(PointD a, PointD b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}

/// <summary>A rectangle in document (source-image) pixels. Width and height are never negative.</summary>
public readonly record struct RectD
{
    public RectD(double x, double y, double width, double height)
    {
        X = width < 0 ? x + width : x;
        Y = height < 0 ? y + height : y;
        Width = Math.Abs(width);
        Height = Math.Abs(height);
    }

    public double X { get; init; }
    public double Y { get; init; }
    public double Width { get; init; }
    public double Height { get; init; }

    [JsonIgnore]
    public double Right => X + Width;

    [JsonIgnore]
    public double Bottom => Y + Height;

    public static RectD FromPoints(PointD a, PointD b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));

    public RectD Offset(double dx, double dy) => new(X + dx, Y + dy, Width, Height);

    public RectD Inflate(double amount) => new(X - amount, Y - amount, Width + 2 * amount, Height + 2 * amount);

    public bool Contains(PointD p) => p.X >= X && p.X <= Right && p.Y >= Y && p.Y <= Bottom;
}

/// <summary>
/// An integer rectangle in physical pixels. Used for the virtual desktop (origin may be negative),
/// for monitors, and for the capture selection.
/// </summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    [JsonIgnore]
    public int Right => X + Width;

    [JsonIgnore]
    public int Bottom => Y + Height;

    [JsonIgnore]
    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>Builds the rectangle spanned by two corner points, in any drag direction (end-exclusive).</summary>
    public static PixelRect FromCorners(int x1, int y1, int x2, int y2) =>
        new(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1));

    public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;

    public PixelRect Intersect(PixelRect other)
    {
        int left = Math.Max(X, other.X), top = Math.Max(Y, other.Y);
        int right = Math.Min(Right, other.Right), bottom = Math.Min(Bottom, other.Bottom);
        return right > left && bottom > top ? new PixelRect(left, top, right - left, bottom - top) : default;
    }

    public bool IntersectsWith(PixelRect other) => !Intersect(other).IsEmpty;

    public PixelRect Offset(int dx, int dy) => this with { X = X + dx, Y = Y + dy };

    /// <summary>Moves the rectangle (keeping its size) so it lies inside <paramref name="bounds"/>.</summary>
    public PixelRect MoveInside(PixelRect bounds)
    {
        int w = Math.Min(Width, bounds.Width), h = Math.Min(Height, bounds.Height);
        int x = Math.Clamp(X, bounds.X, bounds.Right - w);
        int y = Math.Clamp(Y, bounds.Y, bounds.Bottom - h);
        return new PixelRect(x, y, w, h);
    }

    public override string ToString() => $"{X},{Y} {Width}×{Height}";
}
