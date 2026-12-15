using AnjScreen.Interop;
using AnjScreen.Models;
using AnjScreen.ViewModels;
using AnjScreen.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AnjScreen.Services;

public interface ICaptureCoordinator
{
    /// <summary>True while the region overlay is on screen.</summary>
    bool IsOverlayOpen { get; }

    /// <summary>Freezes the desktop and shows the region overlay. Ignored while an overlay is already open.</summary>
    void StartRegionCapture();

    /// <summary>Archives and copies the monitor under the cursor, without an overlay.</summary>
    Task CaptureFullScreenAsync();

    /// <summary>Closes an open overlay (saving completed edits).</summary>
    Task CloseOverlayAsync();
}

public sealed class CaptureCoordinator(
    IServiceProvider services,
    IScreenCaptureService screen,
    ICaptureArchive archive,
    IExportService export,
    ITrayService tray,
    ILogger<CaptureCoordinator> logger) : ICaptureCoordinator
{
    private CaptureOverlayViewModel? _active;
    private readonly List<CaptureOverlayView> _windows = [];

    public bool IsOverlayOpen => _active is not null;

    public void StartRegionCapture()
    {
        if (_active is not null)
        {
            _windows.FirstOrDefault()?.Activate();
            return;
        }

        ScreenSnapshot snapshot;
        try
        {
            // Freeze first: nothing of ours is on screen yet.
            snapshot = screen.CaptureDesktop();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or OutOfMemoryException)
        {
            logger.LogError(ex, "Screen capture failed.");
            tray.ShowNotification("Capture failed", ex.Message, isError: true);
            return;
        }

        logger.LogInformation("Region capture: desktop {Bounds}, monitors {Monitors}.", snapshot.Bounds,
            string.Join("; ", snapshot.Monitors.Select(m => $"{m.Bounds} @{m.DpiScale:P0}")));
        var vm = ActivatorUtilities.CreateInstance<CaptureOverlayViewModel>(services, snapshot);
        _active = vm;
        vm.CloseRequested += (_, _) => CloseWindows();

        var (cx, cy) = screen.GetCursorPosition();
        var cursorMonitor = CoordinateMapper.MonitorAt(snapshot.Monitors, cx, cy);
        CaptureOverlayView? focus = null;
        foreach (var monitor in snapshot.Monitors)
        {
            var view = new CaptureOverlayView(vm, monitor);
            _windows.Add(view);
            view.Show();
            if (monitor == cursorMonitor)
            {
                focus = view;
            }
        }

        if (focus is not null)
        {
            focus.Activate();
            NativeMethods.SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(focus).Handle);
            focus.Focus();
        }
    }

    public async Task CaptureFullScreenAsync()
    {
        if (_active is not null)
        {
            return;
        }

        try
        {
            var snapshot = screen.CaptureDesktop();
            var (cx, cy) = screen.GetCursorPosition();
            var monitor = CoordinateMapper.MonitorAt(snapshot.Monitors, cx, cy);
            var session = archive.CreateSession(snapshot.Crop(monitor.Bounds), DateTimeOffset.Now);
            bool saved = await archive.CreateEntryAsync(session);
            string? copyError = await export.CopyAsync(session);
            if (!saved)
            {
                tray.ShowNotification("Screenshot not saved", session.SaveError ?? "Unknown error", isError: true);
            }
            else
            {
                tray.ShowNotification("Screenshot saved", copyError ?? $"{session.Document.Id}.png — copied to the clipboard");
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or OutOfMemoryException)
        {
            logger.LogError(ex, "Full-screen capture failed.");
            tray.ShowNotification("Capture failed", ex.Message, isError: true);
        }
    }

    public async Task CloseOverlayAsync()
    {
        if (_active is { } vm)
        {
            await vm.CloseCommand.ExecuteAsync(null);
        }
    }

    private void CloseWindows()
    {
        foreach (var window in _windows)
        {
            window.Close();
        }

        _windows.Clear();
        _active = null;
    }
}
