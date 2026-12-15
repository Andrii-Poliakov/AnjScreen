namespace AnjScreen.Models;

/// <summary>Hue 0–360°, saturation and value 0–1.</summary>
public readonly record struct Hsv(double H, double S, double V);

/// <summary>Hue 0–360°, saturation and lightness 0–1.</summary>
public readonly record struct Hsl(double H, double S, double L);

/// <summary>Conversions between 8-bit RGB and HSV/HSL (both in sRGB, as CSS and most color pickers use them).</summary>
public static class ColorSpaces
{
    public static Hsv ToHsv(RgbColor c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;
        return new Hsv(Hue(r, g, b, max, delta), max == 0 ? 0 : delta / max, max);
    }

    public static Hsl ToHsl(RgbColor c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;
        double l = (max + min) / 2;
        double s = delta == 0 ? 0 : delta / (1 - Math.Abs((2 * l) - 1));
        return new Hsl(Hue(r, g, b, max, delta), Math.Clamp(s, 0, 1), l);
    }

    public static RgbColor FromHsv(Hsv hsv)
    {
        double s = Math.Clamp(hsv.S, 0, 1), v = Math.Clamp(hsv.V, 0, 1);
        double c = v * s;
        return FromChroma(hsv.H, c, v - c);
    }

    public static RgbColor FromHsl(Hsl hsl)
    {
        double s = Math.Clamp(hsl.S, 0, 1), l = Math.Clamp(hsl.L, 0, 1);
        double c = (1 - Math.Abs((2 * l) - 1)) * s;
        return FromChroma(hsl.H, c, l - (c / 2));
    }

    private static double Hue(double r, double g, double b, double max, double delta)
    {
        if (delta == 0)
        {
            return 0;
        }

        double h = max == r ? ((g - b) / delta) % 6 : max == g ? ((b - r) / delta) + 2 : ((r - g) / delta) + 4;
        h *= 60;
        return h < 0 ? h + 360 : h;
    }

    private static RgbColor FromChroma(double hue, double c, double m)
    {
        double h = ((hue % 360) + 360) % 360 / 60;
        double x = c * (1 - Math.Abs((h % 2) - 1));
        (double r, double g, double b) = (int)h switch
        {
            0 => (c, x, 0.0),
            1 => (x, c, 0.0),
            2 => (0.0, c, x),
            3 => (0.0, x, c),
            4 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return new RgbColor(ToByte(r + m), ToByte(g + m), ToByte(b + m));
    }

    private static byte ToByte(double unit) => (byte)Math.Clamp(Math.Round(unit * 255, MidpointRounding.AwayFromZero), 0, 255);
}

/// <summary>Color ramps for the "shades" rows.</summary>
public static class ColorShades
{
    /// <summary>
    /// <paramref name="count"/> colors from <paramref name="from"/> to <paramref name="to"/>, both included,
    /// evenly spaced in 8-bit sRGB (alpha too).
    /// </summary>
    public static IReadOnlyList<ArgbColor> Ramp(ArgbColor from, ArgbColor to, int count)
    {
        count = Math.Max(2, count);
        var result = new ArgbColor[count];
        for (int i = 0; i < count; i++)
        {
            double t = (double)i / (count - 1);
            result[i] = new ArgbColor(Lerp(from.A, to.A, t), Lerp(from.R, to.R, t), Lerp(from.G, to.G, t), Lerp(from.B, to.B, t));
        }

        return result;
    }

    private static byte Lerp(byte a, byte b, double t) => (byte)Math.Round(a + ((b - a) * t), MidpointRounding.AwayFromZero);
}
