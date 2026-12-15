using System.Windows;
using System.Windows.Interop;
using AnjScreen.Interop;
using AnjScreen.Models;

namespace AnjScreen.Views;

/// <summary>Puts a borderless overlay window exactly over one monitor, in physical pixels, above other windows.</summary>
internal static class OverlayPlacement
{
    private static readonly nint HwndTopmost = new(-1);

    /// <summary>Call once from the constructor: parks the window off-screen until it can be placed natively.</summary>
    public static void Attach(Window window, MonitorInfo monitor, Action? afterPlacement = null)
    {
        window.Left = -32000;
        window.Top = -32000;
        window.Width = 1;
        window.Height = 1;
        window.SourceInitialized += (_, _) => Place(window, monitor);
        window.Loaded += (_, _) =>
        {
            Place(window, monitor);
            afterPlacement?.Invoke();
        };
        window.DpiChanged += (_, _) =>
            // WPF resizes the window by the DPI ratio; put it back over the monitor afterwards.
            window.Dispatcher.BeginInvoke(() =>
            {
                Place(window, monitor);
                afterPlacement?.Invoke();
            }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    public static void Place(Window window, MonitorInfo monitor)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == 0)
        {
            return;
        }

        var b = monitor.Bounds;
        NativeMethods.SetWindowPos(hwnd, HwndTopmost, b.X, b.Y, b.Width, b.Height, NativeMethods.SWP_NOACTIVATE);
    }

    /// <summary>Brings the window to the foreground so it receives keyboard input.</summary>
    public static void Focus(Window window)
    {
        window.Activate();
        NativeMethods.SetForegroundWindow(new WindowInteropHelper(window).Handle);
        window.Focus();
    }
}
