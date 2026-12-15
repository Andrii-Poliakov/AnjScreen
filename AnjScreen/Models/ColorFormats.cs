using System.Globalization;

namespace AnjScreen.Models;

/// <summary>The plain-text color forms the picker copies.</summary>
public static class ColorFormats
{
    /// <summary>Every format, in the order the color window and Settings list them.</summary>
    public static IReadOnlyList<ColorCopyFormat> All { get; } =
    [
        ColorCopyFormat.Hex,
        ColorCopyFormat.HexArgb,
        ColorCopyFormat.HexRgba,
        ColorCopyFormat.Rgb,
        ColorCopyFormat.Rgba,
        ColorCopyFormat.Hsl,
        ColorCopyFormat.Hsla,
        ColorCopyFormat.Hsv,
        ColorCopyFormat.WinFormsRgbValues,
        ColorCopyFormat.CSharpWinForms,
        ColorCopyFormat.CSharpWpf,
        ColorCopyFormat.WpfName,
        ColorCopyFormat.WinFormsName,
        ColorCopyFormat.Float,
    ];

    /// <summary>The copy buttons shown when Settings has not chosen any.</summary>
    public static IReadOnlyList<ColorCopyFormat> DefaultVisible { get; } =
    [
        ColorCopyFormat.Hex,
        ColorCopyFormat.HexArgb,
        ColorCopyFormat.Rgb,
        ColorCopyFormat.Rgba,
        ColorCopyFormat.Hsl,
        ColorCopyFormat.CSharpWinForms,
        ColorCopyFormat.CSharpWpf,
    ];

    /// <summary>The color used for examples in Settings (#3366CC).</summary>
    public static ArgbColor Example { get; } = new(255, 51, 102, 204);

    /// <summary>
    /// For #3366CC: <c>#3366CC</c> · <c>#FF3366CC</c> · <c>#3366CCFF</c> · <c>rgb(51, 102, 204)</c> ·
    /// <c>rgba(51, 102, 204, 1)</c> · <c>hsl(220, 60%, 50%)</c> · <c>hsla(220, 60%, 50%, 1)</c> · <c>hsv(220, 75%, 80%)</c> ·
    /// <c>Color.FromArgb(51, 102, 204)</c> · <c>Color.FromRgb(51, 102, 204)</c> · <c>Colors.X</c> · <c>Color.X</c> ·
    /// <c>0.2f, 0.4f, 0.8f</c>. The C# forms switch to <c>Color.FromArgb(a, r, g, b)</c> when the color is translucent.
    /// Names are the nearest named color (see <see cref="NamedColors"/>).
    /// </summary>
    public static string Format(ArgbColor c, ColorCopyFormat format) => format switch
    {
        ColorCopyFormat.HexArgb => c.ToHexArgb(),
        ColorCopyFormat.HexRgba => c.ToHexRgba(),
        ColorCopyFormat.Rgb => Invariant($"rgb({c.R}, {c.G}, {c.B})"),
        ColorCopyFormat.Rgba => Invariant($"rgba({c.R}, {c.G}, {c.B}, {Unit(c.A, "0.##")})"),
        ColorCopyFormat.Hsl => HslText(c, alpha: false),
        ColorCopyFormat.Hsla => HslText(c, alpha: true),
        ColorCopyFormat.Hsv => HsvText(c),
        ColorCopyFormat.WinFormsRgbValues => Invariant($"{c.R}, {c.G}, {c.B}"),
        ColorCopyFormat.CSharpWinForms => c.IsOpaque
            ? Invariant($"Color.FromArgb({c.R}, {c.G}, {c.B})")
            : Invariant($"Color.FromArgb({c.A}, {c.R}, {c.G}, {c.B})"),
        ColorCopyFormat.CSharpWpf => c.IsOpaque
            ? Invariant($"Color.FromRgb({c.R}, {c.G}, {c.B})")
            : Invariant($"Color.FromArgb({c.A}, {c.R}, {c.G}, {c.B})"),
        ColorCopyFormat.WpfName => $"Colors.{NamedColors.Nearest(c.Rgb).Named.Name}",
        ColorCopyFormat.WinFormsName => $"Color.{NamedColors.Nearest(c.Rgb).Named.Name}",
        ColorCopyFormat.Float => c.IsOpaque
            ? Invariant($"{Unit(c.R, "0.###")}f, {Unit(c.G, "0.###")}f, {Unit(c.B, "0.###")}f")
            : Invariant($"{Unit(c.R, "0.###")}f, {Unit(c.G, "0.###")}f, {Unit(c.B, "0.###")}f, {Unit(c.A, "0.###")}f"),
        _ => c.Rgb.ToHex(),
    };

    /// <summary>Kept for callers with an opaque color.</summary>
    public static string Format(RgbColor c, ColorCopyFormat format) => Format(ArgbColor.FromRgb(c), format);

    /// <summary>Whether the text for this format is an approximation of <paramref name="c"/> (a name that is only the nearest).</summary>
    public static bool IsApproximate(ArgbColor c, ColorCopyFormat format) =>
        format is ColorCopyFormat.WpfName or ColorCopyFormat.WinFormsName && !NamedColors.Nearest(c.Rgb).IsExact;

    public static string DisplayName(ColorCopyFormat format) => format switch
    {
        ColorCopyFormat.HexArgb => "HEX ARGB",
        ColorCopyFormat.HexRgba => "HEX RGBA",
        ColorCopyFormat.Rgb => "RGB",
        ColorCopyFormat.Rgba => "RGBA",
        ColorCopyFormat.Hsl => "HSL",
        ColorCopyFormat.Hsla => "HSLA",
        ColorCopyFormat.Hsv => "HSV",
        ColorCopyFormat.WinFormsRgbValues => "C# WinForm",
        ColorCopyFormat.CSharpWinForms => "C# WinForms",
        ColorCopyFormat.CSharpWpf => "C# WPF",
        ColorCopyFormat.WpfName => "WPF name",
        ColorCopyFormat.WinFormsName => "WinForms name",
        ColorCopyFormat.Float => "Float 0–1",
        _ => "HEX",
    };

    /// <summary>A short note for Settings about what the format is for.</summary>
    public static string Description(ColorCopyFormat format) => format switch
    {
        ColorCopyFormat.HexArgb => "alpha first, as in XAML",
        ColorCopyFormat.HexRgba => "alpha last, as in CSS",
        ColorCopyFormat.Rgba or ColorCopyFormat.Hsla => "alpha from 0 to 1, as in CSS",
        ColorCopyFormat.Hsl => "CSS",
        ColorCopyFormat.Hsv => "hue, saturation, value",
        ColorCopyFormat.WinFormsRgbValues => "RGB values for the WinForms designer",
        ColorCopyFormat.CSharpWinForms => "System.Drawing; with alpha when translucent",
        ColorCopyFormat.CSharpWpf => "System.Windows.Media; FromArgb when translucent",
        ColorCopyFormat.WpfName or ColorCopyFormat.WinFormsName => "the nearest named color",
        ColorCopyFormat.Float => "channels from 0 to 1, e.g. for shaders",
        ColorCopyFormat.Rgb => "CSS",
        _ => "no alpha",
    };

    /// <summary>Parses one 0–255 channel typed by the user. Surrounding whitespace is ignored.</summary>
    public static bool TryParseChannel(string? text, out byte value)
    {
        value = 0;
        if (!TryParseInt(text, 0, 255, out int v))
        {
            return false;
        }

        value = (byte)v;
        return true;
    }

    /// <summary>Parses a whole number in [<paramref name="min"/>, <paramref name="max"/>]. A trailing <c>%</c> or <c>°</c> is allowed.</summary>
    public static bool TryParseInt(string? text, int min, int max, out int value)
    {
        value = 0;
        string? s = text?.Trim().TrimEnd('%', '°').TrimEnd();
        return int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= min && value <= max;
    }

    internal static int Degrees(double hue) => (int)Math.Round(hue, MidpointRounding.AwayFromZero) % 360;

    internal static int Percent(double unit) => (int)Math.Round(unit * 100, MidpointRounding.AwayFromZero);

    private static string HslText(ArgbColor c, bool alpha)
    {
        var hsl = ColorSpaces.ToHsl(c.Rgb);
        return alpha
            ? Invariant($"hsla({Degrees(hsl.H)}, {Percent(hsl.S)}%, {Percent(hsl.L)}%, {Unit(c.A, "0.##")})")
            : Invariant($"hsl({Degrees(hsl.H)}, {Percent(hsl.S)}%, {Percent(hsl.L)}%)");
    }

    private static string HsvText(ArgbColor c)
    {
        var hsv = ColorSpaces.ToHsv(c.Rgb);
        return Invariant($"hsv({Degrees(hsv.H)}, {Percent(hsv.S)}%, {Percent(hsv.V)}%)");
    }

    private static string Unit(byte channel, string format) => (channel / 255.0).ToString(format, CultureInfo.InvariantCulture);

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
