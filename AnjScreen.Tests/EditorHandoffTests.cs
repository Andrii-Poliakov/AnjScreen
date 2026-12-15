using AnjScreen.Models;
using AnjScreen.Services;
using AnjScreen.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace AnjScreen.Tests;

public class EditorHandoffTests
{
    [WpfFact]
    public async Task Open_in_editor_from_a_capture_asks_for_hidden_panels()
    {
        using var temp = new TempFolder();
        var bounds = new PixelRect(0, 0, 100, 60);
        var snapshot = new ScreenSnapshot(bounds, new byte[100 * 60 * 4], [new MonitorInfo(bounds, 1, true)]);
        var settings = new FakeSettings(temp.Path);
        var archive = new CaptureArchive(settings, NullLogger<CaptureArchive>.Instance);
        var editors = new FakeEditors();
        var vm = new CaptureOverlayViewModel(snapshot, archive, new FakeExport(), editors, new FakeScreen(), settings, new FakeColors(),
            NullLogger<CaptureOverlayViewModel>.Instance);
        bool closed = false;
        vm.CloseRequested += (_, _) => closed = true;

        vm.Selection = new PixelRect(10, 10, 40, 20);
        await vm.CommitSelectionAsync();
        vm.OpenEditorCommand.Execute(null);

        var (session, hidePanels) = Assert.Single(editors.Opened);
        Assert.True(hidePanels);
        Assert.Same(vm.Session, session);
        Assert.True(closed);
    }

    [WpfFact]
    public void An_editor_shows_its_panels_unless_asked_otherwise()
    {
        using var temp = new TempFolder();
        var settings = new FakeSettings(temp.Path);
        var archive = new CaptureArchive(settings, NullLogger<CaptureArchive>.Instance);
        var background = Pixels.Solid(40, 30, System.Windows.Media.Colors.White);
        var session = new AnjScreen.Editing.DocumentSession(new CaptureDocument { Id = "t", Width = 40, Height = 30 }, background);
        var editor = new EditorViewModel(session, archive, new FakeExport(), new FakeDialogs(), new FakeEditors(), settings, new FakeColors());

        Assert.True(editor.ArePanelsVisible);
    }
}
