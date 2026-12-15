using System.Reflection;
using System.Text.Json;
using AnjScreen.Models;
using AnjScreen.Services;
using AnjScreen.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace AnjScreen.Tests;

public class ColorFormatsWithAlphaTests
{
    private static readonly ArgbColor Opaque = new(255, 51, 102, 204);
    private static readonly ArgbColor Half = new(128, 51, 102, 204);

    [Theory]
    [InlineData(ColorCopyFormat.Hex, "#3366CC")]
    [InlineData(ColorCopyFormat.HexArgb, "#FF3366CC")]
    [InlineData(ColorCopyFormat.HexRgba, "#3366CCFF")]
    [InlineData(ColorCopyFormat.Rgb, "rgb(51, 102, 204)")]
    [InlineData(ColorCopyFormat.Rgba, "rgba(51, 102, 204, 1)")]
    [InlineData(ColorCopyFormat.Hsl, "hsl(220, 60%, 50%)")]
    [InlineData(ColorCopyFormat.Hsla, "hsla(220, 60%, 50%, 1)")]
    [InlineData(ColorCopyFormat.Hsv, "hsv(220, 75%, 80%)")]
    [InlineData(ColorCopyFormat.CSharpWinForms, "Color.FromArgb(51, 102, 204)")]
    [InlineData(ColorCopyFormat.CSharpWpf, "Color.FromRgb(51, 102, 204)")]
    [InlineData(ColorCopyFormat.Float, "0.2f, 0.4f, 0.8f")]
    public void Opaque_color_gives_the_exact_strings(ColorCopyFormat format, string expected)
    {
        Assert.Equal(expected, ColorFormats.Format(Opaque, format));
    }

    [Theory]
    [InlineData(ColorCopyFormat.Hex, "#3366CC")]
    [InlineData(ColorCopyFormat.HexArgb, "#803366CC")]
    [InlineData(ColorCopyFormat.HexRgba, "#3366CC80")]
    [InlineData(ColorCopyFormat.Rgba, "rgba(51, 102, 204, 0.5)")]
    [InlineData(ColorCopyFormat.Hsla, "hsla(220, 60%, 50%, 0.5)")]
    [InlineData(ColorCopyFormat.CSharpWinForms, "Color.FromArgb(128, 51, 102, 204)")]
    [InlineData(ColorCopyFormat.CSharpWpf, "Color.FromArgb(128, 51, 102, 204)")]
    [InlineData(ColorCopyFormat.Float, "0.2f, 0.4f, 0.8f, 0.502f")]
    public void Translucent_color_includes_alpha(ColorCopyFormat format, string expected)
    {
        Assert.Equal(expected, ColorFormats.Format(Half, format));
    }

    [Fact]
    public void WinForms_designer_copies_only_three_comma_separated_channels()
    {
        var color = new ArgbColor(255, 51, 120, 204);
        Assert.Equal("51, 120, 204", ColorFormats.Format(color, ColorCopyFormat.WinFormsRgbValues));
        Assert.Equal("51, 120, 204", ColorFormats.Format(color.WithAlpha(80), ColorCopyFormat.WinFormsRgbValues));
    }

    [Fact]
    public void Names_are_exact_or_marked_as_nearest()
    {
        var cornflower = new ArgbColor(255, 0x64, 0x95, 0xED);
        Assert.Equal("Colors.CornflowerBlue", ColorFormats.Format(cornflower, ColorCopyFormat.WpfName));
        Assert.Equal("Color.CornflowerBlue", ColorFormats.Format(cornflower, ColorCopyFormat.WinFormsName));
        Assert.False(ColorFormats.IsApproximate(cornflower, ColorCopyFormat.WpfName));

        Assert.StartsWith("Colors.", ColorFormats.Format(Opaque, ColorCopyFormat.WpfName));
        Assert.True(ColorFormats.IsApproximate(Opaque, ColorCopyFormat.WpfName));
        Assert.False(ColorFormats.IsApproximate(Opaque, ColorCopyFormat.Hex));
    }

    [Fact]
    public void Every_format_has_a_name_and_is_listed_once()
    {
        var values = Enum.GetValues<ColorCopyFormat>();
        Assert.Equal(values.Length, ColorFormats.All.Count);
        Assert.Equal(values.OrderBy(v => v), ColorFormats.All.Distinct().OrderBy(v => v));
        Assert.All(values, v => Assert.False(string.IsNullOrWhiteSpace(ColorFormats.DisplayName(v))));
        Assert.Equal(values.Length, values.Select(ColorFormats.DisplayName).Distinct().Count());
    }

    [Fact]
    public void Percent_and_degree_fields_accept_a_unit_sign()
    {
        Assert.True(ColorFormats.TryParseInt(" 75% ", 0, 100, out int s));
        Assert.Equal(75, s);
        Assert.True(ColorFormats.TryParseInt("220°", 0, 360, out int h));
        Assert.Equal(220, h);
        Assert.False(ColorFormats.TryParseInt("101", 0, 100, out _));
        Assert.False(ColorFormats.TryParseInt("-1", 0, 100, out _));
    }
}

public class ArgbColorTests
{
    [Theory]
    [InlineData("#803366CC", 128, 51, 102, 204)]
    [InlineData("803366cc", 128, 51, 102, 204)]
    [InlineData("#3366CC", 255, 51, 102, 204)]
    [InlineData("#f80", 255, 255, 136, 0)]
    public void Parses_hex_with_and_without_alpha(string text, int a, int r, int g, int b)
    {
        Assert.True(ArgbColor.TryParseHex(text, out var c));
        Assert.Equal(new ArgbColor((byte)a, (byte)r, (byte)g, (byte)b), c);
    }

    [Theory]
    [InlineData("#12345")]
    [InlineData("#1234567")]
    [InlineData("#GG3366CC")]
    [InlineData("")]
    [InlineData(null)]
    public void Rejects_bad_hex(string? text)
    {
        Assert.False(ArgbColor.TryParseHex(text, out _));
    }

    [Fact]
    public void Hex_is_short_when_opaque_and_json_round_trips()
    {
        Assert.Equal("#3366CC", new ArgbColor(255, 51, 102, 204).ToHex());
        Assert.Equal("#803366CC", new ArgbColor(128, 51, 102, 204).ToHex());

        var list = new List<ArgbColor> { new(128, 1, 2, 3), new(255, 4, 5, 6) };
        string json = JsonSerializer.Serialize(list);
        Assert.Equal("[\"#80010203\",\"#040506\"]", json);
        Assert.Equal(list, JsonSerializer.Deserialize<List<ArgbColor>>(json));
    }

    [Fact]
    public void An_opaque_rgb_color_converts_without_loss()
    {
        ArgbColor c = new RgbColor(1, 2, 3);
        Assert.Equal(new ArgbColor(255, 1, 2, 3), c);
        Assert.Equal(new RgbColor(1, 2, 3), c.Rgb);
    }
}

public class ColorSpacesTests
{
    [Fact]
    public void Converts_the_sample_color()
    {
        var hsv = ColorSpaces.ToHsv(new RgbColor(51, 102, 204));
        Assert.Equal(220, hsv.H, 3);
        Assert.Equal(0.75, hsv.S, 3);
        Assert.Equal(0.8, hsv.V, 3);

        var hsl = ColorSpaces.ToHsl(new RgbColor(51, 102, 204));
        Assert.Equal(220, hsl.H, 3);
        Assert.Equal(0.6, hsl.S, 3);
        Assert.Equal(0.5, hsl.L, 3);
    }

    [Theory]
    [InlineData(255, 0, 0, 0)]
    [InlineData(0, 255, 0, 120)]
    [InlineData(0, 0, 255, 240)]
    [InlineData(255, 0, 255, 300)]
    public void Primary_hues(int r, int g, int b, double hue)
    {
        Assert.Equal(hue, ColorSpaces.ToHsv(new RgbColor((byte)r, (byte)g, (byte)b)).H, 3);
    }

    [Fact]
    public void Hsv_and_hsl_round_trip_every_sampled_color()
    {
        for (int r = 0; r <= 255; r += 15)
        {
            for (int g = 0; g <= 255; g += 15)
            {
                for (int b = 0; b <= 255; b += 15)
                {
                    var c = new RgbColor((byte)r, (byte)g, (byte)b);
                    Assert.Equal(c, ColorSpaces.FromHsv(ColorSpaces.ToHsv(c)));
                    Assert.Equal(c, ColorSpaces.FromHsl(ColorSpaces.ToHsl(c)));
                }
            }
        }
    }

    [Fact]
    public void Shades_run_from_the_color_to_the_target_both_included()
    {
        var ramp = ColorShades.Ramp(new ArgbColor(255, 51, 102, 204), ArgbColor.Black, 5);
        Assert.Equal(5, ramp.Count);
        Assert.Equal(new ArgbColor(255, 51, 102, 204), ramp[0]);
        Assert.Equal(new ArgbColor(255, 26, 51, 102), ramp[2]);
        Assert.Equal(ArgbColor.Black, ramp[4]);

        Assert.Equal(2, ColorShades.Ramp(ArgbColor.White, ArgbColor.Black, 1).Count);
        var alpha = ColorShades.Ramp(new ArgbColor(0, 0, 0, 0), new ArgbColor(255, 0, 0, 0), 3);
        Assert.Equal(128, alpha[1].A);
    }
}

public class NamedColorsTests
{
    [Fact]
    public void Matches_the_wpf_named_colors_except_transparent()
    {
        var wpf = typeof(System.Windows.Media.Colors)
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.Name != "Transparent")
            .ToDictionary(p => p.Name, p => (System.Windows.Media.Color)p.GetValue(null)!);

        Assert.Equal(wpf.Count, NamedColors.All.Count);
        foreach (var named in NamedColors.All)
        {
            var c = wpf[named.Name];
            Assert.Equal(new RgbColor(c.R, c.G, c.B), named.Color);
        }
    }

    [Fact]
    public void Nearest_is_exact_for_every_named_color()
    {
        foreach (var named in NamedColors.All)
        {
            var match = NamedColors.Nearest(named.Color);
            Assert.True(match.IsExact);
            Assert.Equal(named.Color, match.Named.Color);
        }
    }

    [Fact]
    public void Nearest_finds_a_close_name()
    {
        var match = NamedColors.Nearest(new RgbColor(250, 2, 3));
        Assert.Equal("Red", match.Named.Name);
        Assert.False(match.IsExact);
    }
}

public class ColorEditorViewModelTests
{
    [Fact]
    public void Starts_with_all_fields_filled()
    {
        var vm = new ColorEditorViewModel(new RgbColor(51, 102, 204));
        Assert.Equal("#3366CC", vm.Hex.Text);
        Assert.Equal(("51", "102", "204", "255"), (vm.Red.Text, vm.Green.Text, vm.Blue.Text, vm.Alpha.Text));
        Assert.Equal(("220", "75", "80"), (vm.Hue.Text, vm.Saturation.Text, vm.Value.Text));
        Assert.Equal(("60", "50"), (vm.HslSaturation.Text, vm.Lightness.Text));
        Assert.Equal(220, vm.HueDegrees, 3);
        Assert.Equal(255, vm.AlphaLevel);
        Assert.Equal("Color.FromArgb(51, 102, 204)", vm.Formats.Single(f => f.Format == ColorCopyFormat.CSharpWinForms).Text);
        Assert.False(vm.HasInvalidInput);
    }

    [Fact]
    public void Changing_blue_to_zero_updates_hex_and_copy_strings()
    {
        var vm = new ColorEditorViewModel(new RgbColor(51, 102, 204));
        vm.Blue.Text = "0";
        Assert.Equal(new RgbColor(51, 102, 0), vm.Color);
        Assert.Equal("#336600", vm.Hex.Text);
        Assert.Equal("rgb(51, 102, 0)", vm.FormatAs(ColorCopyFormat.Rgb));
        Assert.Equal("rgb(51, 102, 0)", vm.Formats.Single(f => f.Format == ColorCopyFormat.Rgb).Text);
        Assert.Equal(new RgbColor(51, 102, 204), vm.Original);
    }

    [Fact]
    public void Hex_input_updates_the_other_fields_but_not_itself()
    {
        var vm = new ColorEditorViewModel(RgbColor.Black);
        vm.Hex.Text = "f80";
        Assert.Equal(new RgbColor(255, 136, 0), vm.Color);
        Assert.Equal(("255", "136", "0"), (vm.Red.Text, vm.Green.Text, vm.Blue.Text));
        Assert.Equal("f80", vm.Hex.Text);
    }

    [Fact]
    public void Invalid_input_is_flagged_and_last_valid_color_is_kept()
    {
        var vm = new ColorEditorViewModel(new RgbColor(51, 102, 204));
        vm.Hex.Text = "#33GG";
        Assert.True(vm.Hex.IsInvalid);
        Assert.True(vm.HasInvalidInput);
        Assert.Equal(new RgbColor(51, 102, 204), vm.Color);

        vm.Green.Text = "300";
        vm.Hue.Text = "361";
        Assert.True(vm.Green.IsInvalid);
        Assert.True(vm.Hue.IsInvalid);
        Assert.Equal(new RgbColor(51, 102, 204), vm.Color);

        vm.HueDegrees = 220; // a move of the hue bar rewrites every field and clears the errors
        Assert.False(vm.HasInvalidInput);
        Assert.Equal("#3366CC", vm.Hex.Text);
        Assert.Equal("102", vm.Green.Text);
    }

    [Fact]
    public void Alpha_can_be_typed_dragged_or_given_in_hex()
    {
        var vm = new ColorEditorViewModel(new RgbColor(51, 102, 204));
        vm.Alpha.Text = "128";
        Assert.Equal(new ArgbColor(128, 51, 102, 204), vm.Color);
        Assert.Equal("#803366CC", vm.Hex.Text);
        Assert.Equal("rgba(51, 102, 204, 0.5)", vm.FormatAs(ColorCopyFormat.Rgba));

        vm.AlphaLevel = 64;
        Assert.Equal("64", vm.Alpha.Text);

        vm.Hex.Text = "#FF000000";
        Assert.Equal(ArgbColor.Black, vm.Color);
        Assert.Equal("255", vm.Alpha.Text);
    }

    [Fact]
    public void The_dialog_keeps_colors_opaque()
    {
        var vm = new ColorEditorViewModel(new ArgbColor(128, 51, 102, 204), allowsAlpha: false);
        Assert.False(vm.AllowsAlpha);
        Assert.Equal(255, vm.Color.A);

        vm.Hex.Text = "#803366CC";
        Assert.Equal(new ArgbColor(255, 51, 102, 204), vm.Color);

        vm.SetColor(new ArgbColor(10, 1, 2, 3));
        Assert.Equal(new ArgbColor(255, 1, 2, 3), vm.Color);
    }

    [Fact]
    public void The_area_sets_saturation_and_value_and_keeps_the_hue_through_greys()
    {
        var vm = new ColorEditorViewModel(RgbColor.White);
        vm.HueDegrees = 200;
        vm.AreaSaturation = 1;
        vm.AreaValue = 1;
        Assert.Equal(new RgbColor(0, 170, 255), vm.Color.Rgb);

        vm.AreaSaturation = 0; // grey: no hue in the color itself
        Assert.Equal(new RgbColor(255, 255, 255), vm.Color.Rgb);
        Assert.Equal(200, vm.HueDegrees, 3);
        Assert.Equal("200", vm.Hue.Text);

        vm.AreaSaturation = 0.5;
        vm.AreaValue = 0; // black: no saturation either
        vm.AreaValue = 1;
        Assert.Equal(0.5, vm.AreaSaturation, 3);
        Assert.Equal(200, vm.HueDegrees, 3);
    }

    [Fact]
    public void Hsv_and_hsl_fields_change_the_color()
    {
        var vm = new ColorEditorViewModel(new RgbColor(51, 102, 204));
        vm.Hue.Text = "0";
        Assert.Equal(new RgbColor(204, 51, 51), vm.Color.Rgb);
        Assert.Equal("0", vm.Hue.Text);

        vm.Hue.Text = "220";
        vm.Lightness.Text = "30";
        Assert.Equal(new RgbColor(31, 61, 122), vm.Color.Rgb);
        Assert.Equal("30", vm.Lightness.Text);

        vm.Value.Text = "100";
        Assert.Equal("100", vm.Value.Text);
        Assert.Equal(1, vm.AreaValue, 3);
    }

    [Fact]
    public void Shows_the_nearest_name()
    {
        var vm = new ColorEditorViewModel(new RgbColor(0x64, 0x95, 0xED));
        Assert.Equal("CornflowerBlue", vm.NearestName);
        Assert.True(vm.NearestIsExact);

        vm.Red.Text = "99";
        Assert.False(vm.NearestIsExact);
        Assert.True(vm.Formats.Single(f => f.Format == ColorCopyFormat.WpfName).IsApproximate);
    }

    [Fact]
    public void Reset_replaces_original_and_edited_color()
    {
        var vm = new ColorEditorViewModel(RgbColor.Black);
        vm.Hex.Text = "#123456";
        vm.Reset(RgbColor.White);
        Assert.Equal(RgbColor.White, vm.Original);
        Assert.Equal(RgbColor.White, vm.Color);
        Assert.Equal("#FFFFFF", vm.Hex.Text);
    }
}

public class ColorLibraryTests
{
    private static (ColorLibrary Library, FakeSettings Settings, string File) Create(TempFolder temp, int limit = 3)
    {
        var settings = new FakeSettings(temp.Path);
        settings.SaveAsync(settings.Current with { ColorHistoryLimit = limit }).GetAwaiter().GetResult();
        string file = Path.Combine(temp.Path, "colors.json");
        return (new ColorLibrary(settings, NullLogger<ColorLibrary>.Instance, file), settings, file);
    }

    private static ArgbColor C(byte n) => new(255, n, n, n);

    [Fact]
    public void History_is_newest_first_without_duplicates_and_trimmed()
    {
        using var temp = new TempFolder();
        var (library, _, _) = Create(temp);
        int changes = 0;
        library.Changed += (_, _) => changes++;

        library.AddToHistory(C(1));
        library.AddToHistory(C(2));
        library.AddToHistory(C(3));
        library.AddToHistory(C(1)); // moves to the front
        Assert.Equal([C(1), C(3), C(2)], library.History);

        library.AddToHistory(C(4));
        Assert.Equal([C(4), C(1), C(3)], library.History);

        library.AddToHistory(C(4)); // already first: nothing changes
        Assert.Equal(5, changes);

        library.RemoveFromHistory(C(1));
        Assert.Equal([C(4), C(3)], library.History);
        library.ClearHistory();
        Assert.Empty(library.History);
    }

    [Fact]
    public async Task Lowering_the_limit_in_settings_trims_and_zero_turns_it_off()
    {
        using var temp = new TempFolder();
        var (library, settings, _) = Create(temp, limit: 5);
        for (byte i = 1; i <= 5; i++)
        {
            library.AddToHistory(C(i));
        }

        await settings.SaveAsync(settings.Current with { ColorHistoryLimit = 2 });
        Assert.Equal([C(5), C(4)], library.History);

        await settings.SaveAsync(settings.Current with { ColorHistoryLimit = 0 });
        Assert.Empty(library.History);
        library.AddToHistory(C(9));
        Assert.Empty(library.History);
    }

    [Fact]
    public void Favorites_have_no_duplicates()
    {
        using var temp = new TempFolder();
        var (library, _, _) = Create(temp);
        library.AddFavorite(C(1));
        library.AddFavorite(C(2));
        library.AddFavorite(C(1));
        Assert.Equal([C(1), C(2)], library.Favorites);
        Assert.True(library.IsFavorite(C(2)));

        library.RemoveFavorite(C(2));
        Assert.False(library.IsFavorite(C(2)));
        Assert.Equal([C(1)], library.Favorites);
    }

    [Fact]
    public async Task Everything_is_kept_after_a_restart()
    {
        using var temp = new TempFolder();
        var (library, settings, file) = Create(temp);
        library.AddToHistory(new ArgbColor(128, 51, 102, 204));
        library.AddFavorite(C(7));
        library.SetShadeTarget(new ArgbColor(255, 1, 2, 3));
        await library.FlushAsync();
        Assert.True(File.Exists(file));

        var reloaded = new ColorLibrary(settings, NullLogger<ColorLibrary>.Instance, file);
        await reloaded.LoadAsync();
        Assert.Equal([new ArgbColor(128, 51, 102, 204)], reloaded.History);
        Assert.Equal([C(7)], reloaded.Favorites);
        Assert.Equal(new ArgbColor(255, 1, 2, 3), reloaded.ShadeTarget);
    }

    [Fact]
    public async Task A_broken_file_starts_empty()
    {
        using var temp = new TempFolder();
        var (_, settings, file) = Create(temp);
        await File.WriteAllTextAsync(file, "{ not json", TestContext.Current.CancellationToken);

        var library = new ColorLibrary(settings, NullLogger<ColorLibrary>.Instance, file);
        await library.LoadAsync();
        Assert.Empty(library.History);
        Assert.Empty(library.Favorites);
        Assert.Equal(ColorLibrary.DefaultShadeTarget, library.ShadeTarget);
    }
}

public class ColorWindowTests
{
    private static (ColorViewModel Vm, FakeSettings Settings, ColorLibrary Library, FakeClipboard Clipboard) Create(
        TempFolder temp, ColorWindowMode mode = ColorWindowMode.Picker, Func<ArgbColor, ArgbColor?>? choose = null,
        Func<Task<RgbColor?>>? pickShadeColor = null)
    {
        var settings = new FakeSettings(temp.Path);
        var library = new ColorLibrary(settings, NullLogger<ColorLibrary>.Instance, Path.Combine(temp.Path, "colors.json"));
        var clipboard = new FakeClipboard();
        var vm = new ColorViewModel(new ArgbColor(255, 51, 102, 204), mode, clipboard, settings, library, choose, pickShadeColor);
        return (vm, settings, library, clipboard);
    }

    [Fact]
    public async Task Copy_buttons_follow_settings()
    {
        using var temp = new TempFolder();
        var (vm, settings, _, _) = Create(temp);
        Assert.Equal(ColorFormats.DefaultVisible, vm.CopyFormats.Select(f => f.Format));

        await settings.SaveAsync(settings.Current with { VisibleColorFormats = [ColorCopyFormat.Hsv, ColorCopyFormat.Hex] });
        Assert.Equal([ColorCopyFormat.Hex, ColorCopyFormat.Hsv], vm.CopyFormats.Select(f => f.Format)); // display order
    }

    [Fact]
    public async Task Copying_adds_the_color_to_recent_colors()
    {
        using var temp = new TempFolder();
        var (vm, _, library, clipboard) = Create(temp);
        vm.Editor.Alpha.Text = "128";
        await vm.CopyAsync(ColorCopyFormat.HexArgb);
        Assert.Equal(["#803366CC"], clipboard.Texts);
        Assert.Equal([new ArgbColor(128, 51, 102, 204)], library.History);
        Assert.Equal(library.History, vm.History);
        Assert.True(vm.HasHistory);
        Assert.Equal("Copied #803366CC", vm.StatusMessage);
    }

    [Fact]
    public async Task Copying_the_nearest_swatch_uses_its_named_value_and_keeps_the_edit()
    {
        using var temp = new TempFolder();
        var (vm, settings, _, clipboard) = Create(temp);
        await settings.SaveAsync(settings.Current with { ColorCopyFormat = ColorCopyFormat.Rgb });
        vm.Editor.Hex.Text = "#806494ED";

        Assert.Equal("CornflowerBlue", vm.Editor.NearestName);
        Assert.False(vm.Editor.NearestIsExact);
        Assert.Equal("#6495ED", vm.Editor.NearestColor.ToHex());
        await vm.CopyColorCommand.ExecuteAsync(vm.Editor.NearestColor);
        Assert.Equal(["rgb(100, 149, 237)"], clipboard.Texts);
        Assert.Equal("#806494ED", vm.Editor.Color.ToHex());
    }

    [Fact]
    public async Task A_shade_can_still_be_copied_in_the_preferred_format()
    {
        using var temp = new TempFolder();
        var (vm, settings, _, clipboard) = Create(temp);
        await settings.SaveAsync(settings.Current with { ColorCopyFormat = ColorCopyFormat.Rgb });
        await vm.CopyColorCommand.ExecuteAsync(vm.ShadesToBlack[^1]);
        Assert.Equal(["rgb(0, 0, 0)"], clipboard.Texts);
    }

    [Fact]
    public async Task Selecting_a_shade_from_a_full_row_updates_the_editor_and_ramps()
    {
        using var temp = new TempFolder();
        var (vm, settings, _, clipboard) = Create(temp);
        await settings.SaveAsync(settings.Current with { ShadeCount = 32 });
        vm.Editor.Alpha.Text = "128";
        var original = vm.Editor.Original;
        Assert.Equal(32, vm.ShadesToWhite.Count);
        var shade = vm.ShadesToWhite[20];
        vm.UseColorCommand.Execute(shade);
        Assert.Equal(shade, vm.Editor.Color);
        Assert.Equal(original, vm.Editor.Original);
        Assert.Equal(shade, vm.ShadesToBlack[0]);
        Assert.Equal(128, shade.A);
        Assert.Empty(clipboard.Texts);
    }

    [Fact]
    public void Named_color_sort_applies_to_the_current_filter()
    {
        using var temp = new TempFolder();
        var (vm, _, _, _) = Create(temp);
        vm.NamedFilter = "corn";
        vm.NamedOrder = NamedColorOrder.Hue;
        Assert.Equal(["Cornsilk", "CornflowerBlue"], vm.NamedColorList.Select(c => c.Name));
        vm.NamedOrder = NamedColorOrder.Alphabetical;
        Assert.Equal(["CornflowerBlue", "Cornsilk"], vm.NamedColorList.Select(c => c.Name));
    }

    [Fact]
    public async Task Shades_have_the_count_from_settings_and_follow_the_edited_color()
    {
        using var temp = new TempFolder();
        var (vm, settings, library, _) = Create(temp);
        var start = new ArgbColor(255, 51, 102, 204);
        Assert.Equal(AppSettings.DefaultShadeCount, vm.ShadesToBlack.Count);
        Assert.Equal(start, vm.ShadesToWhite[0]);
        Assert.Equal(ArgbColor.White, vm.ShadesToWhite[^1]);
        Assert.Equal(ColorLibrary.DefaultShadeTarget, vm.ShadesToTarget[^1]);

        await settings.SaveAsync(settings.Current with { ShadeCount = 4 });
        Assert.Equal(4, vm.ShadesToTarget.Count);

        library.SetShadeTarget(new ArgbColor(255, 255, 0, 0));
        Assert.Equal(new ArgbColor(255, 255, 0, 0), vm.ShadeTarget);
        Assert.Equal(new ArgbColor(255, 255, 0, 0), vm.ShadesToTarget[^1]);

        vm.Editor.Red.Text = "0";
        Assert.Equal(new ArgbColor(255, 0, 102, 204), vm.ShadesToBlack[0]);
    }

    [Fact]
    public void The_shades_target_can_be_chosen_in_the_color_dialog()
    {
        using var temp = new TempFolder();
        ArgbColor? asked = null;
        var (vm, _, library, _) = Create(temp, choose: c =>
        {
            asked = c;
            return new ArgbColor(255, 9, 9, 9);
        });

        vm.ChooseShadeTargetCommand.Execute(null);
        Assert.Equal(ColorLibrary.DefaultShadeTarget, asked);
        Assert.Equal(new ArgbColor(255, 9, 9, 9), library.ShadeTarget);
    }

    [Fact]
    public async Task Shade_eyedropper_changes_only_the_ramp_target_and_preserves_it_on_cancel()
    {
        using var temp = new TempFolder();
        RgbColor? sample = new RgbColor(17, 34, 51);
        var (vm, _, library, clipboard) = Create(temp, pickShadeColor: () => Task.FromResult(sample));
        var original = vm.Editor.Original;
        vm.Editor.Red.Text = "0";
        var edited = vm.Editor.Color;
        var expected = ArgbColor.FromRgb(sample.Value);

        await vm.PickShadeTargetCommand.ExecuteAsync(null);
        Assert.Equal(expected, library.ShadeTarget);
        sample = null;
        await vm.PickShadeTargetCommand.ExecuteAsync(null);

        Assert.Equal(expected, vm.ShadesToTarget[^1]);
        Assert.Equal(edited, vm.ShadesToTarget[0]);
        Assert.Equal(edited, vm.Editor.Color);
        Assert.Equal(original, vm.Editor.Original);
        Assert.Empty(library.History);
        Assert.Empty(clipboard.Texts);
    }

    [Fact]
    public void The_star_toggles_the_edited_color_as_a_favorite()
    {
        using var temp = new TempFolder();
        var (vm, _, library, _) = Create(temp);
        Assert.False(vm.IsFavorite);

        vm.ToggleFavoriteCommand.Execute(null);
        Assert.True(vm.IsFavorite);
        Assert.Equal([new ArgbColor(255, 51, 102, 204)], vm.Favorites);

        vm.Editor.Red.Text = "0";
        Assert.False(vm.IsFavorite);
        vm.UseColorCommand.Execute(vm.Favorites[0]);
        Assert.True(vm.IsFavorite);

        vm.ToggleFavoriteCommand.Execute(null);
        Assert.Empty(library.Favorites);
        Assert.False(vm.HasFavorites);
    }

    [Fact]
    public void Named_colors_can_be_filtered_by_name_or_hex_and_keep_alpha()
    {
        using var temp = new TempFolder();
        var (vm, _, _, _) = Create(temp);
        Assert.Equal(NamedColors.All.Count, vm.NamedColorList.Count);

        vm.NamedFilter = "corn";
        Assert.Equal(["CornflowerBlue", "Cornsilk"], vm.NamedColorList.Select(n => n.Name));

        vm.NamedFilter = "#6495";
        var cornflower = Assert.Single(vm.NamedColorList);

        vm.Editor.Alpha.Text = "128";
        vm.UseNamedCommand.Execute(cornflower);
        Assert.Equal(new ArgbColor(128, 0x64, 0x95, 0xED), vm.Editor.Color);
    }

    [Fact]
    public void The_dialog_hides_alpha()
    {
        using var temp = new TempFolder();
        var (vm, _, _, _) = Create(temp, ColorWindowMode.Dialog);
        Assert.False(vm.Editor.AllowsAlpha);
    }

    [Fact]
    public async Task Disposing_stops_following_settings()
    {
        using var temp = new TempFolder();
        var (vm, settings, _, _) = Create(temp);
        vm.Dispose();
        await settings.SaveAsync(settings.Current with { VisibleColorFormats = [ColorCopyFormat.Hsv] });
        Assert.Equal(ColorFormats.DefaultVisible.Count, vm.CopyFormats.Count);
    }
}

public class ColorSettingsTests
{
    [Fact]
    public async Task Settings_saves_copy_buttons_history_size_and_shade_count()
    {
        using var temp = new TempFolder();
        var settings = new FakeSettings(temp.Path);
        var vm = new SettingsViewModel(settings, new FakeHotkeys(), new FakeStartup(), new FakeDialogs(), new FakeColors(), NullLogger<SettingsViewModel>.Instance);
        Assert.Equal(ColorFormats.DefaultVisible, vm.VisibleFormatChoices.Where(c => c.IsVisible).Select(c => c.Format));
        Assert.Equal("#3366CC", vm.VisibleFormatChoices[0].Example);

        foreach (var choice in vm.VisibleFormatChoices)
        {
            choice.IsVisible = choice.Format is ColorCopyFormat.Hsv or ColorCopyFormat.Float;
        }

        vm.ColorHistoryLimit = 40;
        vm.ShadeCount = 32;
        Assert.True(vm.IsDirty);
        Assert.True(await vm.ApplyAsync());

        var s = settings.Current;
        Assert.Equal([ColorCopyFormat.Hsv, ColorCopyFormat.Float], s.VisibleColorFormats);
        Assert.Equal(40, s.ColorHistoryLimit);
        Assert.Equal(32, s.ShadeCount);
    }

    [Fact]
    public async Task At_least_one_copy_button_is_required()
    {
        using var temp = new TempFolder();
        var settings = new FakeSettings(temp.Path);
        var vm = new SettingsViewModel(settings, new FakeHotkeys(), new FakeStartup(), new FakeDialogs(), new FakeColors(), NullLogger<SettingsViewModel>.Instance);
        foreach (var choice in vm.VisibleFormatChoices)
        {
            choice.IsVisible = false;
        }

        Assert.True(vm.HasNoVisibleFormats);
        Assert.False(await vm.ApplyAsync());
        Assert.True(vm.StatusIsError);
        Assert.Equal(ColorFormats.DefaultVisible, settings.Current.VisibleColorFormats);
    }

    [Fact]
    public async Task Out_of_range_values_in_the_file_are_corrected_on_load()
    {
        using var temp = new TempFolder();
        string file = Path.Combine(temp.Path, "settings.json");
        await File.WriteAllTextAsync(file, """{ "colorHistoryLimit": -5, "shadeCount": 99, "visibleColorFormats": [] }""", TestContext.Current.CancellationToken);

        var service = new SettingsService(NullLogger<SettingsService>.Instance, file);
        await service.LoadAsync();
        Assert.Equal(0, service.Current.ColorHistoryLimit);
        Assert.Equal(AppSettings.MaxShadeCount, service.Current.ShadeCount);
        Assert.Equal(ColorFormats.DefaultVisible, service.Current.VisibleColorFormats);
    }

    [Fact]
    public async Task An_older_settings_file_gets_the_new_defaults()
    {
        using var temp = new TempFolder();
        string file = Path.Combine(temp.Path, "settings.json");
        await File.WriteAllTextAsync(file, """{ "colorCopyFormat": "CSharpWpf" }""", TestContext.Current.CancellationToken);

        var service = new SettingsService(NullLogger<SettingsService>.Instance, file);
        await service.LoadAsync();
        Assert.Equal(ColorCopyFormat.CSharpWpf, service.Current.ColorCopyFormat);
        Assert.Equal(AppSettings.DefaultColorHistoryLimit, service.Current.ColorHistoryLimit);
        Assert.Equal(AppSettings.DefaultShadeCount, service.Current.ShadeCount);
        Assert.Equal(ColorFormats.DefaultVisible, service.Current.VisibleColorFormats);
    }
}
