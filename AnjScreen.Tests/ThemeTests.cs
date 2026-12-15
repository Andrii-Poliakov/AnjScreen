using System.Windows;
using System.Windows.Media;
using AnjScreen.Models;
using AnjScreen.Services;

namespace AnjScreen.Tests;

public class ThemeTests
{
    [Theory]
    [InlineData(AppTheme.Light, false, true)]
    [InlineData(AppTheme.Light, true, true)]
    [InlineData(AppTheme.Dark, true, false)]
    [InlineData(AppTheme.Dark, false, false)]
    [InlineData(AppTheme.System, true, true)]
    [InlineData(AppTheme.System, false, false)]
    public void Light_or_dark_follows_the_setting_and_Windows_for_System(AppTheme theme, bool windowsLight, bool expected) =>
        Assert.Equal(expected, ThemeService.ResolveIsLight(theme, windowsLight));

    private static ResourceDictionary Palette(string name)
    {
        // Theme files are application resources; in tests the app's pack URIs are not available, so load the XAML.
        string path = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "AnjScreen", "Resources", name);
        using var stream = File.OpenRead(path);
        return (ResourceDictionary)System.Windows.Markup.XamlReader.Load(stream);
    }

    [WpfFact]
    public void Compiled_palettes_match_native_popup_colors_to_window_panels()
    {
        foreach (string theme in new[] { "Light", "Dark" })
        {
            var palette = new ResourceDictionary
            {
                Source = new Uri($"/AnjScreen;component/Resources/Theme.{theme}.xaml", UriKind.Relative)
            };
            foreach (var (menu, panel) in new[] {
                ("ContextMenuBackground", "PanelBackgroundBrush"),
                ("ContextMenuForeground", "PanelForegroundBrush"),
                ("ContextMenuBorderBrush", "PanelBorderBrush"),
                ("FlyoutBackground", "PanelBackgroundBrush"),
                ("FlyoutBorderBrush", "PanelBorderBrush"),
                ("MenuBarItemBackgroundSelected", "ButtonHoverBrush"),
                ("MenuBarItemBorderBrush", "PanelSeparatorBrush")
            })
            {
                Assert.Equal(Assert.IsType<SolidColorBrush>(palette[panel]).Color,
                    Assert.IsType<SolidColorBrush>(palette[menu]).Color);
            }
        }
    }

    [WpfFact]
    public void Light_and_dark_palettes_define_the_same_colors()
    {
        var dark = Palette("Theme.Dark.xaml");
        var light = Palette("Theme.Light.xaml");

        var darkKeys = dark.Keys.Cast<object>().Select(k => k.ToString()).Order().ToList();
        var lightKeys = light.Keys.Cast<object>().Select(k => k.ToString()).Order().ToList();
        Assert.Equal(darkKeys, lightKeys);
        Assert.Contains("PanelBackgroundBrush", darkKeys);
    }

    [WpfFact]
    public void Both_palettes_keep_secondary_text_and_selected_controls_readable()
    {
        static double Luminance(ResourceDictionary palette, string key)
        {
            static double Linear(byte channel)
            {
                double s = channel / 255.0;
                return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }

            var c = ((SolidColorBrush)palette[key]).Color;
            return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
        }

        foreach (string theme in new[] { "Theme.Light.xaml", "Theme.Dark.xaml" })
        {
            var palette = Palette(theme);
            foreach (var (text, surface) in new[] {
                ("PanelSecondaryForegroundBrush", "WindowSurfaceBrush"),
                ("PanelSecondaryForegroundBrush", "PanelBackgroundBrush"),
                ("ButtonCheckedForegroundBrush", "ButtonCheckedBrush"),
                ("StatusErrorBrush", "PanelBackgroundBrush") })
            {
                double a = Luminance(palette, text), b = Luminance(palette, surface);
                Assert.True((Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05) >= 4.5, $"{theme}: {text} on {surface}");
            }
        }
    }

    [WpfFact]
    public void Light_panels_are_light_with_dark_text_and_dark_panels_the_reverse()
    {
        static double Luma(ResourceDictionary d, string key)
        {
            var c = ((SolidColorBrush)d[key]).Color;
            return (0.2126 * c.R) + (0.7152 * c.G) + (0.0722 * c.B);
        }

        var dark = Palette("Theme.Dark.xaml");
        var light = Palette("Theme.Light.xaml");
        foreach (var d in new[] { dark, light })
        {
            // Text must stand out from its panel in both palettes.
            Assert.True(Math.Abs(Luma(d, "PanelBackgroundBrush") - Luma(d, "PanelForegroundBrush")) > 150);
            Assert.True(Math.Abs(Luma(d, "SizeLabelBackgroundBrush") - Luma(d, "SizeLabelForegroundBrush")) > 150);
        }

        Assert.True(Luma(light, "PanelBackgroundBrush") > 200);
        Assert.True(Luma(dark, "PanelBackgroundBrush") < 60);
    }
}
