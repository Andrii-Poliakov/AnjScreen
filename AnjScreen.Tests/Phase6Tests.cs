using System.Windows.Media;
using System.Windows.Media.Imaging;
using AnjScreen.Editing;
using AnjScreen.Models;
using AnjScreen.Rendering;
using AnjScreen.Services;
using AnjScreen.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace AnjScreen.Tests;

public class RedactTests
{
    [Fact]
    public void Pixelate_averages_each_block_from_the_top_left_corner()
    {
        // 4×2 image, block 2: left block = one white and three black pixels, right block all black.
        var px = new byte[4 * 2 * 4];
        px[0] = px[1] = px[2] = 255; // (0,0) white
        for (int i = 3; i < px.Length; i += 4) px[i] = 255;

        PixelEffects.Pixelate(px, 4, 2, 2);

        Assert.Equal(63, px[0]);                 // (0,0): 255 / 4
        Assert.Equal(63, px[(1 * 4 + 1) * 4]);   // (1,1): same block, same value
        Assert.Equal(0, px[2 * 4]);              // (2,0): other block untouched
    }

    [Fact]
    public void Blur_keeps_flat_areas_and_softens_edges()
    {
        int w = 20, h = 3;
        var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                byte v = x < 10 ? (byte)0 : (byte)255;
                px[i] = px[i + 1] = px[i + 2] = v;
                px[i + 3] = 255;
            }
        }

        PixelEffects.BoxBlur(px, w, h, 2);

        Assert.Equal(0, px[0]);                            // far left stays black
        Assert.Equal(255, px[(w - 1) * 4]);                // far right stays white
        Assert.InRange(px[9 * 4], 1, 254);                 // the edge is now grey
        Assert.Equal(255, px[3]);                          // alpha unchanged
    }

    [WpfFact]
    public void Redaction_shows_pixelated_original_only_inside_its_area_and_at_source_size()
    {
        // Black image with one white pixel at (0,0); pixelate (thickness 2 → 6 px blocks) over the top-left 6×6.
        var data = new byte[20 * 10 * 4];
        for (int i = 3; i < data.Length; i += 4) data[i] = 255;
        data[0] = data[1] = data[2] = 255;
        var background = BitmapSource.Create(20, 10, 96, 96, PixelFormats.Bgra32, null, data, 20 * 4);
        background.Freeze();

        var doc = new CaptureDocument { Id = "t", Width = 20, Height = 10 };
        doc.Add(new RedactAnnotation { Bounds = new RectD(0, 0, 6, 6), Style = new AnnotationStyle(RgbColor.Red, 2) });

        var image = DocumentExporter.Flatten(background, doc);

        Assert.Equal(20, image.PixelWidth);
        Assert.Equal(7, Pixels.At(image, 5, 5).R);         // 255 / 36, spread over the block
        Assert.Equal(7, Pixels.At(image, 0, 0).R);         // the white pixel itself is hidden
        Assert.Equal(0, Pixels.At(image, 8, 8).R);         // outside the area: untouched
    }

    [WpfFact]
    public void A_hidden_redaction_reveals_the_original()
    {
        var background = Pixels.Solid(12, 12, Colors.White);
        var doc = new CaptureDocument { Id = "t", Width = 12, Height = 12 };
        doc.Add(new RedactAnnotation { Bounds = new RectD(0, 0, 12, 12), Mode = RedactMode.Blur, IsVisible = false });

        Assert.Equal(Colors.White, Pixels.At(DocumentExporter.Flatten(background, doc), 6, 6));
    }

    [Fact]
    public void Redaction_and_step_survive_a_save_and_reload()
    {
        var doc = new CaptureDocument { Id = "t", Width = 100, Height = 50, CropX = 7, CropY = 3 };
        doc.Add(new RedactAnnotation { Bounds = new RectD(1, 2, 30, 20), Mode = RedactMode.Blur, Style = new AnnotationStyle(RgbColor.Red, 8) });
        doc.Add(new StepAnnotation { Bounds = new RectD(40, 10, 34, 34), Number = 3 });

        string json = doc.ToJson();
        var loaded = CaptureDocument.FromJson(json);

        Assert.Contains("\"blur\"", json, StringComparison.OrdinalIgnoreCase);
        var redaction = Assert.IsType<RedactAnnotation>(loaded.Annotations[0]);
        Assert.Equal(RedactMode.Blur, redaction.Mode);
        Assert.Equal(new RectD(1, 2, 30, 20), redaction.Bounds);
        Assert.Equal(3, Assert.IsType<StepAnnotation>(loaded.Annotations[1]).Number);
        Assert.Equal((7, 3), (loaded.CropX, loaded.CropY));
    }

    [Theory]
    [InlineData(2, 6)]
    [InlineData(4, 12)]
    [InlineData(8, 24)]
    public void Strength_follows_the_thickness_presets(double thickness, int size) =>
        Assert.Equal(size, RedactAnnotation.EffectSize(thickness));

    [WpfFact]
    public void Toolbar_switches_a_selected_redaction_between_pixelate_and_blur_with_undo()
    {
        var session = new DocumentSession(new CaptureDocument { Id = "t", Width = 50, Height = 50 }, Pixels.Solid(50, 50, Colors.White));
        var redaction = new RedactAnnotation { Bounds = new RectD(0, 0, 10, 10) };
        session.Document.Add(redaction);
        var tools = new AnnotationToolbarViewModel(RgbColor.Red, 4, 20) { Session = session };
        session.SelectedAnnotation = redaction;
        Assert.True(tools.IsRedactContext);
        Assert.False(tools.RedactBlur);

        tools.ToggleRedactModeCommand.Execute(null);
        Assert.Equal(RedactMode.Blur, redaction.Mode);
        Assert.True(tools.RedactBlur);

        session.UndoStack.Undo();
        Assert.Equal(RedactMode.Pixelate, redaction.Mode);
    }

    [Fact]
    public void A_redaction_is_hit_anywhere_inside_it()
    {
        var doc = new CaptureDocument { Id = "t", Width = 100, Height = 100 };
        var redaction = new RedactAnnotation { Bounds = new RectD(10, 10, 40, 40) };
        doc.Add(redaction);

        Assert.Same(redaction, HitTesting.FindTopmost(doc, new PointD(30, 30), 2));
        Assert.Null(HitTesting.FindTopmost(doc, new PointD(70, 70), 2));
    }
}

public class StepBadgeTests
{
    [Fact]
    public void The_next_number_is_one_more_than_the_highest()
    {
        var doc = new CaptureDocument { Id = "t", Width = 100, Height = 100 };
        Assert.Equal(1, StepAnnotation.NextNumber(doc));

        doc.Add(new StepAnnotation { Number = 1 });
        doc.Add(new StepAnnotation { Number = 3 }); // 2 was deleted: numbering continues after the highest
        Assert.Equal(4, StepAnnotation.NextNumber(doc));
    }

    [Fact]
    public void Badge_is_centred_on_the_click_and_sized_by_text_size()
    {
        var bounds = StepAnnotation.BoundsAt(new PointD(100, 50), 20);
        Assert.Equal(34, bounds.Width);
        Assert.Equal(bounds.Width, bounds.Height);
        Assert.Equal(100, bounds.X + bounds.Width / 2);
        Assert.Equal(50, bounds.Y + bounds.Height / 2);
    }

    [WpfFact]
    public void Changing_the_text_size_resizes_a_selected_badge_around_its_centre()
    {
        var session = new DocumentSession(new CaptureDocument { Id = "t", Width = 300, Height = 300 }, Pixels.Solid(300, 300, Colors.White));
        var step = new StepAnnotation { Bounds = StepAnnotation.BoundsAt(new PointD(100, 100), 20), Style = new AnnotationStyle(RgbColor.Red, 4, 1, 20) };
        session.Document.Add(step);
        var tools = new AnnotationToolbarViewModel(RgbColor.Red, 4, 20) { Session = session };
        session.SelectedAnnotation = step;
        Assert.True(tools.ShowsFontSizes);

        tools.SetFontSizeCommand.Execute(tools.FontSizes.Last()); // 32

        Assert.Equal(StepAnnotation.Diameter(32), step.Bounds.Width);
        Assert.Equal(100, step.Bounds.X + step.Bounds.Width / 2);
        session.UndoStack.Undo();
        Assert.Equal(StepAnnotation.Diameter(20), step.Bounds.Width);
    }

    [WpfFact]
    public void Badge_draws_a_filled_circle_with_its_number()
    {
        var doc = new CaptureDocument { Id = "t", Width = 60, Height = 60 };
        doc.Add(new StepAnnotation { Bounds = new RectD(5, 5, 50, 50), Number = 7, Style = new AnnotationStyle(new RgbColor(0, 0, 255), 4) });

        var image = DocumentExporter.Flatten(Pixels.Solid(60, 60, Colors.White), doc);

        Assert.Equal(Colors.Blue, Pixels.At(image, 14, 30));   // inside the circle, left of the number
        Assert.Equal(Colors.White, Pixels.At(image, 1, 1));    // outside the circle
    }

    [Fact]
    public void A_badge_is_hit_inside_its_circle_but_not_in_the_corners()
    {
        var doc = new CaptureDocument { Id = "t", Width = 100, Height = 100 };
        var step = new StepAnnotation { Bounds = new RectD(0, 0, 40, 40) };
        doc.Add(step);

        Assert.Same(step, HitTesting.FindTopmost(doc, new PointD(20, 20), 0));
        Assert.Null(HitTesting.FindTopmost(doc, new PointD(1, 1), 0));
    }
}

public class CropTests
{
    private static DocumentSession Session(int width = 100, int height = 60)
    {
        // Left half red, right half blue, so a crop can be checked by colour.
        var data = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                if (x < width / 2) data[i + 2] = 255; else data[i] = 255;
                data[i + 3] = 255;
            }
        }

        var bg = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, data, width * 4);
        bg.Freeze();
        return new DocumentSession(new CaptureDocument { Id = "t", Width = width, Height = height }, bg);
    }

    [WpfFact]
    public void Crop_keeps_the_area_and_layers_stay_on_the_picture()
    {
        var session = Session();
        var doc = session.Document;
        var rect = new RectangleAnnotation { Bounds = new RectD(60, 20, 10, 10) };
        doc.Add(rect);

        session.UndoStack.Execute(new CropCommand(doc, CropState.Of(doc), new CropState(40, 10, 30, 30)));

        Assert.Equal((30, 30), (doc.Width, doc.Height));
        Assert.Equal(new RectD(20, 10, 10, 10), rect.Bounds); // same spot of the picture
        var image = DocumentExporter.Flatten(session.Background, doc);
        Assert.Equal(30, image.PixelWidth);
        Assert.Equal(Colors.Red, Pixels.At(image, 5, 5));      // original x = 45
        Assert.Equal(Colors.Blue, Pixels.At(image, 15, 5));    // original x = 55

        session.UndoStack.Undo();
        Assert.Equal((100, 60, 0, 0), (doc.Width, doc.Height, doc.CropX, doc.CropY));
        Assert.Equal(new RectD(60, 20, 10, 10), rect.Bounds);
    }

    [WpfFact]
    public void A_second_crop_is_relative_to_the_first()
    {
        var session = Session();
        var doc = session.Document;
        doc.SetCrop(40, 10, 30, 30);
        doc.SetCrop(doc.CropX + 5, doc.CropY + 5, 10, 10);

        Assert.Equal((45, 15, 10, 10), (doc.CropX, doc.CropY, doc.Width, doc.Height));
    }

    [WpfFact]
    public void Editor_remove_crop_brings_back_the_whole_image_and_layers_outside()
    {
        using var temp = new TempFolder();
        var session = Session();
        var outside = new RectangleAnnotation { Bounds = new RectD(2, 2, 5, 5) };
        session.Document.Add(outside);
        var settings = new FakeSettings(temp.Path);
        var archive = new CaptureArchive(settings, NullLogger<CaptureArchive>.Instance);
        var editor = new EditorViewModel(session, archive, new FakeExport(), new FakeDialogs(), new FakeEditors(), settings, new FakeColors());
        Assert.False(editor.IsCropped);
        Assert.False(editor.RemoveCropCommand.CanExecute(null));

        session.UndoStack.Execute(new CropCommand(session.Document, CropState.Of(session.Document), new CropState(50, 0, 50, 60)));
        Assert.True(editor.IsCropped);
        Assert.Equal("50 × 60 px", editor.SizeText);

        editor.RemoveCropCommand.Execute(null);
        Assert.False(editor.IsCropped);
        Assert.Equal(new RectD(2, 2, 5, 5), outside.Bounds);
    }

    [WpfFact]
    public void Crop_is_only_offered_in_the_editor()
    {
        var overlayTools = new AnnotationToolbarViewModel(RgbColor.Red, 4, 20);
        overlayTools.SelectToolCommand.Execute(ToolKind.Crop);
        Assert.Equal(ToolKind.Select, overlayTools.ActiveTool);

        var editorTools = new AnnotationToolbarViewModel(RgbColor.Red, 4, 20) { AllowsCrop = true };
        editorTools.SelectToolCommand.Execute(ToolKind.Crop);
        Assert.Equal(ToolKind.Crop, editorTools.ActiveTool);
    }

    [WpfFact]
    public async Task A_cropped_capture_reopens_cropped_and_original_png_is_unchanged()
    {
        using var temp = new TempFolder();
        var archive = new CaptureArchive(new FakeSettings(temp.Path), NullLogger<CaptureArchive>.Instance);
        var session = archive.CreateSession(Session().Background, DateTimeOffset.Now);
        Assert.True(await archive.CreateEntryAsync(session));
        session.Document.SetCrop(40, 10, 30, 30);
        Assert.True(await archive.SaveNowAsync(session));

        var reopened = await archive.OpenAsync(session.Entry!.ImagePath);

        Assert.Equal((40, 10, 30, 30), (reopened.Document.CropX, reopened.Document.CropY, reopened.Document.Width, reopened.Document.Height));
        Assert.Equal(100, reopened.Background.PixelWidth); // original.png still holds the whole capture
        var flattened = new PngBitmapDecoder(new MemoryStream(await File.ReadAllBytesAsync(session.Entry.ImagePath)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        Assert.Equal(30, flattened.PixelWidth);
    }
}

public class HistoryTests
{
    private static async Task<(CaptureArchive Archive, List<DocumentSession> Sessions)> ArchiveWithCapturesAsync(TempFolder temp, int count)
    {
        var archive = new CaptureArchive(new FakeSettings(temp.Path), NullLogger<CaptureArchive>.Instance)
        {
            // Tests delete for good instead of filling the real Recycle Bin.
            Recycle = paths =>
            {
                foreach (var p in paths)
                {
                    if (File.Exists(p)) File.Delete(p);
                    else if (Directory.Exists(p)) Directory.Delete(p, recursive: true);
                }

                return true;
            },
        };
        var sessions = new List<DocumentSession>();
        for (int i = 0; i < count; i++)
        {
            var s = archive.CreateSession(Pixels.Solid(40 + i, 30, Colors.White), new DateTimeOffset(2026, 12, 10 + i, 9, 30, 0, TimeSpan.Zero));
            Assert.True(await archive.CreateEntryAsync(s));
            sessions.Add(s);
        }

        return (archive, sessions);
    }

    private static HistoryViewModel Create(CaptureArchive archive, FakeEditors editors, FakeDialogs dialogs) =>
        new(archive, editors, new FakeClipboard(), dialogs, new ThumbnailService(NullLogger<ThumbnailService>.Instance), NullLogger<HistoryViewModel>.Instance);

    [WpfFact]
    public async Task Lists_every_capture_newest_first_with_thumbnails()
    {
        using var temp = new TempFolder();
        var (archive, sessions) = await ArchiveWithCapturesAsync(temp, 3);
        var vm = Create(archive, new FakeEditors(), new FakeDialogs());

        await vm.RefreshAsync();

        Assert.Equal("3 captures", vm.CountText);
        Assert.Equal(sessions.Select(s => s.Entry!.Id).Reverse(), vm.Items.Select(i => i.Entry.Id));
        Assert.All(vm.Items, i => Assert.NotNull(i.Thumbnail));
        Assert.Equal("42 × 30", vm.Items[0].SizeText);
    }

    [WpfFact]
    public async Task Open_opens_the_capture_in_the_editor()
    {
        using var temp = new TempFolder();
        var (archive, sessions) = await ArchiveWithCapturesAsync(temp, 1);
        var editors = new FakeEditors();
        var vm = Create(archive, editors, new FakeDialogs());
        await vm.RefreshAsync();

        await vm.OpenCommand.ExecuteAsync(vm.Items[0]);

        Assert.Equal([sessions[0].Entry!.ProjectFolder], editors.OpenedPaths);
    }

    [WpfFact]
    public async Task Delete_asks_first_and_moves_the_image_and_its_data_away()
    {
        using var temp = new TempFolder();
        var (archive, sessions) = await ArchiveWithCapturesAsync(temp, 2);
        var dialogs = new FakeDialogs { ConfirmAnswer = false };
        var vm = Create(archive, new FakeEditors(), dialogs);
        await vm.RefreshAsync();
        var target = vm.Items[0];

        await vm.DeleteCommand.ExecuteAsync(target);
        Assert.Single(dialogs.Questions);
        Assert.Equal(2, vm.Items.Count); // answered No: nothing happens

        dialogs.ConfirmAnswer = true;
        await vm.DeleteCommand.ExecuteAsync(target);

        Assert.False(File.Exists(target.Entry.ImagePath));
        Assert.False(Directory.Exists(target.Entry.ProjectFolder));
        Assert.Single(vm.Items);
        Assert.Single(archive.GetRecent(10));
        Assert.Equal("1 capture", vm.CountText);
    }

    [WpfFact]
    public async Task A_capture_open_in_an_editor_is_not_deleted()
    {
        using var temp = new TempFolder();
        var (archive, sessions) = await ArchiveWithCapturesAsync(temp, 1);
        var editors = new FakeEditors();
        editors.OpenProjects.Add(sessions[0].Entry!.ProjectFolder);
        var dialogs = new FakeDialogs();
        var vm = Create(archive, editors, dialogs);
        await vm.RefreshAsync();

        await vm.DeleteCommand.ExecuteAsync(vm.Items[0]);

        Assert.Empty(dialogs.Questions);
        Assert.True(File.Exists(sessions[0].Entry!.ImagePath));
        Assert.Contains("open in an editor", vm.StatusMessage);
    }

    [WpfFact]
    public async Task A_new_capture_appears_without_reopening_the_window()
    {
        using var temp = new TempFolder();
        var (archive, _) = await ArchiveWithCapturesAsync(temp, 1);
        var vm = Create(archive, new FakeEditors(), new FakeDialogs());
        await vm.RefreshAsync();

        var s = archive.CreateSession(Pixels.Solid(10, 10, Colors.White), DateTimeOffset.Now.AddDays(1));
        Assert.True(await archive.CreateEntryAsync(s));
        await vm.RefreshAsync(); // EntriesChanged starts this too; awaiting it here makes the test deterministic

        Assert.Equal(2, vm.Items.Count);
        Assert.Equal(s.Entry!.Id, vm.Items[0].Entry.Id);
    }
}

internal sealed class FakeClipboard : IClipboardService
{
    public List<BitmapSource> Images { get; } = [];

    public Task<bool> SetImageAsync(BitmapSource image)
    {
        Images.Add(image);
        return Task.FromResult(true);
    }

    public List<string> Texts { get; } = [];

    public Task<bool> SetTextAsync(string text)
    {
        Texts.Add(text);
        return Task.FromResult(true);
    }
}
