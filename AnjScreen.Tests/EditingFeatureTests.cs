using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AnjScreen.Controls;
using AnjScreen.Editing;
using AnjScreen.Models;
using AnjScreen.Rendering;
using AnjScreen.Services;
using AnjScreen.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace AnjScreen.Tests;

internal static class Sessions
{
    public static DocumentSession Create(int width = 200, int height = 100) =>
        new(new CaptureDocument { Id = "test", Width = width, Height = height }, Pixels.Solid(width, height, Colors.White));

    public static AnnotationToolbarViewModel Tools(DocumentSession session) =>
        new(RgbColor.Red, 4, 20) { Session = session };
}

public class TextLayoutTests
{
    [WpfFact]
    public void Auto_size_text_grows_with_the_longest_line_and_never_wraps()
    {
        var text = new TextAnnotation { Text = "Hi", Bounds = new RectD(10, 20, 0, 0) };
        AnnotationRenderer.FitText(text);
        double shortWidth = text.Bounds.Width;
        double oneLineHeight = text.Bounds.Height;

        text.Text = "Hello, a much longer line";
        AnnotationRenderer.FitText(text);
        Assert.True(text.Bounds.Width > shortWidth);
        Assert.Equal(oneLineHeight, text.Bounds.Height); // still one line

        text.Text = "Two\nlines";
        AnnotationRenderer.FitText(text);
        Assert.True(text.Bounds.Height > oneLineHeight * 1.5);
        Assert.Equal((10.0, 20.0), (text.Bounds.X, text.Bounds.Y)); // top-left stays
    }

    [WpfFact]
    public void Fixed_width_text_wraps_and_keeps_its_width()
    {
        var text = new TextAnnotation { Text = "word word word word word word word word", AutoSize = false, Bounds = new RectD(0, 0, 80, 10) };
        AnnotationRenderer.FitText(text);
        Assert.Equal(80, text.Bounds.Width);
        Assert.True(text.Bounds.Height > text.Style.FontSize * 2); // wrapped onto several lines
    }

    [WpfFact]
    public void Empty_text_still_has_room_for_the_caret()
    {
        var text = new TextAnnotation { Bounds = new RectD(0, 0, 0, 0) };
        AnnotationRenderer.FitText(text);
        Assert.True(text.Bounds.Width >= text.Style.FontSize);
        Assert.True(text.Bounds.Height >= text.Style.FontSize);
    }

    [Fact]
    public void Text_round_trips_through_json_as_text()
    {
        var doc = new CaptureDocument { Id = "x", Width = 10, Height = 10 };
        doc.Add(new TextAnnotation { Text = "Line 1\nLine 2", HasBackground = true, AutoSize = false, Bounds = new RectD(1, 2, 30, 40) });

        string json = doc.ToJson();
        var text = Assert.IsType<TextAnnotation>(Assert.Single(CaptureDocument.FromJson(json).Annotations));

        Assert.Contains("Line 1\\nLine 2", json);
        Assert.Equal("Line 1\nLine 2", text.Text);
        Assert.True(text.HasBackground);
        Assert.False(text.AutoSize);
        Assert.Equal(new RectD(1, 2, 30, 40), text.Bounds);
    }
}

public class InPlaceTextEditingTests
{
    private static (AnnotationCanvas Canvas, TextBox Editor, DocumentSession Session) CreateCanvas()
    {
        var session = Sessions.Create();
        var canvas = new AnnotationCanvas { Session = session, Tools = Sessions.Tools(session) };
        var editor = (TextBox)VisualTreeHelper.GetChild(canvas, 3);
        return (canvas, editor, session);
    }

    private static TextAnnotation AddText(DocumentSession session, string text = "")
    {
        var annotation = new TextAnnotation { Text = text, Bounds = new RectD(10, 10, 0, 0) };
        AnnotationRenderer.FitText(annotation);
        session.Document.Add(annotation);
        return annotation;
    }

    [WpfFact]
    public void Typing_a_new_text_is_one_undo_step()
    {
        var (canvas, editor, session) = CreateCanvas();
        var text = AddText(session);

        canvas.BeginTextEdit(text, isNew: true);
        Assert.Same(text, session.EditingText);
        editor.Text = "H";
        editor.Text = "He";
        editor.Text = "Hello";
        Assert.Equal("Hello", text.Text);
        Assert.Equal(0, session.UndoStack.UndoCount); // nothing recorded while typing

        Assert.True(canvas.CommitTextEdit());
        Assert.Null(session.EditingText);
        Assert.Equal(1, session.UndoStack.UndoCount);

        session.UndoStack.Undo();
        Assert.Empty(session.Document.Annotations);
        session.UndoStack.Redo();
        Assert.Equal("Hello", Assert.IsType<TextAnnotation>(Assert.Single(session.Document.Annotations)).Text);
    }

    [WpfFact]
    public void A_new_text_left_empty_disappears_without_an_undo_step()
    {
        var (canvas, _, session) = CreateCanvas();
        var text = AddText(session);

        canvas.BeginTextEdit(text, isNew: true);
        Assert.True(canvas.CommitTextEdit());

        Assert.Empty(session.Document.Annotations);
        Assert.Equal(0, session.UndoStack.UndoCount);
    }

    [WpfFact]
    public void Editing_existing_text_is_one_undo_step_that_restores_the_old_text()
    {
        var (canvas, editor, session) = CreateCanvas();
        var text = AddText(session, "Old");

        canvas.BeginTextEdit(text, isNew: false);
        editor.Text = "New text";
        canvas.CommitTextEdit();

        Assert.Equal(1, session.UndoStack.UndoCount);
        session.UndoStack.Undo();
        Assert.Equal("Old", text.Text);
        session.UndoStack.Redo();
        Assert.Equal("New text", text.Text);
    }

    [WpfFact]
    public void Emptying_existing_text_deletes_it_and_undo_brings_it_back()
    {
        var (canvas, editor, session) = CreateCanvas();
        var text = AddText(session, "Keep me");

        canvas.BeginTextEdit(text, isNew: false);
        editor.Text = string.Empty;
        canvas.CommitTextEdit();

        Assert.Empty(session.Document.Annotations);
        session.UndoStack.Undo();
        Assert.Equal("Keep me", Assert.IsType<TextAnnotation>(Assert.Single(session.Document.Annotations)).Text);
    }

    [WpfFact]
    public void Commit_requests_from_the_session_finish_typing()
    {
        var (canvas, editor, session) = CreateCanvas();
        var text = AddText(session);
        canvas.BeginTextEdit(text, isNew: true);
        editor.Text = "Typed";

        session.CommitPendingEdits(); // what undo, copy, save and the editor handoff do first

        Assert.False(canvas.IsEditingText);
        Assert.Equal(1, session.UndoStack.UndoCount);
    }

    [WpfFact]
    public void Restyling_text_while_typing_changes_it_live_and_stays_in_the_same_undo_step()
    {
        var (canvas, editor, session) = CreateCanvas();
        var tools = canvas.Tools!;
        var text = AddText(session);
        canvas.BeginTextEdit(text, isNew: true);
        editor.Text = "Styled";
        double smallWidth = text.Bounds.Width;

        tools.SetFontSizeCommand.Execute(tools.FontSizes.Last()); // 32 px
        tools.SetColorCommand.Execute(tools.Swatches[4]);          // blue
        tools.ToggleTextBackgroundCommand.Execute(null);

        Assert.True(canvas.IsEditingText);
        Assert.Equal(32, text.Style.FontSize);
        Assert.Equal(tools.Swatches[4].Color, text.Style.Color);
        Assert.True(text.HasBackground);
        Assert.True(text.Bounds.Width > smallWidth); // refitted to the bigger font
        Assert.Equal(0, session.UndoStack.UndoCount);

        canvas.CommitTextEdit();
        Assert.Equal(1, session.UndoStack.UndoCount);
    }
}

public class ToolbarTextAndOrderTests
{
    [WpfFact]
    public void Text_context_follows_the_tool_and_the_selection()
    {
        var session = Sessions.Create();
        var tools = Sessions.Tools(session);
        var text = new TextAnnotation { Text = "t", Bounds = new RectD(0, 0, 20, 20) };
        var rect = new RectangleAnnotation { Bounds = new RectD(0, 0, 20, 20) };
        session.Document.Add(text);
        session.Document.Add(rect);

        Assert.False(tools.IsTextContext);
        tools.SelectToolCommand.Execute(ToolKind.Text);
        Assert.True(tools.IsTextContext);
        tools.SelectToolCommand.Execute(ToolKind.Select);
        session.SelectedAnnotation = text;
        Assert.True(tools.IsTextContext);
        session.SelectedAnnotation = rect;
        Assert.False(tools.IsTextContext);
    }

    [WpfFact]
    public void Font_size_on_selected_text_is_undoable_and_refits_the_box()
    {
        var session = Sessions.Create();
        var tools = Sessions.Tools(session);
        var text = new TextAnnotation { Text = "Size me", Bounds = new RectD(0, 0, 0, 0) };
        AnnotationRenderer.FitText(text);
        session.Document.Add(text);
        session.SelectedAnnotation = text;
        var before = text.Bounds;

        tools.SetFontSizeCommand.Execute(tools.FontSizes.Last());

        Assert.Equal(32, text.Style.FontSize);
        Assert.True(text.Bounds.Width > before.Width);
        session.UndoStack.Undo();
        Assert.Equal(20, text.Style.FontSize);
        Assert.Equal(before, text.Bounds);
    }

    [WpfFact]
    public void Text_background_toggle_is_undoable_for_selected_text_and_a_default_otherwise()
    {
        var session = Sessions.Create();
        var tools = Sessions.Tools(session);
        tools.ToggleTextBackgroundCommand.Execute(null);
        Assert.True(tools.TextBackground);
        Assert.Equal(0, session.UndoStack.UndoCount);

        var text = new TextAnnotation { Text = "plate", Bounds = new RectD(0, 0, 20, 20) };
        session.Document.Add(text);
        session.SelectedAnnotation = text;
        tools.ToggleTextBackgroundCommand.Execute(null);
        Assert.True(text.HasBackground);
        session.UndoStack.Undo();
        Assert.False(text.HasBackground);
    }

    [WpfFact]
    public void Bring_forward_and_send_backward_reorder_with_undo()
    {
        var session = Sessions.Create();
        var tools = Sessions.Tools(session);
        var bottom = new RectangleAnnotation();
        var top = new EllipseAnnotation();
        session.Document.Add(bottom);
        session.Document.Add(top);
        session.SelectedAnnotation = bottom;

        tools.BringForwardCommand.Execute(null);
        Assert.Same(bottom, session.Document.Annotations[1]);
        tools.BringForwardCommand.Execute(null); // already on top: nothing happens
        Assert.Equal(1, session.UndoStack.UndoCount);

        session.UndoStack.Undo();
        Assert.Same(bottom, session.Document.Annotations[0]);
        tools.SendBackwardCommand.Execute(null); // already at the bottom
        Assert.Equal(0, session.UndoStack.UndoCount);
    }
}

public class LayersViewModelTests
{
    [WpfFact]
    public void Rows_are_topmost_first_with_readable_labels()
    {
        var session = Sessions.Create();
        session.Document.Add(new RectangleAnnotation());
        session.Document.Add(new TextAnnotation { Text = "A rather long note that keeps going\nand going" });
        session.Document.Add(new ArrowAnnotation());
        var layers = new LayersViewModel(session);

        Assert.Equal(["Arrow", "“A rather long note that…”", "Rectangle"], layers.Items.Select(i => i.Label));
        Assert.Equal("IconArrow", layers.Items[0].IconKey);
        Assert.False(layers.IsEmpty);
    }

    [WpfFact]
    public void Selecting_a_row_selects_the_annotation_and_back()
    {
        var session = Sessions.Create();
        var hidden = new RectangleAnnotation { IsVisible = false };
        var cover = new RectangleAnnotation();
        session.Document.Add(hidden);
        session.Document.Add(cover);
        var layers = new LayersViewModel(session);

        layers.SelectedItem = layers.Items[1];
        Assert.Same(hidden, session.SelectedAnnotation); // hidden and covered, still selectable here

        session.SelectedAnnotation = cover;
        Assert.Same(cover, layers.SelectedItem!.Annotation);
    }

    [WpfFact]
    public void Visibility_toggle_is_undoable()
    {
        var session = Sessions.Create();
        var rect = new RectangleAnnotation();
        session.Document.Add(rect);
        var layers = new LayersViewModel(session);

        layers.Items[0].IsVisible = false;
        Assert.False(rect.IsVisible);
        Assert.False(layers.Items[0].IsVisible);

        session.UndoStack.Undo();
        Assert.True(rect.IsVisible);
        Assert.True(layers.Items[0].IsVisible);
    }

    [WpfFact]
    public void Move_up_and_down_follow_the_list_and_keep_the_selection()
    {
        var session = Sessions.Create();
        var a = new RectangleAnnotation();
        var b = new EllipseAnnotation();
        var c = new LineAnnotation();
        session.Document.Add(a);
        session.Document.Add(b);
        session.Document.Add(c); // list: c, b, a
        var layers = new LayersViewModel(session);

        layers.SelectedItem = layers.Items.Single(i => i.Annotation == a);
        Assert.False(layers.MoveDownCommand.CanExecute(null));
        layers.MoveUpCommand.Execute(null);

        Assert.Equal([c, a, b], layers.Items.Select(i => i.Annotation));
        Assert.Same(a, layers.SelectedItem!.Annotation);
        Assert.Same(a, session.SelectedAnnotation);

        session.UndoStack.Undo();
        Assert.Equal([c, b, a], layers.Items.Select(i => i.Annotation));
    }

    [WpfFact]
    public void Rows_follow_undo_of_add_and_delete_and_text_edits()
    {
        var session = Sessions.Create();
        var layers = new LayersViewModel(session);
        var text = new TextAnnotation { Text = "one" };
        session.UndoStack.Execute(new AddAnnotationCommand(session.Document, text));
        Assert.Single(layers.Items);

        var before = text.Clone();
        var after = (TextAnnotation)text.Clone();
        after.Text = "two";
        session.UndoStack.Execute(new ModifyAnnotationCommand(session.Document, text, before, after, "Edit text"));
        Assert.Equal("“two”", layers.Items[0].Label);

        session.UndoStack.Undo();
        session.UndoStack.Undo();
        Assert.Empty(layers.Items);
        Assert.True(layers.IsEmpty);
    }
}

public class ZoomTests
{
    [Theory]
    [InlineData(64, 48, -500, 300, 360, 120)]        // Keep the status controls usable for a tiny image.
    [InlineData(600, 400, -600, 300, 600, 400)]      // Move left just enough to fit on this monitor.
    [InlineData(2400, 1800, -1280, 0, 1280, 960)]    // Respect the work area for an oversized image.
    public void Editor_panel_toggle_fits_window_on_its_monitor(double w, double h, double x, double y, double width, double height)
    {
        var bounds = AnjScreen.Views.EditorView.FitWindowBounds(new System.Windows.Point(-500, 300),
            new System.Windows.Size(w, h), new System.Windows.Size(360, 120), new System.Windows.Rect(-1280, 0, 1280, 960));
        Assert.Equal(new System.Windows.Rect(x, y, width, height), bounds);
    }

    [Theory]
    [InlineData(1.0, +1, 1.25)]
    [InlineData(1.0, -1, 0.75)]
    [InlineData(0.8, +1, 1.0)]    // from a fitted zoom to the next preset
    [InlineData(0.8, -1, 0.75)]
    [InlineData(8.0, +1, 8.0)]    // stays at the maximum
    [InlineData(0.1, -1, 0.05)]   // and goes no lower than the minimum
    [InlineData(0.05, -1, 0.05)]
    public void Next_zoom_steps_through_presets(double current, int direction, double expected) =>
        Assert.Equal(expected, EditorViewModel.NextZoom(current, direction), 3);
}

public class ImportImageTests
{
    private static CaptureArchive CreateArchive(string folder) =>
        new(new FakeSettings(folder), NullLogger<CaptureArchive>.Instance) { SaveDelay = TimeSpan.FromMilliseconds(10) };

    private static async Task<string> WriteImageAsync(string folder, string name, BitmapEncoder encoder, BitmapSource image)
    {
        encoder.Frames.Add(BitmapFrame.Create(image));
        string path = Path.Combine(folder, name);
        await using var file = File.Create(path);
        encoder.Save(file);
        return path;
    }

    [WpfFact]
    public async Task A_plain_image_becomes_a_new_capture_and_the_file_is_not_changed()
    {
        using var source = new TempFolder();
        using var history = new TempFolder();
        // 144 DPI on purpose: the capture must still be 1 image pixel per DIP.
        var data = new byte[40 * 30 * 3];
        Array.Fill(data, (byte)0x80);
        var image = BitmapSource.Create(40, 30, 144, 144, PixelFormats.Bgr24, null, data, 40 * 3);
        string path = await WriteImageAsync(source.Path, "photo.jpg", new JpegBitmapEncoder(), image);
        byte[] originalBytes = await File.ReadAllBytesAsync(path);
        var archive = CreateArchive(history.Path);

        var session = await archive.ImportImageAsync(path);

        Assert.Equal((40, 30), (session.Document.Width, session.Document.Height));
        Assert.Equal(96, session.Background.DpiX);
        Assert.Equal(PixelFormats.Bgra32, session.Background.Format);
        var entry = Assert.IsType<ArchiveEntry>(session.Entry);
        Assert.True(File.Exists(entry.DocumentPath));
        Assert.Single(archive.GetRecent(10));
        Assert.Equal(originalBytes, await File.ReadAllBytesAsync(path));
    }

    [WpfFact]
    public async Task Project_folder_is_found_from_the_flattened_png_capture_json_or_original_png()
    {
        using var history = new TempFolder();
        var archive = CreateArchive(history.Path);
        var session = archive.CreateSession(Pixels.Solid(8, 8, Colors.White), DateTimeOffset.Now);
        await archive.CreateEntryAsync(session);
        var entry = session.Entry!;

        Assert.Equal(entry.ProjectFolder, CaptureArchive.TryResolveProjectFolder(entry.ImagePath));
        Assert.Equal(entry.ProjectFolder, CaptureArchive.TryResolveProjectFolder(entry.DocumentPath));
        Assert.Equal(entry.ProjectFolder, CaptureArchive.TryResolveProjectFolder(entry.OriginalPath));

        string other = await WriteImageAsync(history.Path, "unrelated.png", new PngBitmapEncoder(), Pixels.Solid(4, 4, Colors.Black));
        Assert.Null(CaptureArchive.TryResolveProjectFolder(other));
    }

    [Theory]
    [InlineData("a.png", true)]
    [InlineData("a.JPG", true)]
    [InlineData("a.jpeg", true)]
    [InlineData("a.bmp", true)]
    [InlineData("a.gif", false)]
    [InlineData("a.txt", false)]
    public void Importable_extensions(string path, bool expected) =>
        Assert.Equal(expected, CaptureArchive.IsImportableImage(path));
}
