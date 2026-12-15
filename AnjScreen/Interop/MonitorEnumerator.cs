using System.Runtime.InteropServices;
using AnjScreen.Models;

namespace AnjScreen.Interop;

/// <summary>Lists displays with their physical bounds and their own (per-monitor) DPI.</summary>
internal static class MonitorEnumerator
{
    public static unsafe IReadOnlyList<MonitorInfo> GetMonitors()
    {
        var result = new List<MonitorInfo>();
        var handle = GCHandle.Alloc(result);
        try
        {
            NativeMethods.EnumDisplayMonitors(0, 0, &OnMonitor, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }

        if (result.Count == 0)
        {
            // Should not happen; fall back to the virtual screen at 100 %.
            result.Add(new MonitorInfo(VirtualScreen(), 1.0, true));
        }

        return result;
    }

    public static unsafe PixelRect? GetWindowWorkArea(nint hwnd)
    {
        var monitor = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
        var info = new NativeMethods.MONITORINFO { cbSize = (uint)sizeof(NativeMethods.MONITORINFO) };
        if (!NativeMethods.GetMonitorInfo(monitor, ref info))
        {
            return null;
        }

        var r = info.rcWork;
        return new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    public static PixelRect VirtualScreen() => new(
        NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN),
        NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN),
        NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN),
        NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN));

    public static (int X, int Y) GetCursorPosition() =>
        NativeMethods.GetCursorPos(out var p) ? (p.X, p.Y) : (0, 0);

    public static void SetCursorPosition(int x, int y) => NativeMethods.SetCursorPos(x, y);

    [UnmanagedCallersOnly]
    private static unsafe int OnMonitor(nint hMonitor, nint hdc, NativeMethods.RECT* rect, nint data)
    {
        var list = (List<MonitorInfo>)GCHandle.FromIntPtr(data).Target!;
        var info = new NativeMethods.MONITORINFO { cbSize = (uint)sizeof(NativeMethods.MONITORINFO) };
        if (NativeMethods.GetMonitorInfo(hMonitor, ref info))
        {
            double scale = 1.0;
            if (NativeMethods.GetDpiForMonitor(hMonitor, NativeMethods.MDT_EFFECTIVE_DPI, out uint dpiX, out _) == 0 && dpiX > 0)
            {
                scale = dpiX / 96.0;
            }

            var r = info.rcMonitor;
            list.Add(new MonitorInfo(
                new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top),
                scale,
                (info.dwFlags & NativeMethods.MONITORINFOF_PRIMARY) != 0));
        }

        return 1; // continue enumeration
    }
}
