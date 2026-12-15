using System.Windows;
using System.Windows.Interop;
using AnjScreen.Interop;
using AnjScreen.Models;
using AnjScreen.ViewModels;
using AnjScreen.Views;
using Microsoft.Extensions.Logging;

namespace AnjScreen.Services;

public interface IColorPickerService
{
    /// <summary>True while the picker overlay is on screen.</summary>
    bool IsPicking { get; }

    /// <summary>Freezes the desktop and lets the user click a pixel; then shows the color window. Creates no capture.</summary>
    void StartPick();

    /// <summary>Modal color dialog (same editor as the picker window). Returns null when cancelled.</summary>
    RgbColor? ChooseColor(RgbColor initial);
}

public sealed class ColorPickerService(
    IScreenCaptureService screen,
    ISettingsService settings,
    IClipboardService clipboard,
    IColorLibrary library,
    ITrayService tray,
    ILogger<ColorPickerService> logger) : IColorPickerService
{
    private readonly List<ColorPickerOverlayView> _overlays = [];
    private ColorView? _window;

    public bool IsPicking => _overlays.Count > 0;

    public void StartPick()
    {
        if (IsPicking)
        {
            return;
        }

        _ = PickAndShowResultAsync();
    }

    private async Task<RgbColor?> SampleScreenAsync()
    {
        ScreenSnapshot snapshot;
        try
        {
            snapshot = screen.CaptureDesktop();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or OutOfMemoryException)
        {
            logger.LogError(ex, "Screen capture for the color picker failed.");
            tray.ShowNotification("Color picker failed", ex.Message, isError: true);
            return null;
        }

        var vm = new ColorPickerOverlayViewModel(snapshot, screen);
        var result = new TaskCompletionSource<RgbColor?>(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.Finished += (_, color) => result.TrySetResult(color);

        var (cx, cy) = screen.GetCursorPosition();
        var cursorMonitor = CoordinateMapper.MonitorAt(snapshot.Monitors, cx, cy);
        ColorPickerOverlayView? focus = null;
        try
        {
            foreach (var monitor in snapshot.Monitors)
            {
                var view = new ColorPickerOverlayView(vm, monitor);
                view.Closed += (_, _) => result.TrySetResult(null);
                _overlays.Add(view);
                view.Show();
                if (monitor == cursorMonitor)
                {
                    focus = view;
                }
            }

            if (focus is not null)
            {
                OverlayPlacement.Focus(focus);
            }

            return await result.Task;
        }
        finally
        {
            foreach (var overlay in _overlays)
            {
                if (overlay.IsVisible)
                {
                    overlay.Close();
                }
            }

            _overlays.Clear();
        }
    }

    public RgbColor? ChooseColor(RgbColor initial)
    {
        var vm = new ColorViewModel(initial, ColorWindowMode.Dialog, clipboard, settings, library, ChooseOpaque, PickShadeColorAsync);
        var dialog = new ColorView(vm) { Title = "Choose color — AnjScreen" };
        var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
        if (owner is not null && owner != dialog)
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }

        if (dialog.ShowDialog() != true || vm.Editor.HasInvalidInput)
        {
            return null;
        }

        library.AddToHistory(vm.Editor.Color);
        return vm.Editor.Color.Rgb;
    }

    /// <summary>The color dialog for a color picked inside the color window (the shades target).</summary>
    private ArgbColor? ChooseOpaque(ArgbColor initial) => ChooseColor(initial.Rgb) is { } chosen ? ArgbColor.FromRgb(chosen) : null;

    private Task<RgbColor?> PickShadeColorAsync()
    {
        if (IsPicking || Application.Current.Windows.OfType<ColorView>().FirstOrDefault(w => w.IsActive) is not { } source)
        {
            return Task.FromResult<RgbColor?>(null);
        }

        return SampleBehindWindowAsync(source);
    }

    private async Task<RgbColor?> SampleBehindWindowAsync(ColorView source)
    {
        // Cloak before hiding: the shell can still be drawing the frame and shadow after WPF Hide returns.
        var interop = new WindowInteropHelper(source);
        var hwnd = interop.Handle;
        int result = NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAK, 1, sizeof(int));
        if (result < 0)
        {
            logger.LogWarning("Could not hide the color picker for sampling (HRESULT {Result:X8}).", result);
            tray.ShowNotification("Color picker failed", "Could not hide the color window.", isError: true);
            return null;
        }

        try
        {
            if (!source.ViewModel.IsDialog)
            {
                source.Hide(); // Hide the taskbar entry too. A modal window must stay in ShowDialog.
            }

            result = NativeMethods.DwmFlush();
            if (result < 0)
            {
                logger.LogWarning("Desktop composition failed before color sampling (HRESULT {Result:X8}).", result);
                tray.ShowNotification("Color picker failed", "Could not refresh the desktop.", isError: true);
                return null;
            }

            return await SampleScreenAsync();
        }
        finally
        {
            if (interop.Handle == hwnd)
            {
                NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAK, 0, sizeof(int));
                if (!source.IsVisible)
                {
                    source.Show();
                }

                OverlayPlacement.Focus(source);
            }
        }
    }

    private async Task PickAndShowResultAsync()
    {
        var color = _window is { } previous ? await SampleBehindWindowAsync(previous) : await SampleScreenAsync();
        if (color is not { } picked)
        {
            logger.LogInformation("Color pick cancelled.");
            return;
        }

        logger.LogInformation("Color picked: {Color}.", picked);
        library.AddToHistory(picked);
        if (_window is null)
        {
            var vm = new ColorViewModel(picked, ColorWindowMode.Picker, clipboard, settings, library, ChooseOpaque, PickShadeColorAsync);
            vm.PickAgainRequested += (_, _) => StartPick();
            _window = new ColorView(vm);
            _window.Closed += (_, _) => _window = null;
            _window.Show();
            OverlayPlacement.Focus(_window);
        }
        else
        {
            _window.ViewModel.ShowPicked(picked);
        }

        var current = settings.Current;
        if (current.AutoCopyPickedColor)
        {
            await _window.ViewModel.CopyAsync(current.ColorCopyFormat);
        }
    }
}
