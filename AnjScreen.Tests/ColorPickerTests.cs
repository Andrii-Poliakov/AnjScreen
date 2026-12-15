using AnjScreen.Models;
using AnjScreen.ViewModels;

namespace AnjScreen.Tests;

public class ColorFormatsTests
{
    private static readonly RgbColor Sample = new(51, 102, 204);

    [Theory]
    [InlineData(ColorCopyFormat.Hex, "#3366CC")]
    [InlineData(ColorCopyFormat.Rgb, "rgb(51, 102, 204)")]
    [InlineData(ColorCopyFormat.CSharpWinForms, "Color.FromArgb(51, 102, 204)")]
    [InlineData(ColorCopyFormat.CSharpWpf, "Color.FromRgb(51, 102, 204)")]
    public void Format_gives_the_exact_strings(ColorCopyFormat format, string expected)
    {
        Assert.Equal(expected, ColorFormats.Format(Sample, format));
    }

    [Fact]
    public void Format_is_culture_independent()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("ar-SA");
            Assert.Equal("rgb(51, 102, 204)", ColorFormats.Format(Sample, ColorCopyFormat.Rgb));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("255", 255)]
    [InlineData(" 51 ", 51)]
    public void TryParseChannel_accepts_0_to_255(string text, byte expected)
    {
        Assert.True(ColorFormats.TryParseChannel(text, out byte value));
        Assert.Equal(expected, value);
    }

    [Theory]
    [InlineData("256")]
    [InlineData("-1")]
    [InlineData("")]
    [InlineData("1.5")]
    [InlineData("ab")]
    [InlineData(null)]
    public void TryParseChannel_rejects_out_of_range_and_garbage(string? text)
    {
        Assert.False(ColorFormats.TryParseChannel(text, out _));
    }
}

