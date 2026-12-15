using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AnjScreen.Models;

/// <summary>An opaque 8-bit RGB color. Kept free of WPF types so the document model stays plain C#.</summary>
[JsonConverter(typeof(RgbColorJsonConverter))]
public readonly record struct RgbColor(byte R, byte G, byte B)
{
    public static readonly RgbColor Black = new(0, 0, 0);
    public static readonly RgbColor White = new(255, 255, 255);
    public static readonly RgbColor Red = new(0xE5, 0x39, 0x35);

    /// <summary>Formats as <c>#RRGGBB</c> (upper case).</summary>
    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";

    /// <summary>
    /// Parses <c>#RGB</c>, <c>#RRGGBB</c>, or the same without <c>#</c>, case-insensitively.
    /// Surrounding whitespace is ignored.
    /// </summary>
    public static bool TryParseHex(string? text, out RgbColor color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        ReadOnlySpan<char> s = text.AsSpan().Trim();
        if (s.Length > 0 && s[0] == '#')
        {
            s = s[1..];
        }

        if (s.Length == 3)
        {
            if (!TryHexDigit(s[0], out int r) || !TryHexDigit(s[1], out int g) || !TryHexDigit(s[2], out int b))
            {
                return false;
            }

            color = new RgbColor((byte)(r * 17), (byte)(g * 17), (byte)(b * 17));
            return true;
        }

        if (s.Length == 6 && uint.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint v))
        {
            color = new RgbColor((byte)(v >> 16), (byte)(v >> 8), (byte)v);
            return true;
        }

        return false;
    }

    private static bool TryHexDigit(char c, out int value)
    {
        value = c switch
        {
            >= '0' and <= '9' => c - '0',
            >= 'a' and <= 'f' => c - 'a' + 10,
            >= 'A' and <= 'F' => c - 'A' + 10,
            _ => -1,
        };
        return value >= 0;
    }

    public override string ToString() => ToHex();
}

/// <summary>Stores <see cref="RgbColor"/> as a readable <c>"#RRGGBB"</c> JSON string.</summary>
public sealed class RgbColorJsonConverter : JsonConverter<RgbColor>
{
    public override RgbColor Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        RgbColor.TryParseHex(reader.GetString(), out RgbColor c) ? c : throw new JsonException("Invalid color.");

    public override void Write(Utf8JsonWriter writer, RgbColor value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToHex());
}
