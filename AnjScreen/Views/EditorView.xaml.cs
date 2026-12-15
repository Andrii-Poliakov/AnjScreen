using System.ComponentModel;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using AnjScreen.Controls;
using AnjScreen.Interop;
using AnjScreen.ViewModels;

namespace AnjScreen.Views;

public partial class EditorView : Window
{
    private const double WorkspaceMargin = 16;
    private Size _sizeWithPanels;

    // Panning with the middle button, or Space + left button.
    private bool _spaceHeld;
    private bool _panning;
    private Point _panStart;
    private Point _panStartOffset;

    public EditorView(EditorViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;
        DataContext = viewModel;
        SourceInitialized += (_, _) => InitializeSize();
        Loaded += (_, _) =>
        {
            InitializeZoom();
            if (!viewModel.ArePanelsVisible)
            {
                // Opened from the capture overlay: start compact, centered where the full window would have been.
                ApplyPanelLayout(keepCenter: true);
            }
        };
        Closed += async (_, _) =>
        {
            viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            viewModel.ImageSizeChanged -= OnImageSizeChanged;
            await viewModel.OnClosedAsync();
        };
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        Workspace.SizeChanged += (_, _) => FitIfNeeded();
        viewModel.ImageSizeChanged += OnImageSizeChanged;
        Workspace.PreviewMouseWheel += OnWorkspaceMouseWheel;
        Workspace.PreviewMouseDown += OnWorkspaceMouseDown;
        Workspace.PreviewMouseMove += OnWorkspaceMouseMove;
        Workspace.PreviewMouseUp += OnWorkspaceMouseUp;
        Workspace.LostMouseCapture += (_, _) => EndPan();
    }

    public EditorViewModel ViewModel { get; }

    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        ApplyZoom();
        FitIfNeeded();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        // Esc finishes typing or cancels a drag in progress before anything else sees it.
        if ((e.Key == Key.Escape && (Canvas.CommitTextEdit() || Canvas.CancelGesture())) || ToolShortcuts.TryHandle(e, ViewModel.Tools))
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Space && !PanelsButton.IsKeyboardFocusWithin && e.OriginalSource is not TextBoxBase && !Canvas.IsGestureActive)
        {
            _spaceHeld = true;
            Workspace.Cursor = Cursors.Hand;
            e.Handled = true;
            return;
        }

        base.OnPreviewKeyDown(e);
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        if (e.Key == Key.Space && _spaceHeld)
        {
            _spaceHeld = false;
            if (!_panning)
            {
                Workspace.Cursor = null;
            }

            e.Handled = true;
            return;
        }

        base.OnPreviewKeyUp(e);
    }

    private double DpiScale => VisualTreeHelper.GetDpi(this).DpiScaleX;

    private void OnPanelVisibilityChanged(object sender, RoutedEventArgs e)
    {
        if (IsLoaded)
        {
            ApplyPanelLayout(keepCenter: false);
        }
    }

    /// <summary>Resizes the window for the panel state: around the picture when hidden, back to the earlier size when shown.</summary>
    private void ApplyPanelLayout(bool keepCenter)
    {
        Size target;
        if (PanelsButton.IsChecked == true)
        {
            MinWidth = (double)FindResource("EditorMinWidth");
            MinHeight = (double)FindResource("EditorMinHeight");
            target = _sizeWithPanels;
        }
        else
        {
            _sizeWithPanels = WindowState == WindowState.Normal ? new Size(ActualWidth, ActualHeight) : RestoreBounds.Size;
            double frameWidth = ActualWidth - EditorLayout.ActualWidth;
            double frameHeight = ActualHeight - EditorLayout.ActualHeight;
            MinWidth = Math.Ceiling(frameWidth + StatusBar.Padding.Left + StatusBar.Padding.Right
                + PanelsButton.DesiredSize.Width + ZoomControls.DesiredSize.Width);
            MinHeight = Math.Ceiling(frameHeight + StatusBar.ActualHeight + 2 * WorkspaceMargin + 1);

            var doc = ViewModel.Session.Document;
            double scale = ViewModel.Zoom / DpiScale;
            target = new Size(Math.Ceiling(doc.Width * scale + frameWidth + 2 * WorkspaceMargin),
                Math.Ceiling(doc.Height * scale + frameHeight + StatusBar.ActualHeight + 2 * WorkspaceMargin));
        }

        var work = MonitorEnumerator.GetWindowWorkArea(new WindowInteropHelper(this).Handle) is { } pixels
            ? new Rect(pixels.X / DpiScale, pixels.Y / DpiScale, pixels.Width / DpiScale, pixels.Height / DpiScale)
            : SystemParameters.WorkArea;
        var origin = keepCenter
            ? new Point(Left + ((ActualWidth - target.Width) / 2), Top + ((ActualHeight - target.Height) / 2))
            : new Point(Left, Top);
        var bounds = FitWindowBounds(origin, target, new Size(MinWidth, MinHeight), work);
        Width = bounds.Width;
        Height = bounds.Height;
        if (WindowState == WindowState.Normal)
        {
            Left = bounds.Left;
            Top = bounds.Top;
        }
    }

    internal static Rect FitWindowBounds(Point origin, Size target, Size minimum, Rect work)
    {
        double width = Math.Max(minimum.Width, Math.Min(target.Width, work.Width));
        double height = Math.Max(minimum.Height, Math.Min(target.Height, work.Height));
        return new Rect(Math.Clamp(origin.X, work.Left, Math.Max(work.Left, work.Right - width)),
            Math.Clamp(origin.Y, work.Top, Math.Max(work.Top, work.Bottom - height)), width, height);
    }

    /// <summary>Sizes the window to the image at 100 % (up to most of the work area), before it is shown.</summary>
    private void InitializeSize()
    {
        ApplyZoom();
        var work = SystemParameters.WorkArea;
        double chromeWidth = (double)FindResource("EditorChromeWidth");
        double chromeHeight = (double)FindResource("EditorChromeHeight");
        var doc = ViewModel.Session.Document;
        Width = Math.Clamp(doc.Width / DpiScale + chromeWidth, MinWidth, Math.Max(MinWidth, work.Width * 0.9));
        Height = Math.Clamp(doc.Height / DpiScale + chromeHeight, MinHeight, Math.Max(MinHeight, work.Height * 0.9));
    }

    /// <summary>Starts at 100 %, or fitted when the image does not fit the window.</summary>
    private void InitializeZoom()
    {
        if (ComputeFitZoom() is { } fit && fit < 1)
        {
            ViewModel.IsFitMode = true;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(EditorViewModel.Zoom):
                ApplyZoom();
                break;
            case nameof(EditorViewModel.IsFitMode):
                FitIfNeeded();
                break;
        }
    }

    /// <summary>100 % means one image pixel per physical screen pixel, so the canvas is scaled by zoom / DPI scale.</summary>
    private void ApplyZoom()
    {
        double scale = ViewModel.Zoom / DpiScale;
        Canvas.LayoutTransform = new ScaleTransform(scale, scale);
        Canvas.ViewScale = scale;
    }

    /// <summary>After a crop: keep the image fitted if it was.</summary>
    private void OnImageSizeChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(FitIfNeeded, System.Windows.Threading.DispatcherPriority.Loaded);

    private void FitIfNeeded()
    {
        if (ViewModel.IsFitMode && ComputeFitZoom() is { } fit)
        {
            ViewModel.ApplyFitZoom(fit);
        }
    }

    private double? ComputeFitZoom()
    {
        var doc = ViewModel.Session.Document;
        // No room for scroll bars: a fitted image never needs them.
        double width = Workspace.ActualWidth - 2 * WorkspaceMargin;
        double height = Workspace.ActualHeight - 2 * WorkspaceMargin;
        if (width <= 0 || height <= 0 || doc.Width <= 0 || doc.Height <= 0)
        {
            return null;
        }

        // In screen DIPs the image is doc / DPI scale at 100 %.
        return Math.Min(width * DpiScale / doc.Width, height * DpiScale / doc.Height);
    }

    /// <summary>Ctrl+wheel zooms, keeping the image point under the mouse in place.</summary>
    private void OnWorkspaceMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            return;
        }

        var imagePoint = e.GetPosition(Canvas);
        var mouse = e.GetPosition(Workspace);
        ViewModel.IsFitMode = false;
        ViewModel.Zoom = EditorViewModel.NextZoom(ViewModel.Zoom, e.Delta > 0 ? +1 : -1);
        Workspace.UpdateLayout();

        var moved = Canvas.TranslatePoint(imagePoint, Workspace);
        Workspace.ScrollToHorizontalOffset(Workspace.HorizontalOffset + moved.X - mouse.X);
        Workspace.ScrollToVerticalOffset(Workspace.VerticalOffset + moved.Y - mouse.Y);
        e.Handled = true;
    }

    private void OnWorkspaceMouseDown(object sender, MouseButtonEventArgs e)
    {
        bool middle = e.ChangedButton == MouseButton.Middle;
        bool spaceDrag = e.ChangedButton == MouseButton.Left && _spaceHeld;
        if ((!middle && !spaceDrag) || Canvas.IsGestureActive || !Workspace.CaptureMouse())
        {
            return;
        }

        _panning = true;
        _panStart = e.GetPosition(Workspace);
        _panStartOffset = new Point(Workspace.HorizontalOffset, Workspace.VerticalOffset);
        Workspace.Cursor = Cursors.SizeAll;
        e.Handled = true;
    }

    private void OnWorkspaceMouseMove(object sender, MouseEventArgs e)
    {
        if (!_panning)
        {
            return;
        }

        var p = e.GetPosition(Workspace);
        Workspace.ScrollToHorizontalOffset(_panStartOffset.X - (p.X - _panStart.X));
        Workspace.ScrollToVerticalOffset(_panStartOffset.Y - (p.Y - _panStart.Y));
        e.Handled = true;
    }

    private void OnWorkspaceMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_panning && e.ChangedButton is MouseButton.Middle or MouseButton.Left)
        {
            Workspace.ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    private void EndPan()
    {
        if (!_panning)
        {
            return;
        }

        _panning = false;
        Workspace.Cursor = _spaceHeld ? Cursors.Hand : null;
    }
}
