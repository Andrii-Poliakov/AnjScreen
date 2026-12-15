using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AnjScreen.Models;

/// <summary>
/// An 8-bit color with alpha, used by the color picker (history, favorites, alpha editing).
/// Screen samples are always opaque; alpha only comes from editing.
/// </summary>
[JsonConverter(typeof(ArgbColorJsonConverter))]
public readonly record struct ArgbColor(byte A, byte R, byte G, byte B)
{
    public static readonly ArgbColor Black = new(255, 0, 0, 0);
    public static readonly ArgbColor White = new(255, 255, 255, 255);

    public bool IsOpaque => A == 255;

    /// <summary>The color without its alpha.</summary>
    public RgbColor Rgb => new(R, G, B);

    public static ArgbColor FromRgb(RgbColor c, byte alpha = 255) => new(alpha, c.R, c.G, c.B);

    /// <summary>An opaque color converts to an <see cref="ArgbColor"/> without loss.</summary>
    public static implicit operator ArgbColor(RgbColor c) => FromRgb(c);

    public ArgbColor WithAlpha(byte alpha) => this with { A = alpha };

    /// <summary><c>#RRGGBB</c> when opaque, otherwise <c>#AARRGGBB</c> (the XAML order).</summary>
    public string ToHex() => IsOpaque ? Rgb.ToHex() : ToHexArgb();

    /// <summary><c>#AARRGGBB</c>, as XAML writes it.</summary>
    public string ToHexArgb() => $"#{A:X2}{R:X2}{G:X2}{B:X2}";

    /// <summary><c>#RRGGBBAA</c>, as CSS writes it.</summary>
    public string ToHexRgba() => $"#{R:X2}{G:X2}{B:X2}{A:X2}";

    /// <summary>
    /// Parses <c>#RGB</c>, <c>#RRGGBB</c> (opaque) and <c>#AARRGGBB</c> (alpha first, as in XAML),
    /// with or without <c>#</c>, case-insensitively. Surrounding whitespace is ignored.
    /// </summary>
    public static bool TryParseHex(string? text, out ArgbColor color)
    {
        color = default;
        if (RgbColor.TryParseHex(text, out RgbColor rgb))
        {
            color = FromRgb(rgb);
            return true;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        ReadOnlySpan<char> s = text.AsSpan().Trim();
        if (s.Length > 0 && s[0] == '#')
        {
            s = s[1..];
        }

        if (s.Length == 8 && uint.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint v))
        {
            color = new ArgbColor((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
            return true;
        }

        return false;
    }

    public override string ToString() => ToHex();
}

/// <summary>Stores <see cref="ArgbColor"/> as a readable <c>"#RRGGBB"</c> or <c>"#AARRGGBB"</c> JSON string.</summary>
public sealed class ArgbColorJsonConverter : JsonConverter<ArgbColor>
{
    public override ArgbColor Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        ArgbColor.TryParseHex(reader.GetString(), out ArgbColor c) ? c : throw new JsonException("Invalid color.");

    public override void Write(Utf8JsonWriter writer, ArgbColor value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToHex());
}
