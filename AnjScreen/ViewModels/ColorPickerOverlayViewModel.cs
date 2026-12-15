using System.Globalization;
using AnjScreen.Models;
using AnjScreen.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnjScreen.ViewModels;

/// <summary>
/// The screen color picker over a frozen desktop. Shared by one overlay window per monitor; the cursor is
/// kept in physical virtual-screen pixels. Never touches the capture archive.
/// </summary>
public sealed partial class ColorPickerOverlayViewModel : ObservableObject
{
    private readonly IScreenCaptureService _screen;

    public ColorPickerOverlayViewModel(ScreenSnapshot snapshot, IScreenCaptureService screen)
    {
        Snapshot = snapshot;
        _screen = screen;
        (CursorX, CursorY) = screen.GetCursorPosition();
    }

    public ScreenSnapshot Snapshot { get; }

    public int CursorX { get; private set; }

    public int CursorY { get; private set; }

    /// <summary>The pixel under the cursor in the frozen image.</summary>
    public RgbColor Color => Snapshot.GetPixel(CursorX, CursorY);

    /// <summary>Raised once: with the sampled color, or with null when cancelled.</summary>
    public event EventHandler<RgbColor?>? Finished;

    public void MoveTo(int x, int y)
    {
        if (x == CursorX && y == CursorY)
        {
            return;
        }

        CursorX = x;
        CursorY = y;
        OnPropertyChanged(nameof(CursorX));
        OnPropertyChanged(nameof(CursorY));
        OnPropertyChanged(nameof(Color));
    }

    [RelayCommand]
    private void Pick() => Finish(Color);

    [RelayCommand]
    private void Cancel() => Finish(null);

    /// <summary>Moves the cursor by "dx,dy" physical pixels (arrow keys).</summary>
    [RelayCommand]
    private void Nudge(string? offset)
    {
        var parts = (offset ?? "0,0").Split(',');
        int dx = int.Parse(parts[0], CultureInfo.InvariantCulture), dy = int.Parse(parts[1], CultureInfo.InvariantCulture);
        var b = Snapshot.Bounds;
        int x = Math.Clamp(CursorX + dx, b.X, b.Right - 1), y = Math.Clamp(CursorY + dy, b.Y, b.Bottom - 1);
        _screen.SetCursorPosition(x, y);
        MoveTo(x, y);
    }

    private void Finish(RgbColor? result)
    {
        var handler = Finished;
        Finished = null; // only once, even if a second click arrives before the windows close
        handler?.Invoke(this, result);
    }
}
