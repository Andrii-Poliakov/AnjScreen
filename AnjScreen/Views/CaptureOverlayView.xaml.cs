using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using AnjScreen.Controls;
using AnjScreen.Interop;
using AnjScreen.Models;
using AnjScreen.ViewModels;

namespace AnjScreen.Views;

/// <summary>
/// One borderless, topmost overlay per monitor. It shows that monitor's slice of the frozen desktop,
/// so a WPF window never spans monitors with different scale factors. All windows share one
/// <see cref="CaptureOverlayViewModel"/>, whose selection is in physical pixels.
/// The code here is view logic only: coordinate mapping, mouse gestures and placement.
/// </summary>
public partial class CaptureOverlayView : Window
{
    private static readonly nint HwndTopmost = new(-1);

    private readonly CaptureOverlayViewModel _vm;
    private readonly MonitorInfo _monitor;
    private readonly Rectangle[] _handles = new Rectangle[8];
    private double _scale = 1.0;

    private SelectionDrag _drag;
    private (int X, int Y) _dragStart;
    private PixelRect _selectionAtDragStart;
    private int _dragHandle = -1;

    private enum SelectionDrag
    {
        None,
        New,
        Move,
        Resize,
    }

    public CaptureOverlayView(CaptureOverlayViewModel viewModel, MonitorInfo monitor)
    {
        InitializeComponent();
        _vm = viewModel;
        _monitor = monitor;
        DataContext = viewModel;

        var slice = new PixelRect(monitor.Bounds.X - viewModel.Snapshot.Bounds.X, monitor.Bounds.Y - viewModel.Snapshot.Bounds.Y,
            monitor.Bounds.Width, monitor.Bounds.Height);
        var frozen = new CroppedBitmap(viewModel.Snapshot.Bitmap, new Int32Rect(slice.X, slice.Y, slice.Width, slice.Height));
        frozen.Freeze();
        Frozen.Source = frozen;

        for (int i = 0; i < _handles.Length; i++)
        {
            _handles[i] = new Rectangle
            {
                Width = (double)FindResource("SelectionHandleSize"),
                Height = (double)FindResource("SelectionHandleSize"),
                Fill = (Brush)FindResource("SelectionLightBrush"),
                Stroke = (Brush)FindResource("SelectionBorderBrush"),
                StrokeThickness = 1,
            };
            Handles.Children.Add(_handles[i]);
        }

        // Position the native window exactly over the monitor, in physical pixels.
        Left = -32000;
        Top = -32000;
        Width = 1;
        Height = 1;
        SourceInitialized += (_, _) => PlaceOnMonitor();
        Loaded += (_, _) => { PlaceOnMonitor(); UpdateScale(); };
        _vm.PropertyChanged += OnViewModelChanged;
        Closed += (_, _) => _vm.PropertyChanged -= OnViewModelChanged;
    }

    public MonitorInfo Monitor => _monitor;

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        // WPF resizes the window by the DPI ratio; put it back over the monitor afterwards.
        Dispatcher.BeginInvoke(() => { PlaceOnMonitor(); UpdateScale(); }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void PlaceOnMonitor()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0)
        {
            return;
        }

        var b = _monitor.Bounds;
        NativeMethods.SetWindowPos(hwnd, HwndTopmost, b.X, b.Y, b.Width, b.Height, NativeMethods.SWP_NOACTIVATE);
    }

    private void UpdateScale()
    {
        _scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Frozen.Width = _monitor.Bounds.Width / _scale;
        Frozen.Height = _monitor.Bounds.Height / _scale;
        Annotations.RenderTransform = new ScaleTransform(1 / _scale, 1 / _scale);
        Annotations.ViewScale = 1 / _scale;
        Refresh();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(CaptureOverlayViewModel.Selection):
            case nameof(CaptureOverlayViewModel.Stage):
            case nameof(CaptureOverlayViewModel.Session):
            case nameof(CaptureOverlayViewModel.StatusMessage):
                Refresh();
                UpdateLoupe();
                break;
            case nameof(CaptureOverlayViewModel.Pointer):
                UpdateLoupe();
                break;
        }
    }

    /// <summary>The magnifier follows the cursor on this monitor while the region is being chosen.</summary>
    private void UpdateLoupe()
    {
        var (x, y) = _vm.Pointer;
        if (!_vm.ShowMagnifier || _vm.Stage != OverlayStage.Selecting || !_monitor.Bounds.Contains(x, y))
        {
            Loupe.Visibility = Visibility.Collapsed;
            return;
        }

        Loupe.Show(_vm.Snapshot, x, y);
        Loupe.Visibility = Visibility.Visible;
        var cursor = CoordinateMapper.PhysicalToWindowDip(_monitor, x, y, _scale);
        var at = Loupe.PlaceNear(new Point(cursor.X, cursor.Y), new Size(_monitor.Bounds.Width / _scale, _monitor.Bounds.Height / _scale));
        Canvas.SetLeft(Loupe, at.X);
        Canvas.SetTop(Loupe, at.Y);
    }

    /// <summary>Redraws dimming, frame, handles, label and panels from the view model's physical selection.</summary>
    private void Refresh()
    {
        double width = _monitor.Bounds.Width / _scale, height = _monitor.Bounds.Height / _scale;
        var full = new Rect(0, 0, width, height);
        var selection = _vm.Selection;
        bool hasSelection = !selection.IsEmpty;
        var r = ToRect(CoordinateMapper.PhysicalToWindowDip(_monitor, selection, _scale));

        var dim = new GeometryGroup { FillRule = FillRule.EvenOdd };
        dim.Children.Add(new RectangleGeometry(full));
        if (hasSelection)
        {
            dim.Children.Add(new RectangleGeometry(r));
        }

        Dim.Data = dim;

        SelectionFrame.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
        if (hasSelection)
        {
            double t = SelectionFrame.StrokeThickness;
            Canvas.SetLeft(SelectionFrame, r.X - t);
            Canvas.SetTop(SelectionFrame, r.Y - t);
            SelectionFrame.Width = r.Width + 2 * t;
            SelectionFrame.Height = r.Height + 2 * t;
        }

        Canvas.SetLeft(Annotations, r.X);
        Canvas.SetTop(Annotations, r.Y);

        bool annotating = _vm.Stage == OverlayStage.Annotating;
        bool showHandles = hasSelection && annotating && _vm.CanAdjustSelection;
        Handles.Visibility = showHandles ? Visibility.Visible : Visibility.Collapsed;
        if (showHandles)
        {
            var points = HandlePoints(r);
            for (int i = 0; i < _handles.Length; i++)
            {
                Canvas.SetLeft(_handles[i], points[i].X - _handles[i].Width / 2);
                Canvas.SetTop(_handles[i], points[i].Y - _handles[i].Height / 2);
            }
        }

        PlaceSizeLabel(r, hasSelection, full);

        bool showPanels = annotating && hasSelection && _vm.ToolbarMonitor == _monitor;
        ToolPanel.Visibility = showPanels ? Visibility.Visible : Visibility.Collapsed;
        ActionPanel.Visibility = showPanels ? Visibility.Visible : Visibility.Collapsed;
        if (showPanels)
        {
            PlacePanels(r, full);
        }
    }

    private void PlaceSizeLabel(Rect r, bool hasSelection, Rect full)
    {
        SizeLabel.Visibility = hasSelection && full.Contains(new Point(Math.Max(r.X, 0), Math.Max(r.Y, 0)))
            ? Visibility.Visible : Visibility.Collapsed;
        if (SizeLabel.Visibility != Visibility.Visible)
        {
            return;
        }

        SizeLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = SizeLabel.DesiredSize;
        double gap = (double)FindResource("PanelGap") / 2;
        double x = r.X;
        double y = r.Y - size.Height - gap;
        if (y < 0)
        {
            y = r.Y + gap; // no room above: inside the top-left corner
            x = r.X + gap;
        }

        Canvas.SetLeft(SizeLabel, Math.Clamp(x, 0, Math.Max(0, full.Width - size.Width)));
        Canvas.SetTop(SizeLabel, Math.Clamp(y, 0, Math.Max(0, full.Height - size.Height)));
    }

    /// <summary>Tool panel to the right of the selection, action panel below it; both flip and clamp near screen edges.</summary>
    private void PlacePanels(Rect r, Rect full)
    {
        double gap = (double)FindResource("PanelGap");
        var infinite = new Size(double.PositiveInfinity, double.PositiveInfinity);
        ActionPanel.Measure(infinite);
        ToolPanel.Measure(infinite);
        var action = ActionPanel.DesiredSize;
        var tools = ToolPanel.DesiredSize;

        double ax = r.Right - action.Width;
        double ay = r.Bottom + gap;
        if (ay + action.Height > full.Height - gap)
        {
            ay = r.Y - gap - action.Height; // above
            if (ay < gap)
            {
                ay = r.Bottom - gap - action.Height; // inside, bottom edge
            }
        }

        double tx = r.Right + gap;
        double ty = r.Y;
        if (tx + tools.Width > full.Width - gap)
        {
            tx = r.X - gap - tools.Width; // left
            if (tx < gap)
            {
                tx = r.Right - gap - tools.Width; // inside, right edge
            }
        }

        Canvas.SetLeft(ActionPanel, Clamp(ax, gap, full.Width - action.Width - gap));
        Canvas.SetTop(ActionPanel, Clamp(ay, gap, full.Height - action.Height - gap));
        Canvas.SetLeft(ToolPanel, Clamp(tx, gap, full.Width - tools.Width - gap));
        Canvas.SetTop(ToolPanel, Clamp(ty, gap, full.Height - tools.Height - gap));
    }

    private static double Clamp(double value, double min, double max) => max < min ? min : Math.Clamp(value, min, max);

    private static Point[] HandlePoints(Rect r) =>
    [
        new(r.Left, r.Top), new(r.Left + r.Width / 2, r.Top), new(r.Right, r.Top), new(r.Right, r.Top + r.Height / 2),
        new(r.Right, r.Bottom), new(r.Left + r.Width / 2, r.Bottom), new(r.Left, r.Bottom), new(r.Left, r.Top + r.Height / 2),
    ];

    private static Rect ToRect(RectD r) => new(r.X, r.Y, r.Width, r.Height);

    private (int X, int Y) ToPhysical(MouseEventArgs e)
    {
        // Linear in this window's own coordinates, so it also holds outside the window while the mouse is captured.
        var p = e.GetPosition(this);
        return CoordinateMapper.WindowDipToPhysical(_monitor, p.X, p.Y, _scale);
    }

    private bool IsOverPanel(object source) =>
        source is DependencyObject d && (IsDescendant(ToolPanel, d) || IsDescendant(ActionPanel, d));

    private static bool IsDescendant(DependencyObject ancestor, DependencyObject node)
    {
        for (DependencyObject? current = node; current is not null; current = current is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Index of the selection handle under the physical point, or -1.</summary>
    private int HitHandle((int X, int Y) p)
    {
        if (!_vm.CanAdjustSelection || _vm.Stage != OverlayStage.Annotating)
        {
            return -1;
        }

        var s = _vm.Selection;
        double tolerance = ((double)FindResource("SelectionHandleSize") / 2 + 3) * _scale;
        var points = new (double X, double Y)[]
        {
            (s.X, s.Y), (s.X + s.Width / 2.0, s.Y), (s.Right, s.Y), (s.Right, s.Y + s.Height / 2.0),
            (s.Right, s.Bottom), (s.X + s.Width / 2.0, s.Bottom), (s.X, s.Bottom), (s.X, s.Y + s.Height / 2.0),
        };
        for (int i = 0; i < points.Length; i++)
        {
            if (Math.Abs(p.X - points[i].X) <= tolerance && Math.Abs(p.Y - points[i].Y) <= tolerance)
            {
                return i;
            }
        }

        return -1;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.Handled || IsOverPanel(e.OriginalSource))
        {
            return;
        }

        var p = ToPhysical(e);
        _dragStart = p;
        _selectionAtDragStart = _vm.Selection;

        if (_vm.Stage == OverlayStage.Selecting)
        {
            _drag = SelectionDrag.New;
            _vm.QuickCopy = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            _vm.Selection = new PixelRect(p.X, p.Y, 0, 0);
        }
        else if (_vm.CanAdjustSelection)
        {
            _dragHandle = HitHandle(p);
            _drag = _dragHandle >= 0 ? SelectionDrag.Resize
                : _vm.Selection.Contains(p.X, p.Y) ? SelectionDrag.Move
                : SelectionDrag.New;
        }
        else
        {
            return;
        }

        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = ToPhysical(e);
        _vm.MovePointer(p.X, p.Y);
        if (_drag == SelectionDrag.None)
        {
            if (_vm.Stage == OverlayStage.Annotating && !IsOverPanel(e.OriginalSource) && e.OriginalSource is not AnnotationCanvas)
            {
                int handle = HitHandle(p);
                Cursor = handle switch
                {
                    0 or 4 => Cursors.SizeNWSE,
                    2 or 6 => Cursors.SizeNESW,
                    1 or 5 => Cursors.SizeNS,
                    3 or 7 => Cursors.SizeWE,
                    _ => _vm.CanAdjustSelection && _vm.Selection.Contains(p.X, p.Y) ? Cursors.SizeAll : Cursors.Cross,
                };
            }

            return;
        }

        var start = _selectionAtDragStart;
        var bounds = _vm.Snapshot.Bounds;
        int px = Math.Clamp(p.X, bounds.X, bounds.Right), py = Math.Clamp(p.Y, bounds.Y, bounds.Bottom);
        switch (_drag)
        {
            case SelectionDrag.New:
                _vm.Selection = PixelRect.FromCorners(_dragStart.X, _dragStart.Y, px, py);
                break;
            case SelectionDrag.Move:
                _vm.Selection = start.Offset(p.X - _dragStart.X, p.Y - _dragStart.Y).MoveInside(bounds);
                break;
            case SelectionDrag.Resize:
                int left = start.X, top = start.Y, right = start.Right, bottom = start.Bottom;
                if (_dragHandle is 0 or 6 or 7) left = px;
                if (_dragHandle is 2 or 3 or 4) right = px;
                if (_dragHandle is 0 or 1 or 2) top = py;
                if (_dragHandle is 4 or 5 or 6) bottom = py;
                _vm.Selection = PixelRect.FromCorners(left, top, right, bottom);
                break;
        }

        e.Handled = true;
    }

    protected override async void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_drag == SelectionDrag.None)
        {
            return;
        }

        var drag = _drag;
        _drag = SelectionDrag.None;
        ReleaseMouseCapture();
        e.Handled = true;

        if (_vm.Stage == OverlayStage.Selecting)
        {
            await _vm.CommitSelectionAsync();
            return;
        }

        if (drag == SelectionDrag.New && _vm.Selection.IsEmpty)
        {
            _vm.Selection = _selectionAtDragStart; // a click outside: keep the current region
            return;
        }

        await _vm.CommitSelectionAdjustmentAsync();
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        if (_vm.Stage == OverlayStage.Selecting)
        {
            _vm.CloseCommand.Execute(null);
            e.Handled = true;
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            // Esc first finishes typing or cancels an in-progress drag; only then does it close the overlay.
            if (Annotations.CommitTextEdit() || Annotations.CancelGesture())
            {
                e.Handled = true;
                return;
            }

            if (_drag != SelectionDrag.None && _vm.Stage == OverlayStage.Annotating)
            {
                _drag = SelectionDrag.None;
                ReleaseMouseCapture();
                _vm.Selection = _selectionAtDragStart;
                e.Handled = true;
                return;
            }
        }

        if (_vm.Stage == OverlayStage.Annotating && ToolShortcuts.TryHandle(e, _vm.Tools))
        {
            e.Handled = true;
            return;
        }

        base.OnPreviewKeyDown(e);
    }
}
