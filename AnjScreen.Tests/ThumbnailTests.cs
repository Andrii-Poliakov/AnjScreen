using System.Windows;
using System.Windows.Media;
using AnjScreen.Rendering;
using AnjScreen.Services;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace AnjScreen.Tests;

public class ThumbnailTests
{
    private static ThumbnailService Create() => new(NullLogger<ThumbnailService>.Instance);

    [WpfFact]
    public async Task A_large_image_is_scaled_down_and_keeps_its_full_size_text()
    {
        using var temp = new TempFolder();
        string path = Path.Combine(temp.Path, "big.png");
        await File.WriteAllBytesAsync(path, ImageEncoder.Encode(Pixels.Solid(1000, 500, Colors.Teal)));

        var thumbnail = await Create().GetAsync(path, 256);

        Assert.NotNull(thumbnail);
        Assert.Equal(256, thumbnail.Image.PixelWidth);
        Assert.Equal(128, thumbnail.Image.PixelHeight);
        Assert.Equal("1000 × 500", thumbnail.SizeText);
        Assert.True(thumbnail.Image.IsFrozen); // usable from any thread
    }

    [WpfFact]
    public async Task A_small_image_is_not_enlarged()
    {
        using var temp = new TempFolder();
        string path = Path.Combine(temp.Path, "small.png");
        await File.WriteAllBytesAsync(path, ImageEncoder.Encode(Pixels.Solid(40, 30, Colors.Teal)));

        var thumbnail = await Create().GetAsync(path, 256);

        Assert.Equal(40, thumbnail!.Image.PixelWidth);
    }

    [WpfFact]
    public async Task The_cache_is_reused_until_the_file_changes()
    {
        using var temp = new TempFolder();
        string path = Path.Combine(temp.Path, "c.png");
        await File.WriteAllBytesAsync(path, ImageEncoder.Encode(Pixels.Solid(100, 50, Colors.Teal)));
        var service = Create();

        var first = await service.GetAsync(path, 64);
        Assert.Same(first, await service.GetAsync(path, 64));

        await File.WriteAllBytesAsync(path, ImageEncoder.Encode(Pixels.Solid(200, 50, Colors.Teal)));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        var second = await service.GetAsync(path, 64);
        Assert.NotSame(first, second);
        Assert.Equal("200 × 50", second!.SizeText);
    }

    [WpfFact]
    public async Task A_missing_or_broken_file_gives_no_thumbnail()
    {
        using var temp = new TempFolder();
        string broken = Path.Combine(temp.Path, "broken.png");
        await File.WriteAllTextAsync(broken, "not an image");

        Assert.Null(await Create().GetAsync(Path.Combine(temp.Path, "missing.png"), 64));
        Assert.Null(await Create().GetAsync(broken, 64));
    }

    [WpfFact]
    public void Tray_icon_opens_its_menu_on_left_or_right_click_and_keeps_double_click()
    {
        typeof(Application).GetField("_resourceAssembly", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .SetValue(null, typeof(TrayService).Assembly);
        _ = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var resources = new ResourceDictionary { Source = new Uri("pack://application:,,,/AnjScreen;component/Views/TrayIconView.xaml") };

        var icon = (TaskbarIcon)resources["TrayIcon"];
        try
        {
            Assert.Equal(PopupActivationMode.LeftOrRightClick, icon.MenuActivation);
            Assert.False(icon.NoLeftClickDelay); // the left-click menu waits so a double-click can still capture
        }
        finally
        {
            icon.Dispose();
        }
    }
}
