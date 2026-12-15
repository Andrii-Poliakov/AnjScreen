namespace AnjScreen.Models;

/// <summary>A named color, e.g. <c>CornflowerBlue</c>.</summary>
public sealed record NamedColor(string Name, RgbColor Color)
{
    public string Hex => Color.ToHex();
}

/// <summary>The nearest named color to some color, and whether it matches exactly.</summary>
public sealed record NamedColorMatch(NamedColor Named, bool IsExact);

/// <summary>
/// The CSS/X11 named colors that both WPF (<c>System.Windows.Media.Colors</c>) and WinForms
/// (<c>System.Drawing.Color</c>) have, under the same names. <c>Transparent</c> is left out.
/// </summary>
public static class NamedColors
{
    public static IReadOnlyList<NamedColor> All { get; } =
    [
        new("AliceBlue", new RgbColor(0xF0, 0xF8, 0xFF)),
        new("AntiqueWhite", new RgbColor(0xFA, 0xEB, 0xD7)),
        new("Aqua", new RgbColor(0x00, 0xFF, 0xFF)),
        new("Aquamarine", new RgbColor(0x7F, 0xFF, 0xD4)),
        new("Azure", new RgbColor(0xF0, 0xFF, 0xFF)),
        new("Beige", new RgbColor(0xF5, 0xF5, 0xDC)),
        new("Bisque", new RgbColor(0xFF, 0xE4, 0xC4)),
        new("Black", new RgbColor(0x00, 0x00, 0x00)),
        new("BlanchedAlmond", new RgbColor(0xFF, 0xEB, 0xCD)),
        new("Blue", new RgbColor(0x00, 0x00, 0xFF)),
        new("BlueViolet", new RgbColor(0x8A, 0x2B, 0xE2)),
        new("Brown", new RgbColor(0xA5, 0x2A, 0x2A)),
        new("BurlyWood", new RgbColor(0xDE, 0xB8, 0x87)),
        new("CadetBlue", new RgbColor(0x5F, 0x9E, 0xA0)),
        new("Chartreuse", new RgbColor(0x7F, 0xFF, 0x00)),
        new("Chocolate", new RgbColor(0xD2, 0x69, 0x1E)),
        new("Coral", new RgbColor(0xFF, 0x7F, 0x50)),
        new("CornflowerBlue", new RgbColor(0x64, 0x95, 0xED)),
        new("Cornsilk", new RgbColor(0xFF, 0xF8, 0xDC)),
        new("Crimson", new RgbColor(0xDC, 0x14, 0x3C)),
        new("Cyan", new RgbColor(0x00, 0xFF, 0xFF)),
        new("DarkBlue", new RgbColor(0x00, 0x00, 0x8B)),
        new("DarkCyan", new RgbColor(0x00, 0x8B, 0x8B)),
        new("DarkGoldenrod", new RgbColor(0xB8, 0x86, 0x0B)),
        new("DarkGray", new RgbColor(0xA9, 0xA9, 0xA9)),
        new("DarkGreen", new RgbColor(0x00, 0x64, 0x00)),
        new("DarkKhaki", new RgbColor(0xBD, 0xB7, 0x6B)),
        new("DarkMagenta", new RgbColor(0x8B, 0x00, 0x8B)),
        new("DarkOliveGreen", new RgbColor(0x55, 0x6B, 0x2F)),
        new("DarkOrange", new RgbColor(0xFF, 0x8C, 0x00)),
        new("DarkOrchid", new RgbColor(0x99, 0x32, 0xCC)),
        new("DarkRed", new RgbColor(0x8B, 0x00, 0x00)),
        new("DarkSalmon", new RgbColor(0xE9, 0x96, 0x7A)),
        new("DarkSeaGreen", new RgbColor(0x8F, 0xBC, 0x8F)),
        new("DarkSlateBlue", new RgbColor(0x48, 0x3D, 0x8B)),
        new("DarkSlateGray", new RgbColor(0x2F, 0x4F, 0x4F)),
        new("DarkTurquoise", new RgbColor(0x00, 0xCE, 0xD1)),
        new("DarkViolet", new RgbColor(0x94, 0x00, 0xD3)),
        new("DeepPink", new RgbColor(0xFF, 0x14, 0x93)),
        new("DeepSkyBlue", new RgbColor(0x00, 0xBF, 0xFF)),
        new("DimGray", new RgbColor(0x69, 0x69, 0x69)),
        new("DodgerBlue", new RgbColor(0x1E, 0x90, 0xFF)),
        new("Firebrick", new RgbColor(0xB2, 0x22, 0x22)),
        new("FloralWhite", new RgbColor(0xFF, 0xFA, 0xF0)),
        new("ForestGreen", new RgbColor(0x22, 0x8B, 0x22)),
        new("Fuchsia", new RgbColor(0xFF, 0x00, 0xFF)),
        new("Gainsboro", new RgbColor(0xDC, 0xDC, 0xDC)),
        new("GhostWhite", new RgbColor(0xF8, 0xF8, 0xFF)),
        new("Gold", new RgbColor(0xFF, 0xD7, 0x00)),
        new("Goldenrod", new RgbColor(0xDA, 0xA5, 0x20)),
        new("Gray", new RgbColor(0x80, 0x80, 0x80)),
        new("Green", new RgbColor(0x00, 0x80, 0x00)),
        new("GreenYellow", new RgbColor(0xAD, 0xFF, 0x2F)),
        new("Honeydew", new RgbColor(0xF0, 0xFF, 0xF0)),
        new("HotPink", new RgbColor(0xFF, 0x69, 0xB4)),
        new("IndianRed", new RgbColor(0xCD, 0x5C, 0x5C)),
        new("Indigo", new RgbColor(0x4B, 0x00, 0x82)),
        new("Ivory", new RgbColor(0xFF, 0xFF, 0xF0)),
        new("Khaki", new RgbColor(0xF0, 0xE6, 0x8C)),
        new("Lavender", new RgbColor(0xE6, 0xE6, 0xFA)),
        new("LavenderBlush", new RgbColor(0xFF, 0xF0, 0xF5)),
        new("LawnGreen", new RgbColor(0x7C, 0xFC, 0x00)),
        new("LemonChiffon", new RgbColor(0xFF, 0xFA, 0xCD)),
        new("LightBlue", new RgbColor(0xAD, 0xD8, 0xE6)),
        new("LightCoral", new RgbColor(0xF0, 0x80, 0x80)),
        new("LightCyan", new RgbColor(0xE0, 0xFF, 0xFF)),
        new("LightGoldenrodYellow", new RgbColor(0xFA, 0xFA, 0xD2)),
        new("LightGray", new RgbColor(0xD3, 0xD3, 0xD3)),
        new("LightGreen", new RgbColor(0x90, 0xEE, 0x90)),
        new("LightPink", new RgbColor(0xFF, 0xB6, 0xC1)),
        new("LightSalmon", new RgbColor(0xFF, 0xA0, 0x7A)),
        new("LightSeaGreen", new RgbColor(0x20, 0xB2, 0xAA)),
        new("LightSkyBlue", new RgbColor(0x87, 0xCE, 0xFA)),
        new("LightSlateGray", new RgbColor(0x77, 0x88, 0x99)),
        new("LightSteelBlue", new RgbColor(0xB0, 0xC4, 0xDE)),
        new("LightYellow", new RgbColor(0xFF, 0xFF, 0xE0)),
        new("Lime", new RgbColor(0x00, 0xFF, 0x00)),
        new("LimeGreen", new RgbColor(0x32, 0xCD, 0x32)),
        new("Linen", new RgbColor(0xFA, 0xF0, 0xE6)),
        new("Magenta", new RgbColor(0xFF, 0x00, 0xFF)),
        new("Maroon", new RgbColor(0x80, 0x00, 0x00)),
        new("MediumAquamarine", new RgbColor(0x66, 0xCD, 0xAA)),
        new("MediumBlue", new RgbColor(0x00, 0x00, 0xCD)),
        new("MediumOrchid", new RgbColor(0xBA, 0x55, 0xD3)),
        new("MediumPurple", new RgbColor(0x93, 0x70, 0xDB)),
        new("MediumSeaGreen", new RgbColor(0x3C, 0xB3, 0x71)),
        new("MediumSlateBlue", new RgbColor(0x7B, 0x68, 0xEE)),
        new("MediumSpringGreen", new RgbColor(0x00, 0xFA, 0x9A)),
        new("MediumTurquoise", new RgbColor(0x48, 0xD1, 0xCC)),
        new("MediumVioletRed", new RgbColor(0xC7, 0x15, 0x85)),
        new("MidnightBlue", new RgbColor(0x19, 0x19, 0x70)),
        new("MintCream", new RgbColor(0xF5, 0xFF, 0xFA)),
        new("MistyRose", new RgbColor(0xFF, 0xE4, 0xE1)),
        new("Moccasin", new RgbColor(0xFF, 0xE4, 0xB5)),
        new("NavajoWhite", new RgbColor(0xFF, 0xDE, 0xAD)),
        new("Navy", new RgbColor(0x00, 0x00, 0x80)),
        new("OldLace", new RgbColor(0xFD, 0xF5, 0xE6)),
        new("Olive", new RgbColor(0x80, 0x80, 0x00)),
        new("OliveDrab", new RgbColor(0x6B, 0x8E, 0x23)),
        new("Orange", new RgbColor(0xFF, 0xA5, 0x00)),
        new("OrangeRed", new RgbColor(0xFF, 0x45, 0x00)),
        new("Orchid", new RgbColor(0xDA, 0x70, 0xD6)),
        new("PaleGoldenrod", new RgbColor(0xEE, 0xE8, 0xAA)),
        new("PaleGreen", new RgbColor(0x98, 0xFB, 0x98)),
        new("PaleTurquoise", new RgbColor(0xAF, 0xEE, 0xEE)),
        new("PaleVioletRed", new RgbColor(0xDB, 0x70, 0x93)),
        new("PapayaWhip", new RgbColor(0xFF, 0xEF, 0xD5)),
        new("PeachPuff", new RgbColor(0xFF, 0xDA, 0xB9)),
        new("Peru", new RgbColor(0xCD, 0x85, 0x3F)),
        new("Pink", new RgbColor(0xFF, 0xC0, 0xCB)),
        new("Plum", new RgbColor(0xDD, 0xA0, 0xDD)),
        new("PowderBlue", new RgbColor(0xB0, 0xE0, 0xE6)),
        new("Purple", new RgbColor(0x80, 0x00, 0x80)),
        new("Red", new RgbColor(0xFF, 0x00, 0x00)),
        new("RosyBrown", new RgbColor(0xBC, 0x8F, 0x8F)),
        new("RoyalBlue", new RgbColor(0x41, 0x69, 0xE1)),
        new("SaddleBrown", new RgbColor(0x8B, 0x45, 0x13)),
        new("Salmon", new RgbColor(0xFA, 0x80, 0x72)),
        new("SandyBrown", new RgbColor(0xF4, 0xA4, 0x60)),
        new("SeaGreen", new RgbColor(0x2E, 0x8B, 0x57)),
        new("SeaShell", new RgbColor(0xFF, 0xF5, 0xEE)),
        new("Sienna", new RgbColor(0xA0, 0x52, 0x2D)),
        new("Silver", new RgbColor(0xC0, 0xC0, 0xC0)),
        new("SkyBlue", new RgbColor(0x87, 0xCE, 0xEB)),
        new("SlateBlue", new RgbColor(0x6A, 0x5A, 0xCD)),
        new("SlateGray", new RgbColor(0x70, 0x80, 0x90)),
        new("Snow", new RgbColor(0xFF, 0xFA, 0xFA)),
        new("SpringGreen", new RgbColor(0x00, 0xFF, 0x7F)),
        new("SteelBlue", new RgbColor(0x46, 0x82, 0xB4)),
        new("Tan", new RgbColor(0xD2, 0xB4, 0x8C)),
        new("Teal", new RgbColor(0x00, 0x80, 0x80)),
        new("Thistle", new RgbColor(0xD8, 0xBF, 0xD8)),
        new("Tomato", new RgbColor(0xFF, 0x63, 0x47)),
        new("Turquoise", new RgbColor(0x40, 0xE0, 0xD0)),
        new("Violet", new RgbColor(0xEE, 0x82, 0xEE)),
        new("Wheat", new RgbColor(0xF5, 0xDE, 0xB3)),
        new("White", new RgbColor(0xFF, 0xFF, 0xFF)),
        new("WhiteSmoke", new RgbColor(0xF5, 0xF5, 0xF5)),
        new("Yellow", new RgbColor(0xFF, 0xFF, 0x00)),
        new("YellowGreen", new RgbColor(0x9A, 0xCD, 0x32)),
    ];

    /// <summary>
    /// The closest named color, by a perceptually weighted RGB distance ("redmean").
    /// Where two names share a value (Aqua/Cyan, Fuchsia/Magenta) the first in the list wins.
    /// </summary>
    public static NamedColorMatch Nearest(RgbColor color)
    {
        NamedColor best = All[0];
        double bestDistance = double.MaxValue;
        foreach (var named in All)
        {
            double d = Distance(color, named.Color);
            if (d < bestDistance)
            {
                best = named;
                bestDistance = d;
                if (d == 0)
                {
                    break;
                }
            }
        }

        return new NamedColorMatch(best, bestDistance == 0);
    }

    private static double Distance(RgbColor a, RgbColor b)
    {
        double rMean = (a.R + b.R) / 2.0;
        double dr = a.R - b.R, dg = a.G - b.G, db = a.B - b.B;
        return ((2 + (rMean / 256)) * dr * dr) + (4 * dg * dg) + ((2 + ((255 - rMean) / 256)) * db * db);
    }
}
