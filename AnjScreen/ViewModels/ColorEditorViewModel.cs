using System.ComponentModel;
using System.Globalization;
using AnjScreen.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AnjScreen.ViewModels;

/// <summary>One copyable text form of the edited color, e.g. <c>rgb(51, 102, 204)</c>.</summary>
public sealed partial class ColorFormatOptionViewModel(ColorCopyFormat format) : ObservableObject
{
    public ColorCopyFormat Format { get; } = format;

    public string Name { get; } = ColorFormats.DisplayName(format);

    [ObservableProperty]
    public partial string Text { get; set; } = string.Empty;

    /// <summary>True when the text only approximates the color (the nearest name).</summary>
    [ObservableProperty]
    public partial bool IsApproximate { get; set; }
}

/// <summary>
/// One typed field of the color editor (R, HEX, Hue…). Typing parses the text and, when it is valid, changes the color;
/// invalid text is flagged and the last valid color is kept. Fields the user is not typing in are rewritten.
/// </summary>
public sealed partial class ColorFieldViewModel : ObservableObject
{
    private readonly Func<string, bool> _apply;
    private bool _writing;

    internal ColorFieldViewModel(string label, string name, Func<string, bool> apply)
    {
        Label = label;
        Name = name;
        _apply = apply;
    }

    /// <summary>Short label shown next to the box ("R", "S").</summary>
    public string Label { get; }

    /// <summary>Accessible name ("Red value").</summary>
    public string Name { get; }

    [ObservableProperty]
    public partial string Text { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsInvalid { get; private set; }

    internal void Write(string text)
    {
        _writing = true;
        try
        {
            Text = text;
        }
        finally
        {
            _writing = false;
        }

        IsInvalid = false;
    }

    partial void OnTextChanged(string value)
    {
        if (!_writing)
        {
            IsInvalid = !_apply(value);
        }
    }
}

/// <summary>
/// Edits one color through a saturation/value area, hue and alpha bars, and HEX, RGBA, HSV and HSL fields.
/// Every input updates the others. HSV is kept as the master state so hue and saturation survive greys and black.
/// </summary>
public sealed partial class ColorEditorViewModel : ObservableObject
{
    private double _hue;
    private double _saturation;
    private double _value;

    public ColorEditorViewModel(ArgbColor color, bool allowsAlpha = true)
    {
        AllowsAlpha = allowsAlpha;
        Hex = new ColorFieldViewModel("HEX", "HEX color", TryApplyHex);
        Red = Channel("R", "Red value", (c, v) => c with { R = v });
        Green = Channel("G", "Green value", (c, v) => c with { G = v });
        Blue = Channel("B", "Blue value", (c, v) => c with { B = v });
        Alpha = Channel("A", "Alpha value", (c, v) => c with { A = v });
        Hue = Number("H", "Hue in degrees", 360, (n, field) => ApplyHsv(n, _saturation, _value, field));
        Saturation = Number("S", "HSV saturation percent", 100, (n, field) => ApplyHsv(_hue, n / 100.0, _value, field));
        Value = Number("V", "HSV value percent", 100, (n, field) => ApplyHsv(_hue, _saturation, n / 100.0, field));
        HslSaturation = Number("S", "HSL saturation percent", 100, (n, field) => ApplyHsl(n / 100.0, null, field));
        Lightness = Number("L", "HSL lightness percent", 100, (n, field) => ApplyHsl(null, n / 100.0, field));
        Fields = [Hex, Red, Green, Blue, Alpha, Hue, Saturation, Value, HslSaturation, Lightness];
        foreach (var field in Fields)
        {
            field.PropertyChanged += OnFieldPropertyChanged;
        }

        Formats = ColorFormats.All.Select(f => new ColorFormatOptionViewModel(f)).ToList();
        Original = Normalize(color);
        Apply(Original, null, null);
    }

    /// <summary>False in the color dialog (annotation colors are opaque): alpha controls are hidden and alpha stays 255.</summary>
    public bool AllowsAlpha { get; }

    /// <summary>The sampled (or starting) color, shown next to the edited one.</summary>
    [ObservableProperty]
    public partial ArgbColor Original { get; set; }

    /// <summary>The edited color: always the last valid input.</summary>
    [ObservableProperty]
    public partial ArgbColor Color { get; private set; }

    /// <summary>The nearest named color, e.g. "CornflowerBlue".</summary>
    [ObservableProperty]
    public partial string NearestName { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial ArgbColor NearestColor { get; private set; }

    [ObservableProperty]
    public partial bool NearestIsExact { get; private set; }

    public ColorFieldViewModel Hex { get; }

    public ColorFieldViewModel Red { get; }

    public ColorFieldViewModel Green { get; }

    public ColorFieldViewModel Blue { get; }

    public ColorFieldViewModel Alpha { get; }

    /// <summary>Shared by the HSV and HSL rows.</summary>
    public ColorFieldViewModel Hue { get; }

    public ColorFieldViewModel Saturation { get; }

    public ColorFieldViewModel Value { get; }

    public ColorFieldViewModel HslSaturation { get; }

    public ColorFieldViewModel Lightness { get; }

    public IReadOnlyList<ColorFieldViewModel> Fields { get; }

    /// <summary>Every copy format with its text for the current color.</summary>
    public IReadOnlyList<ColorFormatOptionViewModel> Formats { get; }

    public bool HasInvalidInput => Fields.Any(f => f.IsInvalid);

    /// <summary>The color without alpha (alpha bar gradient, area preview).</summary>
    public RgbColor OpaqueColor => Color.Rgb;

    // ----- Values for the visual controls -----

    /// <summary>Hue in degrees (0–360) for the hue bar and the area background.</summary>
    public double HueDegrees
    {
        get => _hue;
        set => ApplyHsv(value, _saturation, _value, null);
    }

    /// <summary>HSV saturation 0–1 (area X).</summary>
    public double AreaSaturation
    {
        get => _saturation;
        set => ApplyHsv(_hue, value, _value, null);
    }

    /// <summary>HSV value 0–1 (area Y, upside down).</summary>
    public double AreaValue
    {
        get => _value;
        set => ApplyHsv(_hue, _saturation, value, null);
    }

    /// <summary>Alpha 0–255 for the alpha bar.</summary>
    public double AlphaLevel
    {
        get => Color.A;
        set => Apply(Color with { A = (byte)Math.Clamp(Math.Round(value), 0, 255) }, (_hue, _saturation, _value), null);
    }

    /// <summary>Starts over from <paramref name="color"/>: it becomes both the original and the edited color.</summary>
    public void Reset(ArgbColor color)
    {
        Original = Normalize(color);
        Apply(Original, null, null);
    }

    /// <summary>Sets the edited color from code (a history swatch, a named color…).</summary>
    public void SetColor(ArgbColor color) => Apply(Normalize(color), null, null);

    public string FormatAs(ColorCopyFormat format) => ColorFormats.Format(Color, format);

    private ArgbColor Normalize(ArgbColor color) => AllowsAlpha ? color : color with { A = 255 };

    private ColorFieldViewModel Channel(string label, string name, Func<ArgbColor, byte, ArgbColor> with)
    {
        ColorFieldViewModel? field = null;
        field = new ColorFieldViewModel(label, name, text =>
        {
            if (!ColorFormats.TryParseChannel(text, out byte v))
            {
                return false;
            }

            Apply(Normalize(with(Color, v)), null, field!);
            return true;
        });
        return field;
    }

    private bool TryApplyHex(string text)
    {
        if (!ArgbColor.TryParseHex(text, out var color))
        {
            return false;
        }

        Apply(Normalize(color), null, Hex);
        return true;
    }

    private ColorFieldViewModel Number(string label, string name, int max, Action<int, ColorFieldViewModel> apply)
    {
        ColorFieldViewModel? field = null;
        field = new ColorFieldViewModel(label, name, text =>
        {
            if (!ColorFormats.TryParseInt(text, 0, max, out int n))
            {
                return false;
            }

            apply(n, field!);
            return true;
        });
        return field;
    }

    private void ApplyHsl(double? s, double? l, ColorFieldViewModel source)
    {
        var current = ColorSpaces.ToHsl(Color.Rgb);
        var rgb = ColorSpaces.FromHsl(new Hsl(_hue, s ?? current.S, l ?? current.L));
        Apply(ArgbColor.FromRgb(rgb, Color.A), null, source);
    }

    private void ApplyHsv(double h, double s, double v, ColorFieldViewModel? source)
    {
        h = Math.Clamp(h, 0, 360);
        s = Math.Clamp(s, 0, 1);
        v = Math.Clamp(v, 0, 1);
        Apply(ArgbColor.FromRgb(ColorSpaces.FromHsv(new Hsv(h, s, v)), Color.A), (h, s, v), source);
    }

    /// <summary>Makes <paramref name="color"/> current and rewrites every field except <paramref name="source"/>.</summary>
    private void Apply(ArgbColor color, (double H, double S, double V)? hsv, ColorFieldViewModel? source)
    {
        if (hsv is { } exact)
        {
            (_hue, _saturation, _value) = exact;
        }
        else
        {
            var derived = ColorSpaces.ToHsv(color.Rgb);
            if (derived.V > 0 && derived.S > 0)
            {
                _hue = derived.H; // greys have no hue: keep the last one
            }

            if (derived.V > 0)
            {
                _saturation = derived.S; // black has no saturation: keep the last one
            }

            _value = derived.V;
        }

        Color = color;
        var hsl = ColorSpaces.ToHsl(color.Rgb);
        Write(Hex, color.ToHex(), source);
        Write(Red, Text(color.R), source);
        Write(Green, Text(color.G), source);
        Write(Blue, Text(color.B), source);
        Write(Alpha, Text(color.A), source);
        Write(Hue, Text(ColorFormats.Degrees(_hue)), source);
        Write(Saturation, Text(ColorFormats.Percent(_saturation)), source);
        Write(Value, Text(ColorFormats.Percent(_value)), source);
        Write(HslSaturation, Text(ColorFormats.Percent(hsl.S)), source);
        Write(Lightness, Text(ColorFormats.Percent(hsl.L)), source);

        var nearest = NamedColors.Nearest(color.Rgb);
        NearestName = nearest.Named.Name;
        NearestColor = nearest.Named.Color;
        NearestIsExact = nearest.IsExact;
        foreach (var option in Formats)
        {
            option.Text = ColorFormats.Format(color, option.Format);
            option.IsApproximate = ColorFormats.IsApproximate(color, option.Format);
        }

        OnPropertyChanged(nameof(OpaqueColor));
        OnPropertyChanged(nameof(HueDegrees));
        OnPropertyChanged(nameof(AreaSaturation));
        OnPropertyChanged(nameof(AreaValue));
        OnPropertyChanged(nameof(AlphaLevel));
    }

    private static void Write(ColorFieldViewModel field, string text, ColorFieldViewModel? source)
    {
        if (!ReferenceEquals(field, source))
        {
            field.Write(text);
        }
    }

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    private void OnFieldPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ColorFieldViewModel.IsInvalid))
        {
            OnPropertyChanged(nameof(HasInvalidInput));
        }
    }
}
