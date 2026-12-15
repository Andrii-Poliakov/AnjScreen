using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using AnjScreen.Models;

namespace AnjScreen.Controls;

/// <summary>
/// The saturation/value square of the color window: hue from <see cref="Hue"/>, saturation left to right,
/// value bottom to top. Drag or use the arrow keys. Pure view code; brushes and sizes come from resources.
/// </summary>
public sealed class SaturationValueArea : FrameworkElement
{
    public static readonly DependencyProperty HueProperty = DependencyProperty.Register(
        nameof(Hue), typeof(double), typeof(SaturationValueArea),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SaturationProperty = DependencyProperty.Register(
        nameof(Saturation), typeof(double), typeof(SaturationValueArea),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(SaturationValueArea),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    static SaturationValueArea()
    {
        FocusableProperty.OverrideMetadata(typeof(SaturationValueArea), new FrameworkPropertyMetadata(true));
        CursorProperty.OverrideMetadata(typeof(SaturationValueArea), new FrameworkPropertyMetadata(Cursors.Cross));
    }

    /// <summary>Hue in degrees (0–360).</summary>
    public double Hue
    {
        get => (double)GetValue(HueProperty);
        set => SetValue(HueProperty, value);
    }

    /// <summary>0–1, left to right.</summary>
    public double Saturation
    {
        get => (double)GetValue(SaturationProperty);
        set => SetValue(SaturationProperty, value);
    }

    /// <summary>0–1, bottom to top.</summary>
    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var rect = new Rect(RenderSize);
        if (rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        var hue = ColorSpaces.FromHsv(new Hsv(Hue, 1, 1));
        dc.DrawRectangle(Frozen(new SolidColorBrush(Color.FromRgb(hue.R, hue.G, hue.B))), null, rect);
        dc.DrawRectangle(Frozen(new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0)), null, rect);
        dc.DrawRectangle(Frozen(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90)), null, rect);
        dc.DrawRectangle(null, ColorControlResources.Pen(this, "ColorControlBorderBrush", 1), rect);

        var center = new Point(Math.Clamp(Saturation, 0, 1) * rect.Width, (1 - Math.Clamp(Value, 0, 1)) * rect.Height);
        ColorControlResources.DrawRing(this, dc, center);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        CaptureMouse();
        Update(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsMouseCaptured)
        {
            Update(e.GetPosition(this));
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 0.01;
        switch (e.Key)
        {
            case Key.Left: Saturation = Math.Clamp(Saturation - step, 0, 1); break;
            case Key.Right: Saturation = Math.Clamp(Saturation + step, 0, 1); break;
            case Key.Up: Value = Math.Clamp(Value + step, 0, 1); break;
            case Key.Down: Value = Math.Clamp(Value - step, 0, 1); break;
            default: return;
        }

        e.Handled = true;
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new((double)FindResource("ColorAreaWidth"), (double)FindResource("ColorAreaHeight"));

    private void Update(Point p)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        Saturation = Math.Clamp(p.X / ActualWidth, 0, 1);
        Value = Math.Clamp(1 - (p.Y / ActualHeight), 0, 1);
    }

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}

public enum ColorBarKind
{
    /// <summary>The rainbow, 0–360°.</summary>
    Hue,

    /// <summary>Transparent to <see cref="ColorBar.BaseColor"/> over a checkerboard, 0–255.</summary>
    Alpha,
}

/// <summary>A horizontal hue or alpha bar with a thumb. Drag, click or use the arrow keys.</summary>
public sealed class ColorBar : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(ColorBarKind), typeof(ColorBar),
        new FrameworkPropertyMetadata(ColorBarKind.Hue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(ColorBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty BaseColorProperty = DependencyProperty.Register(
        nameof(BaseColor), typeof(RgbColor), typeof(ColorBar),
        new FrameworkPropertyMetadata(RgbColor.Black, FrameworkPropertyMetadataOptions.AffectsRender));

    static ColorBar()
    {
        FocusableProperty.OverrideMetadata(typeof(ColorBar), new FrameworkPropertyMetadata(true));
        CursorProperty.OverrideMetadata(typeof(ColorBar), new FrameworkPropertyMetadata(Cursors.Hand));
    }

    public ColorBarKind Kind
    {
        get => (ColorBarKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    /// <summary>0–360 for hue, 0–255 for alpha.</summary>
    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>The opaque color the alpha bar fades to.</summary>
    public RgbColor BaseColor
    {
        get => (RgbColor)GetValue(BaseColorProperty);
        set => SetValue(BaseColorProperty, value);
    }

    private double Maximum => Kind == ColorBarKind.Hue ? 360 : 255;

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? (double)FindResource("ColorAreaWidth") : availableSize.Width,
            (double)FindResource("ColorBarHeight"));

    protected override void OnRender(DrawingContext dc)
    {
        var rect = new Rect(RenderSize);
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        if (Kind == ColorBarKind.Hue)
        {
            var stops = new GradientStopCollection();
            for (int i = 0; i <= 6; i++)
            {
                var c = ColorSpaces.FromHsv(new Hsv(i * 60, 1, 1));
                stops.Add(new GradientStop(Color.FromRgb(c.R, c.G, c.B), i / 6.0));
            }

            var brush = new LinearGradientBrush(stops, 0);
            brush.Freeze();
            dc.DrawRectangle(brush, null, rect);
        }
        else
        {
            dc.DrawRectangle((Brush)FindResource("CheckerboardBrush"), null, rect);
            var c = BaseColor;
            var brush = new LinearGradientBrush(Color.FromArgb(0, c.R, c.G, c.B), Color.FromRgb(c.R, c.G, c.B), 0);
            brush.Freeze();
            dc.DrawRectangle(brush, null, rect);
        }

        dc.DrawRectangle(null, ColorControlResources.Pen(this, "ColorControlBorderBrush", 1), rect);
        double x = Math.Clamp(Value / Maximum, 0, 1) * rect.Width;
        ColorControlResources.DrawRing(this, dc, new Point(x, rect.Height / 2));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        CaptureMouse();
        Update(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsMouseCaptured)
        {
            Update(e.GetPosition(this));
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        switch (e.Key)
        {
            case Key.Left or Key.Down: Value = Math.Clamp(Value - step, 0, Maximum); break;
            case Key.Right or Key.Up: Value = Math.Clamp(Value + step, 0, Maximum); break;
            case Key.Home: Value = 0; break;
            case Key.End: Value = Maximum; break;
            default: return;
        }

        e.Handled = true;
    }

    private void Update(Point p)
    {
        if (ActualWidth > 0)
        {
            Value = Math.Round(Math.Clamp(p.X / ActualWidth, 0, 1) * Maximum);
        }
    }
}

/// <summary>Shared drawing helpers for the color controls.</summary>
internal static class ColorControlResources
{
    public static Pen Pen(FrameworkElement owner, string brushKey, double thickness)
    {
        var pen = new Pen((Brush)owner.FindResource(brushKey), thickness);
        pen.Freeze();
        return pen;
    }

    /// <summary>A white ring with a dark outline, readable on any color.</summary>
    public static void DrawRing(FrameworkElement owner, DrawingContext dc, Point center)
    {
        double radius = (double)owner.FindResource("ColorThumbRadius");
        dc.DrawEllipse(null, Pen(owner, "ColorThumbOuterBrush", 3), center, radius, radius);
        dc.DrawEllipse(null, Pen(owner, "ColorThumbInnerBrush", 1.5), center, radius, radius);
        if (owner.IsKeyboardFocused)
        {
            dc.DrawEllipse(null, Pen(owner, "ColorThumbOuterBrush", 1), center, radius + 3, radius + 3);
        }
    }
}
