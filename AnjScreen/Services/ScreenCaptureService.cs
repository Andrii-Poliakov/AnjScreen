using System.ComponentModel;
using AnjScreen.Interop;
using AnjScreen.Models;

namespace AnjScreen.Services;

public interface IScreenCaptureService
{
    /// <summary>Copies the whole virtual desktop (all monitors) into memory.</summary>
    ScreenSnapshot CaptureDesktop();

    IReadOnlyList<MonitorInfo> GetMonitors();

    /// <summary>The cursor position in physical virtual-screen pixels.</summary>
    (int X, int Y) GetCursorPosition();

    /// <summary>Moves the cursor, in physical virtual-screen pixels (used for 1 px arrow-key nudges).</summary>
    void SetCursorPosition(int x, int y);
}

/// <summary>GDI desktop copy. Fine for still SDR content; HDR displays may look washed out (documented limitation).</summary>
public sealed class ScreenCaptureService : IScreenCaptureService
{
    public IReadOnlyList<MonitorInfo> GetMonitors() => MonitorEnumerator.GetMonitors();

    public (int X, int Y) GetCursorPosition() => MonitorEnumerator.GetCursorPosition();

    public void SetCursorPosition(int x, int y) => MonitorEnumerator.SetCursorPosition(x, y);

    public unsafe ScreenSnapshot CaptureDesktop()
    {
        var monitors = MonitorEnumerator.GetMonitors();
        var bounds = MonitorEnumerator.VirtualScreen();
        if (bounds.IsEmpty)
        {
            bounds = CoordinateMapper.VirtualBounds(monitors);
        }

        nint screenDc = NativeMethods.GetDC(0);
        nint memDc = 0, bitmap = 0;
        try
        {
            memDc = NativeMethods.CreateCompatibleDC(screenDc);
            bitmap = NativeMethods.CreateCompatibleBitmap(screenDc, bounds.Width, bounds.Height);
            if (memDc == 0 || bitmap == 0)
            {
                throw new Win32Exception("Could not allocate a bitmap for the screen capture.");
            }

            nint old = NativeMethods.SelectObject(memDc, bitmap);
            bool ok = NativeMethods.BitBlt(memDc, 0, 0, bounds.Width, bounds.Height, screenDc, bounds.X, bounds.Y,
                NativeMethods.SRCCOPY | NativeMethods.CAPTUREBLT);
            NativeMethods.SelectObject(memDc, old); // GetDIBits requires the bitmap not to be selected.
            if (!ok)
            {
                throw new Win32Exception();
            }

            var pixels = new byte[bounds.Width * bounds.Height * 4];
            var header = new NativeMethods.BITMAPINFOHEADER
            {
                biSize = (uint)sizeof(NativeMethods.BITMAPINFOHEADER),
                biWidth = bounds.Width,
                biHeight = -bounds.Height, // negative = top-down rows
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0, // BI_RGB
            };

            fixed (byte* p = pixels)
            {
                if (NativeMethods.GetDIBits(memDc, bitmap, 0, (uint)bounds.Height, p, &header, 0) == 0)
                {
                    throw new Win32Exception("GetDIBits failed.");
                }
            }

            return new ScreenSnapshot(bounds, pixels, monitors);
        }
        finally
        {
            if (bitmap != 0) NativeMethods.DeleteObject(bitmap);
            if (memDc != 0) NativeMethods.DeleteDC(memDc);
            NativeMethods.ReleaseDC(0, screenDc);
        }
    }
}
