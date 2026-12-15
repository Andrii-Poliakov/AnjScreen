using System.Text.Json.Serialization;

namespace AnjScreen.Models;

[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 0x1,
    Control = 0x2,
    Shift = 0x4,
    Win = 0x8,
}

/// <summary>A global shortcut: modifier flags (Win32 <c>MOD_*</c> values) plus a Win32 virtual-key code.</summary>
public sealed record Hotkey(HotkeyModifiers Modifiers, uint VirtualKey)
{
    public const uint VkPrintScreen = 0x2C;

    public override string ToString()
    {
        var parts = new List<string>(5);
        if (Modifiers.HasFlag(HotkeyModifiers.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        parts.Add(KeyName(VirtualKey));
        return string.Join("+", parts);
    }

    /// <summary>
    /// Whether this combination is sensible as a global shortcut. Letters, digits, punctuation, Space and
    /// arrow keys need a modifier (otherwise ordinary typing would trigger it); PrtScn, Pause, Insert,
    /// Home/End/PgUp/PgDn and the function keys may stand alone. Win alone with a key is left to Windows.
    /// </summary>
    [JsonIgnore]
    public bool IsValid
    {
        get
        {
            if (VirtualKey is 0 or >= 0x10 and <= 0x12 or 0x5B or 0x5C or >= 0xA0 and <= 0xA5)
            {
                return false; // no key, or a modifier key on its own
            }

            bool standalone = VirtualKey is VkPrintScreen or 0x13 or 0x2D or >= 0x21 and <= 0x24 or >= 0x70 and <= 0x87;
            var nonWin = Modifiers & ~HotkeyModifiers.Win;
            return standalone || nonWin != HotkeyModifiers.None;
        }
    }

    private static string KeyName(uint vk) => vk switch
    {
        VkPrintScreen => "PrtScn",
        >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A => ((char)vk).ToString(),
        >= 0x70 and <= 0x87 => $"F{vk - 0x6F}",
        >= 0x60 and <= 0x69 => $"Num{vk - 0x60}",
        0x08 => "Backspace",
        0x09 => "Tab",
        0x0D => "Enter",
        0x13 => "Pause",
        0x1B => "Esc",
        0x20 => "Space",
        0x21 => "PgUp",
        0x22 => "PgDn",
        0x23 => "End",
        0x24 => "Home",
        0x25 => "Left",
        0x26 => "Up",
        0x27 => "Right",
        0x28 => "Down",
        0x2D => "Insert",
        0x2E => "Delete",
        0x6A => "Num*",
        0x6B => "Num+",
        0x6D => "Num-",
        0x6E => "Num.",
        0x6F => "Num/",
        0xBA => ";",
        0xBB => "=",
        0xBC => ",",
        0xBD => "-",
        0xBE => ".",
        0xBF => "/",
        0xC0 => "`",
        0xDB => "[",
        0xDC => "\\",
        0xDD => "]",
        0xDE => "'",
        _ => $"0x{vk:X2}",
    };
}

public enum HotkeyAction
{
    CaptureRegion,
    CaptureFullScreen,
    PickColor,
}

public enum ColorCopyFormat
{
    Hex,
    Rgb,
    CSharpWinForms,
    CSharpWpf,
    HexArgb,
    HexRgba,
    Rgba,
    Hsl,
    Hsla,
    Hsv,
    WpfName,
    WinFormsName,
    Float,
    WinFormsRgbValues,
}

public enum ImageFileFormat
{
    Png,
    Jpeg,
    Bmp,
}

public enum AppTheme
{
    System,
    Light,
    Dark,
}

/// <summary>Per-user preferences, stored as JSON in <c>%LOCALAPPDATA%\AnjScreen\settings.json</c>.</summary>
public sealed record AppSettings
{
    public string CaptureFolder { get; init; } = DefaultCaptureFolder;

    public Hotkey? CaptureRegionHotkey { get; init; } = new(HotkeyModifiers.None, Hotkey.VkPrintScreen);

    public Hotkey? CaptureFullScreenHotkey { get; init; } = new(HotkeyModifiers.Shift, Hotkey.VkPrintScreen);

    public Hotkey? PickColorHotkey { get; init; } = new(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x50); // P

    public RgbColor AnnotationColor { get; init; } = RgbColor.Red;

    public double AnnotationThickness { get; init; } = 4;

    public double FontSize { get; init; } = 20;

    public bool ShowMagnifier { get; init; } = true;

    public ImageFileFormat SaveAsFormat { get; init; } = ImageFileFormat.Png;

    public int JpegQuality { get; init; } = 90;

    public ColorCopyFormat ColorCopyFormat { get; init; } = ColorCopyFormat.Hex;

    public bool AutoCopyPickedColor { get; init; } = true;

    /// <summary>The copy buttons the color window shows, in <see cref="ColorFormats.All"/> order.</summary>
    public ValueList<ColorCopyFormat> VisibleColorFormats { get; init; } = new(ColorFormats.DefaultVisible);

    /// <summary>How many recent colors to keep (0 turns the history off).</summary>
    public int ColorHistoryLimit { get; init; } = DefaultColorHistoryLimit;

    /// <summary>How many colors each shades row has, both ends included.</summary>
    public int ShadeCount { get; init; } = DefaultShadeCount;

    public bool StartWithWindows { get; init; }

    public AppTheme Theme { get; init; } = AppTheme.System;

    public bool NotifyOnSave { get; init; }

    public const int DefaultColorHistoryLimit = 20;
    public const int MaxColorHistoryLimit = 100;
    public const int DefaultShadeCount = 8;
    public const int MinShadeCount = 3;
    public const int MaxShadeCount = 32;

    public static string DefaultCaptureFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "AnjScreen");

    /// <summary>Brings values from an older or hand-edited file into range.</summary>
    public AppSettings Normalized() => this with
    {
        VisibleColorFormats = VisibleColorFormats is { Count: > 0 } visible
            ? new(ColorFormats.All.Where(visible.Contains))
            : new(ColorFormats.DefaultVisible),
        ColorHistoryLimit = Math.Clamp(ColorHistoryLimit, 0, MaxColorHistoryLimit),
        ShadeCount = Math.Clamp(ShadeCount, MinShadeCount, MaxShadeCount),
    };

    public Hotkey? GetHotkey(HotkeyAction action) => action switch
    {
        HotkeyAction.CaptureRegion => CaptureRegionHotkey,
        HotkeyAction.CaptureFullScreen => CaptureFullScreenHotkey,
        HotkeyAction.PickColor => PickColorHotkey,
        _ => null,
    };
}
