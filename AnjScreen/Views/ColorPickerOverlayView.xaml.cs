using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AnjScreen.Models;
using AnjScreen.ViewModels;

namespace AnjScreen.Views;

/// <summary>
/// One topmost picker window per monitor over the frozen, undimmed desktop. Shows the magnifier on the
/// monitor under the cursor. View code only: coordinate mapping and loupe placement.
/// </summary>
public partial class ColorPickerOverlayView : Window
{
    private readonly ColorPickerOverlayViewModel _vm;
    private readonly MonitorInfo _monitor;
    private double _scale = 1.0;

    public ColorPickerOverlayView(ColorPickerOverlayViewModel viewModel, MonitorInfo monitor)
    {
        InitializeComponent();
        _vm = viewModel;
        _monitor = monitor;
        DataContext = viewModel;

        var b = viewModel.Snapshot.Bounds;
        var frozen = new CroppedBitmap(viewModel.Snapshot.Bitmap,
            new Int32Rect(monitor.Bounds.X - b.X, monitor.Bounds.Y - b.Y, monitor.Bounds.Width, monitor.Bounds.Height));
        frozen.Freeze();
        Frozen.Source = frozen;

        OverlayPlacement.Attach(this, monitor, UpdateScale);
        _vm.PropertyChanged += OnViewModelChanged;
        Closed += (_, _) => _vm.PropertyChanged -= OnViewModelChanged;
    }

    public MonitorInfo Monitor => _monitor;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = e.GetPosition(this);
        var (x, y) = CoordinateMapper.WindowDipToPhysical(_monitor, p.X, p.Y, _scale);
        _vm.MoveTo(x, y);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        _vm.PickCommand.Execute(null);
        e.Handled = true;
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        _vm.CancelCommand.Execute(null);
        e.Handled = true;
    }

    private void UpdateScale()
    {
        _scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Frozen.Width = _monitor.Bounds.Width / _scale;
        Frozen.Height = _monitor.Bounds.Height / _scale;
        UpdateLoupe();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ColorPickerOverlayViewModel.Color))
        {
            UpdateLoupe();
        }
    }

    private void UpdateLoupe()
    {
        if (!_monitor.Bounds.Contains(_vm.CursorX, _vm.CursorY))
        {
            Loupe.Visibility = Visibility.Collapsed;
            return;
        }

        Loupe.Show(_vm.Snapshot, _vm.CursorX, _vm.CursorY);
        Loupe.Visibility = Visibility.Visible;
        var cursor = CoordinateMapper.PhysicalToWindowDip(_monitor, _vm.CursorX, _vm.CursorY, _scale);
        var at = Loupe.PlaceNear(new Point(cursor.X, cursor.Y),
            new Size(_monitor.Bounds.Width / _scale, _monitor.Bounds.Height / _scale));
        Canvas.SetLeft(Loupe, at.X);
        Canvas.SetTop(Loupe, at.Y);
    }
}
