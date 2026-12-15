using AnjScreen.Models;

namespace AnjScreen.Tests;

public class CoordinateMapperTests
{
    // Primary 1920×1080 at 100 %, plus a 2560×1440 monitor at 150 % to the LEFT (negative origin), top-aligned.
    private static readonly MonitorInfo Primary = new(new PixelRect(0, 0, 1920, 1080), 1.0, true);
    private static readonly MonitorInfo LeftHiDpi = new(new PixelRect(-2560, 0, 2560, 1440), 1.5, false);
    private static readonly MonitorInfo[] Layout = [Primary, LeftHiDpi];

    [Fact]
    public void VirtualBounds_spans_all_monitors_including_negative_origin()
    {
        Assert.Equal(new PixelRect(-2560, 0, 4480, 1440), CoordinateMapper.VirtualBounds(Layout));
    }

    [Theory]
    [InlineData(10, 10, true)]
    [InlineData(-1, 10, false)]
    [InlineData(-2560, 1439, false)]
    public void MonitorAt_finds_the_containing_monitor(int x, int y, bool expectPrimary)
    {
        Assert.Equal(expectPrimary ? Primary : LeftHiDpi, CoordinateMapper.MonitorAt(Layout, x, y));
    }

    [Fact]
    public void MonitorAt_falls_back_to_nearest_monitor_for_gaps()
    {
        // Below the primary (which is only 1080 tall) but inside the virtual bounds.
        Assert.Equal(Primary, CoordinateMapper.MonitorAt(Layout, 1800, 1300));
        Assert.Equal(LeftHiDpi, CoordinateMapper.MonitorAt(Layout, 100, 1300)); // 101 px from the left monitor, 221 px from the primary
    }

    [Fact]
    public void Physical_and_window_dip_round_trip_use_that_monitors_own_scale()
    {
        // 300 physical px into the 150 % monitor = 200 DIPs.
        var dip = CoordinateMapper.PhysicalToWindowDip(LeftHiDpi, -2560 + 300, 150, 1.5);
        Assert.Equal(200, dip.X, 6);
        Assert.Equal(100, dip.Y, 6);

        var back = CoordinateMapper.WindowDipToPhysical(LeftHiDpi, dip.X, dip.Y, 1.5);
        Assert.Equal((-2260, 150), back);
    }

    [Fact]
    public void Window_dip_outside_the_window_extrapolates_across_the_monitor_boundary()
    {
        // During a drag captured by the 150 % window, the cursor moves onto the primary monitor.
        // 2560 physical px wide = 1706.67 DIPs; 1806.67 DIPs is 150 physical px past its right edge.
        var p = CoordinateMapper.WindowDipToPhysical(LeftHiDpi, 2560 / 1.5 + 100, 10, 1.5);
        Assert.Equal((150, 15), p);
    }

    [Fact]
    public void Physical_rect_maps_to_dips_of_the_given_window()
    {
        var r = CoordinateMapper.PhysicalToWindowDip(LeftHiDpi, new PixelRect(-2560 + 30, 60, 300, 150), 1.5);
        Assert.Equal(new RectD(20, 40, 200, 100), r);
    }

    [Fact]
    public void Selection_crossing_the_boundary_splits_into_two_intersections()
    {
        var selection = new PixelRect(-100, 50, 200, 100); // 100 px on each monitor
        Assert.Equal(new PixelRect(-100, 50, 100, 100), selection.Intersect(LeftHiDpi.Bounds));
        Assert.Equal(new PixelRect(0, 50, 100, 100), selection.Intersect(Primary.Bounds));
    }

    [Fact]
    public void PhysicalToImage_is_relative_to_the_selection()
    {
        var p = CoordinateMapper.PhysicalToImage(new PixelRect(-100, 50, 200, 100), -90, 60);
        Assert.Equal(new PointD(10, 10), p);
    }

    [Theory]
    [InlineData(10, 10, 5, 5, 5, 5, 5, 5)]
    [InlineData(5, 5, 10, 10, 5, 5, 5, 5)]
    [InlineData(-10, 20, 30, -5, -10, -5, 40, 25)]
    public void FromCorners_normalizes_any_drag_direction(int x1, int y1, int x2, int y2, int x, int y, int w, int h)
    {
        Assert.Equal(new PixelRect(x, y, w, h), PixelRect.FromCorners(x1, y1, x2, y2));
    }

    [Fact]
    public void MoveInside_keeps_size_and_clamps_position()
    {
        var bounds = new PixelRect(-2560, 0, 4480, 1440);
        Assert.Equal(new PixelRect(1720, 1340, 200, 100), new PixelRect(1900, 1400, 200, 100).MoveInside(bounds));
        Assert.Equal(new PixelRect(-2560, 0, 200, 100), new PixelRect(-3000, -50, 200, 100).MoveInside(bounds));
    }
}
