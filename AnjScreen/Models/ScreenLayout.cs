namespace AnjScreen.Models;

/// <summary>A display as Windows reports it to a per-monitor-V2 aware process.</summary>
/// <param name="Bounds">Monitor rectangle in physical virtual-screen pixels (may have a negative origin).</param>
/// <param name="DpiScale">Scale factor, e.g. 1.0 for 100 %, 1.5 for 150 %.</param>
public sealed record MonitorInfo(PixelRect Bounds, double DpiScale, bool IsPrimary);

/// <summary>
/// Converts between the three coordinate spaces the app uses. Keeping them apart avoids the classic
/// "primary monitor's scale applied to the whole desktop" bug.
/// <list type="bullet">
/// <item><b>Physical</b>: signed virtual-screen pixels (Win32, capture, selection).</item>
/// <item><b>Window DIP</b>: WPF device-independent units inside one overlay window, which covers one monitor.</item>
/// <item><b>Image</b>: pixels relative to the cropped capture's top-left corner (document space).</item>
/// </list>
/// </summary>
public static class CoordinateMapper
{
    public static PixelRect VirtualBounds(IReadOnlyList<MonitorInfo> monitors)
    {
        if (monitors.Count == 0)
        {
            return default;
        }

        int left = monitors.Min(m => m.Bounds.X), top = monitors.Min(m => m.Bounds.Y);
        int right = monitors.Max(m => m.Bounds.Right), bottom = monitors.Max(m => m.Bounds.Bottom);
        return new PixelRect(left, top, right - left, bottom - top);
    }

    /// <summary>The monitor that contains the physical point, or the nearest one.</summary>
    public static MonitorInfo MonitorAt(IReadOnlyList<MonitorInfo> monitors, int x, int y)
    {
        foreach (var m in monitors)
        {
            if (m.Bounds.Contains(x, y))
            {
                return m;
            }
        }

        return monitors.MinBy(m => DistanceSquared(m.Bounds, x, y))
            ?? throw new InvalidOperationException("No monitors.");
    }

    /// <summary>Physical point → DIP inside the overlay window that covers <paramref name="monitor"/>.</summary>
    public static PointD PhysicalToWindowDip(MonitorInfo monitor, double physicalX, double physicalY, double windowScale) =>
        new((physicalX - monitor.Bounds.X) / windowScale, (physicalY - monitor.Bounds.Y) / windowScale);

    /// <summary>
    /// DIP inside the overlay window that covers <paramref name="monitor"/> → physical point.
    /// Works for positions outside the window too (mouse capture during a cross-monitor drag),
    /// because the mapping is linear in that window's own coordinate system.
    /// </summary>
    public static (int X, int Y) WindowDipToPhysical(MonitorInfo monitor, double dipX, double dipY, double windowScale) =>
        ((int)Math.Round(monitor.Bounds.X + dipX * windowScale), (int)Math.Round(monitor.Bounds.Y + dipY * windowScale));

    /// <summary>Physical rectangle → DIP rectangle inside the overlay window for <paramref name="monitor"/>.</summary>
    public static RectD PhysicalToWindowDip(MonitorInfo monitor, PixelRect rect, double windowScale)
    {
        var topLeft = PhysicalToWindowDip(monitor, rect.X, rect.Y, windowScale);
        return new RectD(topLeft.X, topLeft.Y, rect.Width / windowScale, rect.Height / windowScale);
    }

    /// <summary>Physical point → image (document) pixel, relative to the capture selection.</summary>
    public static PointD PhysicalToImage(PixelRect selection, double physicalX, double physicalY) =>
        new(physicalX - selection.X, physicalY - selection.Y);

    private static long DistanceSquared(PixelRect r, int x, int y)
    {
        long dx = x < r.X ? r.X - x : x >= r.Right ? x - (r.Right - 1) : 0;
        long dy = y < r.Y ? r.Y - y : y >= r.Bottom ? y - (r.Bottom - 1) : 0;
        return dx * dx + dy * dy;
    }
}
