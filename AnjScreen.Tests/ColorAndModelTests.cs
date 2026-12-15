using AnjScreen.Editing;
using AnjScreen.Models;
using AnjScreen.ViewModels;

namespace AnjScreen.Tests;

public class RgbColorTests
{
    [Fact]
    public void ToHex_is_upper_case_with_hash()
    {
        Assert.Equal("#3366CC", new RgbColor(51, 102, 204).ToHex());
        Assert.Equal("#336600", new RgbColor(51, 102, 0).ToHex());
    }

    [Theory]
    [InlineData("#3366CC", 51, 102, 204)]
    [InlineData("3366cc", 51, 102, 204)]
    [InlineData("  #3366Cc  ", 51, 102, 204)]
    [InlineData("#36C", 51, 102, 204)]
    [InlineData("fff", 255, 255, 255)]
    [InlineData("#000000", 0, 0, 0)]
    public void TryParseHex_accepts_short_and_long_forms(string text, byte r, byte g, byte b)
    {
        Assert.True(RgbColor.TryParseHex(text, out var color));
        Assert.Equal(new RgbColor(r, g, b), color);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#")]
    [InlineData("#12")]
    [InlineData("#12345")]
    [InlineData("#1234567")]
    [InlineData("#GG0000")]
    [InlineData("#-12345")]
    public void TryParseHex_rejects_invalid_input(string? text)
    {
        Assert.False(RgbColor.TryParseHex(text, out _));
    }
}

public class CaptureDocumentTests
{
    [Fact]
    public void Json_round_trip_preserves_every_annotation_type_order_visibility_and_style()
    {
        var doc = new CaptureDocument { Id = "2026-12-11_093512_7f3a", Width = 640, Height = 360, Created = new DateTimeOffset(2026, 12, 11, 9, 35, 12, TimeSpan.FromHours(2)) };
        var style = new AnnotationStyle(new RgbColor(1, 2, 3), 5, 0.4, 24);
        Annotation[] items =
        [
            new RectangleAnnotation { Bounds = new RectD(1, 2, 3, 4), Style = style },
            new EllipseAnnotation { Bounds = new RectD(5, 6, 7, 8), IsVisible = false },
            new LineAnnotation { Start = new PointD(1, 1), End = new PointD(9, 9) },
            new ArrowAnnotation { Start = new PointD(2.5, 3.5), End = new PointD(100, 50) },
            new PenAnnotation { Points = [new(0, 0), new(1, 2), new(3, 5)] },
            new HighlighterAnnotation { Points = [new(10, 10), new(20, 10)], Style = style },
            new TextAnnotation { Bounds = new RectD(10, 20, 200, 40), Text = "Line 1\nLine \"2\"", HasBackground = true },
        ];
        foreach (var a in items)
        {
            doc.Add(a);
        }

        var copy = CaptureDocument.FromJson(doc.ToJson());

        Assert.Equal(doc.Id, copy.Id);
        Assert.Equal(640, copy.Width);
        Assert.Equal(360, copy.Height);
        Assert.Equal(doc.Created, copy.Created);
        Assert.Equal(CaptureDocument.CurrentSchemaVersion, copy.SchemaVersion);
        Assert.Equal(items.Select(a => a.GetType()), copy.Annotations.Select(a => a.GetType()));
        Assert.Equal(items.Select(a => a.Id), copy.Annotations.Select(a => a.Id));
        Assert.Equal(items.Select(a => a.IsVisible), copy.Annotations.Select(a => a.IsVisible));
        Assert.Equal(style, copy.Annotations[0].Style);
        Assert.Equal(new RectD(1, 2, 3, 4), ((RectangleAnnotation)copy.Annotations[0]).Bounds);
        Assert.Equal(new PointD(100, 50), ((ArrowAnnotation)copy.Annotations[3]).End);
        Assert.Equal([new(0, 0), new(1, 2), new(3, 5)], ((PenAnnotation)copy.Annotations[4]).Points);
        var text = (TextAnnotation)copy.Annotations[6];
        Assert.Equal("Line 1\nLine \"2\"", text.Text);
        Assert.True(text.HasBackground);
    }

    [Fact]
    public void Json_stores_colors_as_hex_and_types_as_names()
    {
        var doc = new CaptureDocument { Id = "x", Width = 1, Height = 1 };
        doc.Add(new ArrowAnnotation { Style = new AnnotationStyle(new RgbColor(51, 102, 204), 2) });
        string json = doc.ToJson();
        Assert.Contains("\"#3366CC\"", json);
        Assert.Contains("\"type\": \"arrow\"", json);
        Assert.Contains("\"schemaVersion\": 1", json);
    }

    [Fact]
    public void FromJson_rejects_newer_schema_and_missing_size()
    {
        Assert.Throws<System.Text.Json.JsonException>(() => CaptureDocument.FromJson("""{"schemaVersion":99,"width":1,"height":1}"""));
        Assert.Throws<System.Text.Json.JsonException>(() => CaptureDocument.FromJson("""{"schemaVersion":1,"width":0,"height":1}"""));
    }

    [Fact]
    public void Clone_is_deep_and_keeps_the_id()
    {
        var pen = new PenAnnotation { Points = [new(1, 1)] };
        var clone = (PenAnnotation)pen.Clone();
        clone.Points.Add(new(2, 2));
        Assert.Equal(pen.Id, clone.Id);
        Assert.Single(pen.Points);
    }
}

public class UndoStackTests
{
    private static (CaptureDocument Doc, UndoStack Undo) Create() => (new CaptureDocument { Width = 100, Height = 100 }, new UndoStack());

    [Fact]
    public void Add_undo_redo()
    {
        var (doc, undo) = Create();
        var rect = new RectangleAnnotation { Bounds = new RectD(0, 0, 10, 10) };
        undo.Execute(new AddAnnotationCommand(doc, rect));
        Assert.Single(doc.Annotations);
        undo.Undo();
        Assert.Empty(doc.Annotations);
        undo.Redo();
        Assert.Same(rect, Assert.Single(doc.Annotations));
    }

    [Fact]
    public void Modify_restores_geometry_style_visibility_and_text()
    {
        var (doc, undo) = Create();
        var text = new TextAnnotation { Bounds = new RectD(0, 0, 50, 20), Text = "before" };
        doc.Add(text);
        var before = text.Clone();
        text.Offset(5, 5);
        text.Text = "after";
        text.IsVisible = false;
        text.Style = text.Style with { Color = RgbColor.White };
        undo.Push(new ModifyAnnotationCommand(doc, text, before, text.Clone(), "Edit"));

        undo.Undo();
        Assert.Equal(new RectD(0, 0, 50, 20), text.Bounds);
        Assert.Equal("before", text.Text);
        Assert.True(text.IsVisible);
        Assert.Equal(AnnotationStyle.Default, text.Style);

        undo.Redo();
        Assert.Equal(new RectD(5, 5, 50, 20), text.Bounds);
        Assert.Equal("after", text.Text);
        Assert.False(text.IsVisible);
    }

    [Fact]
    public void Remove_and_reorder_are_undoable_and_keep_positions()
    {
        var (doc, undo) = Create();
        Annotation a = new RectangleAnnotation(), b = new EllipseAnnotation(), c = new LineAnnotation();
        doc.Add(a);
        doc.Add(b);
        doc.Add(c);

        undo.Execute(new RemoveAnnotationCommand(doc, b));
        Assert.Equal([a, c], doc.Annotations);
        undo.Undo();
        Assert.Equal([a, b, c], doc.Annotations);

        undo.Execute(new ReorderAnnotationCommand(doc, a, 2));
        Assert.Equal([b, c, a], doc.Annotations);
        undo.Undo();
        Assert.Equal([a, b, c], doc.Annotations);
    }

    [Fact]
    public void New_command_clears_redo()
    {
        var (doc, undo) = Create();
        undo.Execute(new AddAnnotationCommand(doc, new RectangleAnnotation()));
        undo.Undo();
        Assert.True(undo.CanRedo);
        undo.Execute(new AddAnnotationCommand(doc, new EllipseAnnotation()));
        Assert.False(undo.CanRedo);
    }

    [Fact]
    public void A_pen_drag_is_one_undo_step()
    {
        var (doc, undo) = Create();
        var pen = (PenAnnotation)AnnotationFactory.Create(ToolKind.Pen, AnnotationStyle.Default, new PointD(0, 0))!;
        doc.Add(pen);
        for (int i = 1; i <= 50; i++)
        {
            AnnotationFactory.Update(pen, new PointD(0, 0), new PointD(i * 2, i), constrain: false);
        }

        undo.Push(new AddAnnotationCommand(doc, pen, doc.IndexOf(pen)));
        Assert.Equal(1, undo.UndoCount);
        Assert.True(pen.Points.Count > 10);
        undo.Undo();
        Assert.Empty(doc.Annotations);
    }
}

public class EditingGeometryTests
{
    [Fact]
    public void Shift_constrains_box_to_square_and_segment_to_45_degrees()
    {
        var rect = (RectangleAnnotation)AnnotationFactory.Create(ToolKind.Rectangle, AnnotationStyle.Default, new PointD(10, 10))!;
        AnnotationFactory.Update(rect, new PointD(10, 10), new PointD(40, 20), constrain: true);
        Assert.Equal(new RectD(10, 10, 30, 30), rect.Bounds);

        var snapped = AnnotationFactory.SnapAngle(new PointD(0, 0), new PointD(100, 90));
        Assert.Equal(snapped.X, snapped.Y, 6);
    }

    [Fact]
    public void Tiny_shapes_are_degenerate()
    {
        Assert.True(AnnotationFactory.IsDegenerate(new RectangleAnnotation { Bounds = new RectD(0, 0, 1, 1) }));
        Assert.False(AnnotationFactory.IsDegenerate(new RectangleAnnotation { Bounds = new RectD(0, 0, 10, 1) }));
        Assert.True(AnnotationFactory.IsDegenerate(new ArrowAnnotation { Start = new(0, 0), End = new(1, 0) }));
    }

    [Fact]
    public void Hit_testing_picks_the_topmost_visible_annotation_by_its_outline()
    {
        var doc = new CaptureDocument { Width = 200, Height = 200 };
        var bottom = new RectangleAnnotation { Bounds = new RectD(10, 10, 100, 100) };
        var top = new RectangleAnnotation { Bounds = new RectD(10, 10, 100, 100) };
        doc.Add(bottom);
        doc.Add(top);

        Assert.Same(top, HitTesting.FindTopmost(doc, new PointD(10, 50), 3));
        top.IsVisible = false;
        Assert.Same(bottom, HitTesting.FindTopmost(doc, new PointD(10, 50), 3));
        Assert.Null(HitTesting.FindTopmost(doc, new PointD(60, 60), 3)); // interior of an outline
    }

    [Fact]
    public void Handles_resize_boxes_and_move_endpoints()
    {
        var rect = new RectangleAnnotation { Bounds = new RectD(10, 10, 100, 50) };
        Assert.Equal(HandleKind.BottomRight, HitTesting.FindHandle(rect, new PointD(109, 61), 4));
        HitTesting.ApplyHandle(rect, rect.Clone(), HandleKind.BottomRight, new PointD(200, 100));
        Assert.Equal(new RectD(10, 10, 190, 90), rect.Bounds);

        var arrow = new ArrowAnnotation { Start = new(0, 0), End = new(50, 50) };
        HitTesting.ApplyHandle(arrow, arrow.Clone(), HandleKind.End, new PointD(80, 20));
        Assert.Equal(new PointD(80, 20), arrow.End);
    }

    [Fact]
    public void Recent_titles_are_readable()
    {
        var today = new DateTime(2026, 12, 31);
        Assert.Equal("Today 09:35:12", RecentCaptureViewModel.FormatTitle("2026-12-31_093512_7f3a", today));
        Assert.Equal("not-a-capture", RecentCaptureViewModel.FormatTitle("not-a-capture", today));
    }

    [Fact]
    public void Existing_recent_capture_updates_its_bound_title_across_midnight_and_after_sleep()
    {
        var captureDay = new DateTime(2026, 12, 31);
        var entry = new ArchiveEntry("2026-12-31_235959_7f3a", "project", "image.png", new DateTimeOffset(captureDay));
        var item = new RecentCaptureViewModel(entry, new CommunityToolkit.Mvvm.Input.AsyncRelayCommand<ArchiveEntry?>(_ => Task.CompletedTask));
        item.RefreshTitle(captureDay);
        Assert.Equal("Today 23:59:59", item.Title);

        var notifications = new List<string?>();
        item.PropertyChanged += (_, e) => notifications.Add(e.PropertyName);
        item.RefreshTitle(captureDay.AddDays(1));
        Assert.Equal("Yesterday 23:59:59", item.Title);
        item.RefreshTitle(captureDay.AddDays(1));
        item.RefreshTitle(captureDay.AddDays(4));
        Assert.Equal("2026-12-31 23:59:59", item.Title);
        Assert.Equal([nameof(item.Title), nameof(item.Title)], notifications);
    }
}
