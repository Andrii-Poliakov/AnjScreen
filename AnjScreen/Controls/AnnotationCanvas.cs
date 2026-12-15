using System.Collections;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AnjScreen.Editing;
using AnjScreen.Models;
using AnjScreen.Rendering;
using AnjScreen.ViewModels;

namespace AnjScreen.Controls;

/// <summary>
/// The drawing surface shared by the capture overlay and the editor. Its own coordinate space is
/// document (image) pixels; hosts scale it with a transform. Selection handles are drawn on a separate
/// visual that the exporter never sees.
/// </summary>
public sealed class AnnotationCanvas : FrameworkElement
{
    public static readonly DependencyProperty SessionProperty = DependencyProperty.Register(
        nameof(Session), typeof(DocumentSession), typeof(AnnotationCanvas),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure, OnSessionChanged));

    public static readonly DependencyProperty ToolsProperty = DependencyProperty.Register(
        nameof(Tools), typeof(AnnotationToolbarViewModel), typeof(AnnotationCanvas),
        new FrameworkPropertyMetadata(null, OnToolsChanged));

    public static readonly DependencyProperty ShowBackgroundProperty = DependencyProperty.Register(
        nameof(ShowBackground), typeof(bool), typeof(AnnotationCanvas),
        new FrameworkPropertyMetadata(false, (d, _) => ((AnnotationCanvas)d).RenderBackground()));

    /// <summary>Screen DIPs per document pixel, so handles keep a constant on-screen size.</summary>
    public static readonly DependencyProperty ViewScaleProperty = DependencyProperty.Register(
        nameof(ViewScale), typeof(double), typeof(AnnotationCanvas),
        new FrameworkPropertyMetadata(1.0, (d, _) => ((AnnotationCanvas)d).OnViewScaleChanged()));

    private const double HandleSizeDip = 8;
    private const double HitToleranceDip = 5;

    private readonly DrawingVisual _backgroundVisual = new();
    private readonly DrawingVisual _contentVisual = new();
    private readonly DrawingVisual _adornerVisual = new();

    private GestureKind _gesture;
    private Annotation? _gestureTarget;
    private Annotation? _gestureBefore;
    private PointD _gestureStart;
    private PointD _gestureLast;
    private HandleKind _gestureHandle;

    // In-place text editing: a TextBox laid over the text annotation being typed.
    private readonly TextBox _textEditor;
    private DocumentSession? _editingSession;
    private TextAnnotation? _editing;
    private TextAnnotation? _editingBefore;
    private bool _editingIsNew;

    private enum GestureKind
    {
        None,
        Create,
        Move,
        Handle,

        /// <summary>Dragging the area to keep (Crop tool); no annotation is involved.</summary>
        Crop,
    }

    /// <summary>The area being chosen with the Crop tool, in document pixels.</summary>
    private RectD _cropArea;

    /// <summary>A crop drag smaller than this (document pixels) is treated as a click and does nothing.</summary>
    private const double MinCropSize = 4;

    public AnnotationCanvas()
    {
        AddVisualChild(_backgroundVisual);
        AddVisualChild(_contentVisual);
        AddVisualChild(_adornerVisual);
        RenderOptions.SetBitmapScalingMode(_backgroundVisual, BitmapScalingMode.NearestNeighbor);

        _textEditor = new TextBox { Visibility = Visibility.Collapsed };
        _textEditor.SetResourceReference(StyleProperty, "InlineTextEditorStyle");
        _textEditor.TextChanged += OnEditorTextChanged;
        _textEditor.LostKeyboardFocus += (_, _) => CommitTextEdit();
        _textEditor.PreviewKeyDown += OnEditorPreviewKeyDown;
        _textEditor.KeyDown += OnEditorKeyDown;
        AddVisualChild(_textEditor);
        AddLogicalChild(_textEditor);
        ClipToBounds = true;
        Focusable = false;
        Cursor = Cursors.Arrow;
    }

    public DocumentSession? Session
    {
        get => (DocumentSession?)GetValue(SessionProperty);
        set => SetValue(SessionProperty, value);
    }

    public AnnotationToolbarViewModel? Tools
    {
        get => (AnnotationToolbarViewModel?)GetValue(ToolsProperty);
        set => SetValue(ToolsProperty, value);
    }

    public bool ShowBackground
    {
        get => (bool)GetValue(ShowBackgroundProperty);
        set => SetValue(ShowBackgroundProperty, value);
    }

    public double ViewScale
    {
        get => (double)GetValue(ViewScaleProperty);
        set => SetValue(ViewScaleProperty, value);
    }

    /// <summary>True while a drag (draw, move, resize) is in progress.</summary>
    public bool IsGestureActive => _gesture != GestureKind.None;

    /// <summary>True while a text annotation is being typed in place.</summary>
    public bool IsEditingText => _editing is not null;

    protected override int VisualChildrenCount => 4;

    protected override IEnumerator LogicalChildren => new[] { _textEditor }.GetEnumerator();

    protected override Visual GetVisualChild(int index) => index switch
    {
        0 => _backgroundVisual,
        1 => _contentVisual,
        2 => _adornerVisual,
        3 => _textEditor,
        _ => throw new ArgumentOutOfRangeException(nameof(index)),
    };

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_editing is { } t)
        {
            _textEditor.Measure(new Size(t.Bounds.Width, t.Bounds.Height));
        }

        return Session is { } s ? new Size(s.Document.Width, s.Document.Height) : default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_editing is { } t)
        {
            _textEditor.Arrange(AnnotationRenderer.ToRect(t.Bounds));
        }

        return finalSize;
    }

    /// <summary>Makes the whole document area receive mouse input, even where nothing is drawn.</summary>
    protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters)
    {
        var p = hitTestParameters.HitPoint;
        return Session is not null && p.X >= 0 && p.Y >= 0 && p.X <= ActualWidth && p.Y <= ActualHeight
            ? new PointHitTestResult(this, p)
            : null;
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        UpdateBitmapScaling();
        RenderContent();
    }

    /// <summary>Cancels an in-progress drag and restores the previous state. Returns false if nothing was in progress.</summary>
    public bool CancelGesture()
    {
        if (_gesture == GestureKind.Crop)
        {
            EndGesture();
            return true;
        }

        if (_gesture == GestureKind.None || Session is not { } session || _gestureTarget is null)
        {
            return false;
        }

        if (_gesture == GestureKind.Create)
        {
            int index = session.Document.IndexOf(_gestureTarget);
            if (index >= 0)
            {
                session.Document.RemoveAt(index);
            }
        }
        else if (_gestureBefore is not null)
        {
            _gestureTarget.CopyFrom(_gestureBefore);
            session.Document.NotifyModified(_gestureTarget);
        }

        EndGesture();
        return true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (Session is not { } session || Tools is not { } tools || _gesture != GestureKind.None)
        {
            return;
        }

        // A click outside the text being typed finishes it (clicks inside go to the TextBox).
        if (CommitTextEdit())
        {
            e.Handled = true;
            return;
        }

        var p = GetDocumentPoint(e);
        double tolerance = HitToleranceDip / ViewScale;

        if (tools.ActiveTool == ToolKind.Text)
        {
            if (HitTesting.FindTopmost(session.Document, p, tolerance) is TextAnnotation existing)
            {
                BeginTextEdit(existing, isNew: false);
            }
            else
            {
                var text = new TextAnnotation { Style = tools.StyleFor(ToolKind.Text), HasBackground = tools.TextBackground };
                AnnotationRenderer.FitText(text);
                // The first line is centred on the click, the text starts at the click.
                text.Bounds = text.Bounds with { X = p.X - AnnotationRenderer.TextPadding, Y = p.Y - text.Bounds.Height / 2 };
                session.Document.Add(text);
                BeginTextEdit(text, isNew: true);
            }

            e.Handled = true;
            return;
        }

        if (tools.ActiveTool == ToolKind.Step)
        {
            var style = tools.StyleFor(ToolKind.Step);
            var step = new StepAnnotation
            {
                Style = style,
                Number = StepAnnotation.NextNumber(session.Document),
                Bounds = StepAnnotation.BoundsAt(p, style.FontSize),
            };
            session.SelectedAnnotation = null;
            session.UndoStack.Execute(new AddAnnotationCommand(session.Document, step));
            e.Handled = true;
            return;
        }

        if (tools.ActiveTool == ToolKind.Crop)
        {
            session.SelectedAnnotation = null;
            _gesture = GestureKind.Crop;
            _gestureStart = p;
            _cropArea = new RectD(p.X, p.Y, 0, 0);
            CaptureMouse();
            RenderAdorners();
            e.Handled = true;
            return;
        }

        if (tools.ActiveTool == ToolKind.Select)
        {
            // 1) A handle of the selected annotation, 2) the topmost annotation, 3) nothing: let the host handle it.
            if (session.SelectedAnnotation is { } selected)
            {
                var handle = HitTesting.FindHandle(selected, p, HandleSizeDip / ViewScale);
                if (handle != HandleKind.None)
                {
                    BeginGesture(GestureKind.Handle, selected, p, handle);
                    e.Handled = true;
                    return;
                }
            }

            var hit = HitTesting.FindTopmost(session.Document, p, tolerance);
            if (e.ClickCount == 2 && hit is TextAnnotation clickedText)
            {
                BeginTextEdit(clickedText, isNew: false);
                e.Handled = true;
                return;
            }

            session.SelectedAnnotation = hit;
            if (hit is not null)
            {
                BeginGesture(GestureKind.Move, hit, p, HandleKind.None);
                e.Handled = true;
            }

            return;
        }

        var created = AnnotationFactory.Create(tools.ActiveTool, tools.StyleFor(tools.ActiveTool), p);
        if (created is null)
        {
            return;
        }

        if (created is RedactAnnotation redaction)
        {
            redaction.Mode = tools.NewRedactMode;
        }

        session.SelectedAnnotation = null;
        session.Document.Add(created);
        BeginGesture(GestureKind.Create, created, p, HandleKind.None);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Session is not { } session)
        {
            return;
        }

        var p = GetDocumentPoint(e);
        if (_gesture == GestureKind.Crop)
        {
            _cropArea = ClampToImage(RectD.FromPoints(_gestureStart, p), session.Document);
            RenderAdorners();
            e.Handled = true;
            return;
        }

        if (_gesture == GestureKind.None || _gestureTarget is null)
        {
            UpdateHoverCursor(session, p);
            return;
        }

        bool constrain = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        switch (_gesture)
        {
            case GestureKind.Create:
                AnnotationFactory.Update(_gestureTarget, _gestureStart, p, constrain);
                break;
            case GestureKind.Move:
                _gestureTarget.Offset(p.X - _gestureLast.X, p.Y - _gestureLast.Y);
                break;
            case GestureKind.Handle when _gestureBefore is not null:
                var target = _gestureTarget is SegmentAnnotation s && constrain
                    ? AnnotationFactory.SnapAngle(_gestureHandle == HandleKind.Start ? s.End : s.Start, p)
                    : p;
                HitTesting.ApplyHandle(_gestureTarget, _gestureBefore, _gestureHandle, target);
                if (_gestureTarget is TextAnnotation resizedText)
                {
                    // A resized text box keeps its width and wraps; its height follows the lines.
                    resizedText.AutoSize = false;
                    AnnotationRenderer.FitText(resizedText);
                }
                break;
        }

        _gestureLast = p;
        session.Document.NotifyModified(_gestureTarget);
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_gesture == GestureKind.Crop && Session is { } cropSession)
        {
            ApplyCrop(cropSession);
            e.Handled = true;
            return;
        }

        if (_gesture == GestureKind.None || Session is not { } session || _gestureTarget is null)
        {
            return;
        }

        var doc = session.Document;
        switch (_gesture)
        {
            case GestureKind.Create:
                if (AnnotationFactory.IsDegenerate(_gestureTarget))
                {
                    doc.RemoveAt(doc.IndexOf(_gestureTarget));
                }
                else
                {
                    // Already in the document: record it as one undo step.
                    session.UndoStack.Push(new AddAnnotationCommand(doc, _gestureTarget, doc.IndexOf(_gestureTarget)));
                }

                break;
            case GestureKind.Move or GestureKind.Handle when _gestureBefore is not null:
                var after = _gestureTarget.Clone();
                if (!SameGeometry(_gestureBefore, after))
                {
                    session.UndoStack.Push(new ModifyAnnotationCommand(doc, _gestureTarget, _gestureBefore, after,
                        _gesture == GestureKind.Move ? "Move" : "Resize"));
                }

                break;
        }

        EndGesture();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        // Capture lost without a mouse-up (e.g. the window was deactivated): treat as cancel.
        if (_gesture != GestureKind.None)
        {
            CancelGesture();
        }
    }

    private void ApplyCrop(DocumentSession session)
    {
        var area = _cropArea;
        EndGesture();
        if (area.Width < MinCropSize || area.Height < MinCropSize)
        {
            return;
        }

        var doc = session.Document;
        int x = (int)Math.Round(area.X), y = (int)Math.Round(area.Y);
        int right = (int)Math.Round(area.Right), bottom = (int)Math.Round(area.Bottom);
        var before = CropState.Of(doc);
        var after = new CropState(doc.CropX + x, doc.CropY + y, right - x, bottom - y);
        if (after != before && after.Width > 0 && after.Height > 0)
        {
            CommitTextEdit();
            session.UndoStack.Execute(new CropCommand(doc, before, after));
        }

        if (Tools is { } tools)
        {
            tools.ActiveTool = ToolKind.Select;
        }
    }

    private static RectD ClampToImage(RectD r, CaptureDocument doc)
    {
        double left = Math.Clamp(r.X, 0, doc.Width), top = Math.Clamp(r.Y, 0, doc.Height);
        double right = Math.Clamp(r.Right, 0, doc.Width), bottom = Math.Clamp(r.Bottom, 0, doc.Height);
        return new RectD(left, top, right - left, bottom - top);
    }

    private void BeginGesture(GestureKind kind, Annotation target, PointD p, HandleKind handle)
    {
        _gesture = kind;
        _gestureTarget = target;
        _gestureBefore = target.Clone();
        _gestureStart = p;
        _gestureLast = p;
        _gestureHandle = handle;
        CaptureMouse();
    }

    private void EndGesture()
    {
        _gesture = GestureKind.None;
        _gestureTarget = null;
        _gestureBefore = null;
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }

        RenderAdorners();
    }

    private void UpdateHoverCursor(DocumentSession session, PointD p)
    {
        if (Tools?.ActiveTool is not ToolKind.Select)
        {
            Cursor = Cursors.Cross;
            return;
        }

        if (session.SelectedAnnotation is { } selected)
        {
            var handle = HitTesting.FindHandle(selected, p, HandleSizeDip / ViewScale);
            if (handle != HandleKind.None)
            {
                Cursor = handle switch
                {
                    HandleKind.Top or HandleKind.Bottom => Cursors.SizeNS,
                    HandleKind.Left or HandleKind.Right => Cursors.SizeWE,
                    HandleKind.TopLeft or HandleKind.BottomRight => Cursors.SizeNWSE,
                    HandleKind.TopRight or HandleKind.BottomLeft => Cursors.SizeNESW,
                    _ => Cursors.Cross,
                };
                return;
            }
        }

        Cursor = HitTesting.FindTopmost(session.Document, p, HitToleranceDip / ViewScale) is not null ? Cursors.SizeAll : null;
    }

    private PointD GetDocumentPoint(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        return new PointD(p.X, p.Y);
    }

    private static bool SameGeometry(Annotation a, Annotation b) => (a, b) switch
    {
        (TextAnnotation x, TextAnnotation y) => x.Bounds == y.Bounds && x.AutoSize == y.AutoSize,
        (BoxAnnotation x, BoxAnnotation y) => x.Bounds == y.Bounds,
        (SegmentAnnotation x, SegmentAnnotation y) => x.Start == y.Start && x.End == y.End,
        (StrokeAnnotation x, StrokeAnnotation y) => x.Points.SequenceEqual(y.Points),
        _ => false,
    };

    private static void OnSessionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var canvas = (AnnotationCanvas)d;
        canvas.CommitTextEdit();
        if (e.OldValue is DocumentSession oldSession)
        {
            oldSession.CommitRequested -= canvas.OnCommitRequested;
            oldSession.Document.Changed -= canvas.OnDocumentChanged;
            oldSession.PropertyChanged -= canvas.OnSessionPropertyChanged;
        }

        if (e.NewValue is DocumentSession newSession)
        {
            newSession.CommitRequested += canvas.OnCommitRequested;
            newSession.Document.Changed += canvas.OnDocumentChanged;
            newSession.PropertyChanged += canvas.OnSessionPropertyChanged;
        }

        canvas.CancelGesture();
        canvas.RenderAll();
    }

    private static void OnToolsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var canvas = (AnnotationCanvas)d;
        if (e.OldValue is AnnotationToolbarViewModel oldTools)
        {
            oldTools.PropertyChanged -= canvas.OnToolsPropertyChanged;
        }

        if (e.NewValue is AnnotationToolbarViewModel newTools)
        {
            newTools.PropertyChanged += canvas.OnToolsPropertyChanged;
        }
    }

    private void OnToolsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AnnotationToolbarViewModel.ActiveTool))
        {
            CommitTextEdit();
            Cursor = Tools?.ActiveTool is ToolKind.Select ? Cursors.Arrow : Cursors.Cross;
        }
    }

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        if (_editing is not null && ReferenceEquals(e.Annotation, _editing))
        {
            if (e.Kind == DocumentChangeKind.Removed)
            {
                EndTextEdit();
            }
            else
            {
                SyncEditorStyle(); // restyled from the toolbar while typing
            }
        }

        if (e.Kind == DocumentChangeKind.Reset)
        {
            // Cropped: new size, and the original sits somewhere else.
            InvalidateMeasure();
            RenderBackground();
        }

        RenderContent();
    }

    private void OnCommitRequested(object? sender, EventArgs e) => CommitTextEdit();

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(DocumentSession.SelectedAnnotation):
                if (_editing is not null && !ReferenceEquals(Session?.SelectedAnnotation, _editing))
                {
                    CommitTextEdit();
                }

                RenderAdorners();
                break;
            case nameof(DocumentSession.Background):
                InvalidateMeasure();
                RenderAll();
                break;
        }
    }

    private void RenderAll()
    {
        RenderBackground();
        RenderContent();
    }

    private void RenderBackground()
    {
        using var dc = _backgroundVisual.RenderOpen();
        if (ShowBackground && Session is { } s)
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, s.Document.Width, s.Document.Height)));
            dc.DrawImage(s.Background, AnnotationRenderer.BackgroundPlacement(s.Background, s.Document));
            dc.Pop();
        }
    }

    private void RenderContent()
    {
        using (var dc = _contentVisual.RenderOpen())
        {
            if (Session is { } s)
            {
                double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                var background = BackgroundSource.For(s.Background, s.Document);
                foreach (var annotation in s.Document.Annotations)
                {
                    if (!annotation.IsVisible)
                    {
                        continue;
                    }

                    if (ReferenceEquals(annotation, _editing))
                    {
                        var plateOnly = (TextAnnotation)annotation.Clone();
                        plateOnly.Text = string.Empty;
                        AnnotationRenderer.Draw(dc, plateOnly, pixelsPerDip);
                    }
                    else
                    {
                        AnnotationRenderer.Draw(dc, annotation, pixelsPerDip, background);
                    }
                }
            }
        }

        RenderAdorners();
    }

    private void RenderAdorners()
    {
        using var dc = _adornerVisual.RenderOpen();
        if (_gesture == GestureKind.Crop && Session is { } cropSession)
        {
            DrawCropArea(dc, cropSession.Document);
            return;
        }

        if (Session?.SelectedAnnotation is not { IsVisible: true } selected || _gesture == GestureKind.Create)
        {
            return;
        }

        double scale = Math.Max(0.01, ViewScale);
        var light = ResourceBrush("SelectionLightBrush", Brushes.White);
        var dark = ResourceBrush("SelectionDarkBrush", Brushes.Black);
        var outline = new Pen(light, 1 / scale) { DashStyle = new DashStyle([4, 3], 0) };
        var outlineShadow = new Pen(dark, 1 / scale);
        var bounds = AnnotationRenderer.ToRect(selected.GetBounds());
        double margin = selected is TextAnnotation ? 1 / scale : selected.Style.Thickness / 2 + 2 / scale;
        bounds.Inflate(margin, margin);
        if (selected is not SegmentAnnotation)
        {
            dc.DrawRectangle(null, outlineShadow, bounds);
            dc.DrawRectangle(null, outline, bounds);
        }

        if (ReferenceEquals(selected, _editing))
        {
            return; // no handles while typing
        }

        double size = HandleSizeDip / scale;
        var handlePen = new Pen(dark, 1 / scale);
        foreach (var (_, pos) in HitTesting.GetHandles(selected))
        {
            dc.DrawRectangle(light, handlePen, new Rect(pos.X - size / 2, pos.Y - size / 2, size, size));
        }
    }

    /// <summary>Dims everything outside the area being kept, and outlines it.</summary>
    private void DrawCropArea(DrawingContext dc, CaptureDocument doc)
    {
        double scale = Math.Max(0.01, ViewScale);
        var whole = new RectangleGeometry(new Rect(0, 0, doc.Width, doc.Height));
        var keep = new RectangleGeometry(AnnotationRenderer.ToRect(_cropArea));
        var outside = new CombinedGeometry(GeometryCombineMode.Exclude, whole, keep);
        dc.DrawGeometry(ResourceBrush("OverlayDimBrush", Brushes.Black), null, outside);
        dc.DrawRectangle(null, new Pen(ResourceBrush("SelectionBorderBrush", Brushes.DeepSkyBlue), 1.5 / scale), AnnotationRenderer.ToRect(_cropArea));
    }

    /// <summary>Starts typing into a text annotation that is already in the document.</summary>
    public void BeginTextEdit(TextAnnotation text, bool isNew)
    {
        if (Session is not { } session)
        {
            return;
        }

        CommitTextEdit();
        _editingSession = session;
        _editing = text;
        _editingBefore = (TextAnnotation)text.Clone();
        _editingIsNew = isNew;
        session.EditingText = text;
        session.SelectedAnnotation = text;

        _textEditor.Text = text.Text; // before _editing is used by TextChanged: same text, no change
        SyncEditorStyle();
        _textEditor.Visibility = Visibility.Visible;
        RenderContent();

        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (ReferenceEquals(_editing, text))
            {
                _textEditor.Focus();
                _textEditor.CaretIndex = _textEditor.Text.Length;
            }
        });
    }

    /// <summary>
    /// Finishes typing: records the whole edit as one undo step, or removes a text left empty.
    /// Returns false if no text was being typed.
    /// </summary>
    public bool CommitTextEdit()
    {
        if (_editing is not { } text || _editingSession is not { } session || _editingBefore is not { } before)
        {
            return false;
        }

        bool isNew = _editingIsNew;
        EndTextEdit();

        var doc = session.Document;
        int index = doc.IndexOf(text);
        if (index < 0)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(text.Text))
        {
            if (isNew)
            {
                doc.RemoveAt(index);
            }
            else
            {
                // Emptying a text deletes it; undo brings back the text as it was.
                text.CopyFrom(before);
                doc.NotifyModified(text);
                session.UndoStack.Execute(new RemoveAnnotationCommand(doc, text));
            }
        }
        else if (isNew)
        {
            session.UndoStack.Push(new AddAnnotationCommand(doc, text, index));
        }
        else if (text.Text != before.Text || text.Bounds != before.Bounds || text.Style != before.Style || text.HasBackground != before.HasBackground)
        {
            session.UndoStack.Push(new ModifyAnnotationCommand(doc, text, before, text.Clone(), "Edit text"));
        }

        return true;
    }

    /// <summary>Hides the text box without recording anything.</summary>
    private void EndTextEdit()
    {
        var session = _editingSession;
        _editing = null;
        _editingBefore = null;
        _editingSession = null;
        if (session is not null)
        {
            session.EditingText = null;
        }

        if (_textEditor.IsKeyboardFocusWithin)
        {
            // Give the keyboard back to the window so its shortcuts work again.
            Window.GetWindow(this)?.Focus();
        }

        _textEditor.Visibility = Visibility.Collapsed;
        RenderContent();
    }

    private void SyncEditorStyle()
    {
        if (_editing is not { } t)
        {
            return;
        }

        var brush = AnnotationRenderer.CreateBrush(t.Style.Color);
        _textEditor.Foreground = brush;
        _textEditor.CaretBrush = brush;
        _textEditor.FontSize = Math.Max(1, t.Style.FontSize);
        _textEditor.TextWrapping = t.AutoSize ? TextWrapping.NoWrap : TextWrapping.Wrap;
        // The TextBox adds 2 px on each side of the text itself.
        double pad = AnnotationRenderer.TextPadding;
        _textEditor.Padding = new Thickness(Math.Max(0, pad - 2), pad, Math.Max(0, pad - 2), pad);
        InvalidateMeasure();
        InvalidateArrange();
    }

    private void OnEditorTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_editing is not { } text || _editingSession is not { } session || text.Text == _textEditor.Text)
        {
            return;
        }

        text.Text = _textEditor.Text;
        AnnotationRenderer.FitText(text);
        session.Document.NotifyModified(text);
    }

    private void OnEditorPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Ctrl+Enter finishes typing (Enter alone starts a new line).
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            CommitTextEdit();
            e.Handled = true;
        }
    }

    /// <summary>
    /// Text keys that the TextBox left unhandled (Ctrl+C or Ctrl+X with nothing selected, Ctrl+Z with nothing
    /// to undo, …) must not reach the window, where they would copy the image or close the overlay.
    /// </summary>
    private static void OnEditorKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)
            && e.Key is Key.C or Key.V or Key.X or Key.Z or Key.Y or Key.A or Key.Delete or Key.Back)
        {
            e.Handled = true;
        }
    }

    private void OnViewScaleChanged()
    {
        UpdateBitmapScaling();
        RenderAdorners();
    }

    /// <summary>Sharp pixels from 100 % up (for inspecting detail); smooth scaling when zoomed out.</summary>
    private void UpdateBitmapScaling()
    {
        double physicalPerImagePixel = ViewScale * VisualTreeHelper.GetDpi(this).DpiScaleX;
        var mode = physicalPerImagePixel < 0.999 ? BitmapScalingMode.HighQuality : BitmapScalingMode.NearestNeighbor;
        RenderOptions.SetBitmapScalingMode(_backgroundVisual, mode);
        RenderOptions.SetBitmapScalingMode(_contentVisual, mode); // pixelated areas stay crisp when zoomed in
    }

    private Brush ResourceBrush(string key, Brush fallback)


 => TryFindResource(key) as Brush ?? fallback;
}
