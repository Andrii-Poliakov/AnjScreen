using System.Windows.Media;
using System.Windows.Media.Imaging;
using AnjScreen.Editing;
using AnjScreen.Models;
using AnjScreen.Rendering;
using AnjScreen.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace AnjScreen.Tests;

internal sealed class FakeSettings(string folder) : ISettingsService
{
    public AppSettings Current { get; private set; } = new() { CaptureFolder = folder };

    public event EventHandler<AppSettings>? Changed;

    public Task LoadAsync() => Task.CompletedTask;

    public Task SaveAsync(AppSettings settings)
    {
        Current = settings;
        Changed?.Invoke(this, settings);
        return Task.CompletedTask;
    }
}

internal sealed class TempFolder : IDisposable
{
    public TempFolder() => Directory.CreateDirectory(Path);

    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AnjScreenTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            foreach (var dir in new DirectoryInfo(Path).EnumerateDirectories("*", SearchOption.AllDirectories))
            {
                dir.Attributes = FileAttributes.Normal;
            }

            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

internal static class Pixels
{
    /// <summary>A solid opaque test image, 96 DPI.</summary>
    public static BitmapSource Solid(int width, int height, Color color)
    {
        var data = new byte[width * height * 4];
        for (int i = 0; i < data.Length; i += 4)
        {
            data[i] = color.B;
            data[i + 1] = color.G;
            data[i + 2] = color.R;
            data[i + 3] = 255;
        }

        var bmp = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, data, width * 4);
        bmp.Freeze();
        return bmp;
    }

    public static Color At(BitmapSource image, int x, int y)
    {
        var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var px = new byte[4];
        converted.CopyPixels(new System.Windows.Int32Rect(x, y, 1, 1), px, 4, 0);
        return Color.FromArgb(px[3], px[2], px[1], px[0]);
    }
}

public class RenderingTests
{
    [WpfFact]
    public void Flatten_renders_at_source_size_with_visible_layers_only()
    {
        var background = Pixels.Solid(200, 100, Colors.White);
        var doc = new CaptureDocument { Id = "t", Width = 200, Height = 100 };
        doc.Add(new RectangleAnnotation { Bounds = new RectD(20, 20, 60, 40), Style = new AnnotationStyle(new RgbColor(255, 0, 0), 4) });
        doc.Add(new LineAnnotation { Start = new(150, 10), End = new(150, 90), Style = new AnnotationStyle(new RgbColor(0, 0, 255), 6), IsVisible = false });

        var image = DocumentExporter.Flatten(background, doc);

        Assert.Equal(200, image.PixelWidth);
        Assert.Equal(100, image.PixelHeight);
        Assert.Equal(Colors.Red, Pixels.At(image, 20, 40));       // left edge of the rectangle outline
        Assert.Equal(Colors.White, Pixels.At(image, 50, 40));     // inside the outline
        Assert.Equal(Colors.White, Pixels.At(image, 150, 50));    // hidden layer not drawn
    }

    [WpfFact]
    public void Flatten_ignores_bitmap_dpi()
    {
        // A 144-DPI background must still produce one output pixel per source pixel.
        var data = new byte[40 * 20 * 4];
        var hiDpi = BitmapSource.Create(40, 20, 144, 144, PixelFormats.Bgra32, null, data, 40 * 4);
        hiDpi.Freeze();
        var image = DocumentExporter.Flatten(hiDpi, new CaptureDocument { Width = 40, Height = 20 });
        Assert.Equal(40, image.PixelWidth);
        Assert.Equal(20, image.PixelHeight);
    }

    [WpfFact]
    public void Encode_png_round_trips_pixels()
    {
        var source = Pixels.Solid(8, 8, Color.FromRgb(51, 102, 204));
        var loaded = ImageEncoder.Load(ImageEncoder.Encode(source));
        Assert.Equal(Color.FromRgb(51, 102, 204), Pixels.At(loaded, 4, 4));
    }
}

public class ScreenSnapshotTests
{
    [WpfFact]
    public void Crop_and_GetPixel_use_signed_virtual_coordinates()
    {
        // Virtual desktop from x = -4 to 4, y = 0 to 2; left half blue, right half red.
        var bounds = new PixelRect(-4, 0, 8, 2);
        var pixels = new byte[8 * 2 * 4];
        for (int y = 0; y < 2; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                int i = (y * 8 + x) * 4;
                if (x < 4) pixels[i] = 255; // B
                else pixels[i + 2] = 255;   // R
            }
        }

        var snapshot = new ScreenSnapshot(bounds, pixels, [new MonitorInfo(bounds, 1, true)]);
        Assert.Equal(new RgbColor(0, 0, 255), snapshot.GetPixel(-1, 0));
        Assert.Equal(new RgbColor(255, 0, 0), snapshot.GetPixel(0, 1));

        var crop = snapshot.Crop(new PixelRect(-1, 0, 2, 2));
        Assert.Equal(2, crop.PixelWidth);
        Assert.Equal(Colors.Blue, Pixels.At(crop, 0, 0));
        Assert.Equal(Colors.Red, Pixels.At(crop, 1, 0));
    }
}

public class CaptureArchiveTests
{
    private static CaptureArchive CreateArchive(string folder) =>
        new(new FakeSettings(folder), NullLogger<CaptureArchive>.Instance) { SaveDelay = TimeSpan.FromMilliseconds(10) };

    [Fact]
    public void NewId_is_sortable_and_readable()
    {
        string id = CaptureArchive.NewId(new DateTime(2026, 12, 11, 9, 35, 12));
        Assert.Matches(@"^2026-12-11_093512_[0-9a-f]{4}$", id);
    }

    [WpfFact]
    public async Task New_capture_creates_exactly_one_entry_and_repeated_saves_reuse_it()
    {
        using var temp = new TempFolder();
        var archive = CreateArchive(temp.Path);
        var session = archive.CreateSession(Pixels.Solid(64, 32, Colors.White), DateTimeOffset.Now);

        Assert.True(await archive.CreateEntryAsync(session));
        var entry = Assert.IsType<ArchiveEntry>(session.Entry);
        Assert.True(File.Exists(entry.OriginalPath));
        Assert.True(File.Exists(entry.DocumentPath));
        Assert.True(File.Exists(entry.ImagePath));
        Assert.Equal(temp.Path, Path.GetDirectoryName(entry.ImagePath));
        Assert.True(new DirectoryInfo(Path.Combine(temp.Path, CaptureArchive.InternalFolderName)).Attributes.HasFlag(FileAttributes.Hidden));

        byte[] originalBytes = await File.ReadAllBytesAsync(entry.OriginalPath);
        session.Document.Add(new RectangleAnnotation { Bounds = new RectD(2, 2, 20, 10) });
        Assert.True(await archive.SaveNowAsync(session));
        session.Document.Add(new ArrowAnnotation { Start = new(0, 0), End = new(30, 30) });
        Assert.True(await archive.SaveNowAsync(session));

        Assert.Single(archive.GetRecent(10));
        Assert.Single(Directory.GetFiles(temp.Path, "*.png"));
        Assert.Equal(originalBytes, await File.ReadAllBytesAsync(entry.OriginalPath)); // original never rewritten
        Assert.Equal(2, CaptureDocument.FromJson(await File.ReadAllTextAsync(entry.DocumentPath)).Annotations.Count);
    }

    [WpfFact]
    public async Task Two_quick_captures_create_two_distinct_entries_newest_first()
    {
        using var temp = new TempFolder();
        var archive = CreateArchive(temp.Path);
        var first = archive.CreateSession(Pixels.Solid(10, 10, Colors.White), DateTimeOffset.Now);
        var second = archive.CreateSession(Pixels.Solid(10, 10, Colors.Black), DateTimeOffset.Now);
        second.Document.Id = first.Document.Id; // force a name collision

        Assert.True(await archive.CreateEntryAsync(first));
        Assert.True(await archive.CreateEntryAsync(second));

        Assert.NotEqual(first.Entry!.Id, second.Entry!.Id);
        Assert.Equal(2, archive.GetRecent(10).Count);
    }

    [WpfFact]
    public async Task Reopen_restores_layers_and_regenerates_a_missing_flattened_image()
    {
        using var temp = new TempFolder();
        var archive = CreateArchive(temp.Path);
        var session = archive.CreateSession(Pixels.Solid(50, 50, Colors.White), DateTimeOffset.Now);
        Assert.True(await archive.CreateEntryAsync(session));
        var hidden = new EllipseAnnotation { Bounds = new RectD(1, 1, 10, 10), IsVisible = false };
        session.Document.Add(new RectangleAnnotation { Bounds = new RectD(5, 5, 20, 20) });
        session.Document.Add(hidden);
        Assert.True(await archive.SaveNowAsync(session));

        // Simulate an interrupted save: the flattened PNG is gone.
        File.Delete(session.Entry!.ImagePath);

        var reopened = await archive.OpenAsync(session.Entry.ImagePath);
        Assert.Equal(2, reopened.Document.Annotations.Count);
        Assert.IsType<RectangleAnnotation>(reopened.Document.Annotations[0]);
        Assert.False(reopened.Document.Annotations[1].IsVisible);
        Assert.Equal(hidden.Id, reopened.Document.Annotations[1].Id);
        Assert.True(File.Exists(session.Entry.ImagePath));
        Assert.Equal(50, reopened.Background.PixelWidth);
    }

    [WpfFact]
    public async Task Open_accepts_project_folder_json_or_flattened_png()
    {
        using var temp = new TempFolder();
        var archive = CreateArchive(temp.Path);
        var session = archive.CreateSession(Pixels.Solid(10, 10, Colors.White), DateTimeOffset.Now);
        Assert.True(await archive.CreateEntryAsync(session));
        var entry = session.Entry!;

        Assert.Equal(entry.ProjectFolder, CaptureArchive.ResolveProjectFolder(entry.ProjectFolder));
        Assert.Equal(entry.ProjectFolder, CaptureArchive.ResolveProjectFolder(entry.DocumentPath));
        Assert.Equal(entry.ProjectFolder, CaptureArchive.ResolveProjectFolder(entry.ImagePath));
        Assert.Throws<FileNotFoundException>(() => CaptureArchive.ResolveProjectFolder(Path.Combine(temp.Path, "other.png")));
    }

    [Fact]
    public void Save_As_into_the_internal_folder_is_refused()
    {
        var archive = CreateArchive(@"C:\Pictures\AnjScreen");
        Assert.True(archive.IsInternalPath(@"C:\Pictures\AnjScreen\.anjscreen\x\original.png"));
        Assert.True(archive.IsInternalPath(@"D:\elsewhere\.AnjScreen\copy.png"));
        Assert.False(archive.IsInternalPath(@"C:\Pictures\AnjScreen\copy.png"));
    }

    [WpfFact]
    public async Task Unwritable_folder_keeps_the_capture_in_memory_and_retries_later()
    {
        using var temp = new TempFolder();
        string blocker = Path.Combine(temp.Path, "not-a-folder");
        await File.WriteAllTextAsync(blocker, "a file where the capture folder should be");
        var settings = new FakeSettings(blocker);
        var archive = new CaptureArchive(settings, NullLogger<CaptureArchive>.Instance);
        var session = archive.CreateSession(Pixels.Solid(10, 10, Colors.White), DateTimeOffset.Now);
        DocumentSession? failed = null;
        archive.SaveFailed += (_, s) => failed = s;

        Assert.False(await archive.CreateEntryAsync(session));
        Assert.Same(session, failed);
        Assert.Null(session.Entry);
        Assert.NotNull(session.SaveError);

        // The user picks another folder: the next save writes the whole entry.
        await settings.SaveAsync(settings.Current with { CaptureFolder = Path.Combine(temp.Path, "good") });
        Assert.True(await archive.SaveNowAsync(session));
        Assert.NotNull(session.Entry);
        Assert.Null(session.SaveError);
        Assert.True(File.Exists(session.Entry!.ImagePath));
    }

    [WpfFact]
    public async Task Scheduled_saves_coalesce()
    {
        using var temp = new TempFolder();
        var archive = CreateArchive(temp.Path);
        var session = archive.CreateSession(Pixels.Solid(10, 10, Colors.White), DateTimeOffset.Now);
        Assert.True(await archive.CreateEntryAsync(session));
        int saves = 0;
        archive.EntriesChanged += (_, _) => saves++;

        for (int i = 0; i < 5; i++)
        {
            session.Document.Add(new LineAnnotation { Start = new(0, i), End = new(9, i) });
            archive.ScheduleSave(session);
        }

        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Equal(1, saves);
        Assert.False(session.HasUnsavedChanges);
    }

    [WpfFact]
    public async Task Completed_edits_and_undo_save_automatically()
    {
        using var temp = new TempFolder();
        var archive = CreateArchive(temp.Path);
        var session = archive.CreateSession(Pixels.Solid(10, 10, Colors.White), DateTimeOffset.Now);
        Assert.True(await archive.CreateEntryAsync(session));
        var docPath = session.Entry!.DocumentPath;

        session.UndoStack.Execute(new AddAnnotationCommand(session.Document, new RectangleAnnotation { Bounds = new(1, 1, 5, 5) }));
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Single(CaptureDocument.FromJson(await File.ReadAllTextAsync(docPath, TestContext.Current.CancellationToken)).Annotations);

        session.UndoStack.Undo();
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Empty(CaptureDocument.FromJson(await File.ReadAllTextAsync(docPath, TestContext.Current.CancellationToken)).Annotations);
        Assert.False(session.HasUnsavedChanges);
    }
}

public class SettingsServiceTests
{
    [Fact]
    public async Task Round_trip_and_corrupt_file_falls_back_to_defaults()
    {
        using var temp = new TempFolder();
        string file = Path.Combine(temp.Path, "settings.json");
        var service = new SettingsService(NullLogger<SettingsService>.Instance, file);

        var custom = new AppSettings
        {
            CaptureFolder = @"D:\Shots",
            CaptureRegionHotkey = new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x41),
            PickColorHotkey = null,
            AnnotationColor = new RgbColor(1, 2, 3),
            ColorCopyFormat = ColorCopyFormat.CSharpWpf,
        };
        await service.SaveAsync(custom);

        var reloaded = new SettingsService(NullLogger<SettingsService>.Instance, file);
        await reloaded.LoadAsync();
        Assert.Equal(custom, reloaded.Current);

        await File.WriteAllTextAsync(file, "{ not json", TestContext.Current.CancellationToken);
        await reloaded.LoadAsync();
        Assert.Equal(new AppSettings(), reloaded.Current);
    }

    [Fact]
    public void Hotkeys_display_readably()
    {
        Assert.Equal("PrtScn", new Hotkey(HotkeyModifiers.None, Hotkey.VkPrintScreen).ToString());
        Assert.Equal("Ctrl+Alt+P", new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x50).ToString());
        Assert.Equal("Shift+F5", new Hotkey(HotkeyModifiers.Shift, 0x74).ToString());
    }
}
