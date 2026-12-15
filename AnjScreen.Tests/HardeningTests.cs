using System.Windows.Media;
using AnjScreen.Editing;
using AnjScreen.Models;
using AnjScreen.Services;
using AnjScreen.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace AnjScreen.Tests;

internal sealed class FakeExport : IExportService
{
    public int Copies { get; private set; }

    /// <summary>Returned by the next copies (a clipboard error), or null for success.</summary>
    public string? CopyError { get; set; }

    public Task<string?> CopyAsync(DocumentSession session)
    {
        Copies++;
        return Task.FromResult(CopyError);
    }

    public Task<string?> SaveAsAsync(DocumentSession session) => Task.FromResult<string?>(null);
}

internal sealed class FakeEditors : IEditorWindowService
{
    public List<(DocumentSession Session, bool HidePanels)> Opened { get; } = [];

    public void Open(DocumentSession session, bool hidePanels = false) => Opened.Add((session, hidePanels));

    public Task OpenPathAsync(string path)
    {
        OpenedPaths.Add(path);
        return Task.CompletedTask;
    }

    public Task FlushAllAsync() => Task.CompletedTask;

    public HashSet<string> OpenProjects { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> OpenedPaths { get; } = [];

    public bool IsOpen(ArchiveEntry entry) => OpenProjects.Contains(entry.ProjectFolder);
}

internal sealed class FakeScreen : IScreenCaptureService
{
    public ScreenSnapshot CaptureDesktop() => throw new NotSupportedException();

    public IReadOnlyList<MonitorInfo> GetMonitors() => [];

    public (int X, int Y) GetCursorPosition() => (10, 10);

    public void SetCursorPosition(int x, int y)
    {
    }
}

public class QuickCopyTests
{
    private static (CaptureOverlayViewModel Vm, FakeExport Export, CaptureArchive Archive) Create(string folder)
    {
        var bounds = new PixelRect(0, 0, 100, 60);
        var snapshot = new ScreenSnapshot(bounds, new byte[100 * 60 * 4], [new MonitorInfo(bounds, 1, true)]);
        var settings = new FakeSettings(folder);
        var archive = new CaptureArchive(settings, NullLogger<CaptureArchive>.Instance);
        var export = new FakeExport();
        var vm = new CaptureOverlayViewModel(snapshot, archive, export, new FakeEditors(), new FakeScreen(), settings, new FakeColors(),
            NullLogger<CaptureOverlayViewModel>.Instance);
        return (vm, export, archive);
    }

    [WpfFact]
    public async Task Ctrl_drag_copies_and_closes_on_release_and_still_archives()
    {
        using var temp = new TempFolder();
        var (vm, export, archive) = Create(temp.Path);
        bool closed = false;
        vm.CloseRequested += (_, _) => closed = true;

        vm.QuickCopy = true; // Ctrl was down when the drag started
        vm.Selection = new PixelRect(10, 10, 40, 20);
        Assert.EndsWith(CaptureOverlayViewModel.QuickCopySuffix, vm.SizeText);

        await vm.CommitSelectionAsync();

        Assert.Equal(1, export.Copies);
        Assert.True(closed);
        var entry = Assert.Single(archive.GetRecent(10));
        Assert.True(File.Exists(entry.OriginalPath));
    }

    [WpfFact]
    public async Task A_normal_drag_keeps_the_overlay_open_for_annotating()
    {
        using var temp = new TempFolder();
        var (vm, export, _) = Create(temp.Path);
        bool closed = false;
        vm.CloseRequested += (_, _) => closed = true;

        vm.Selection = new PixelRect(10, 10, 40, 20);
        Assert.DoesNotContain(CaptureOverlayViewModel.QuickCopySuffix, vm.SizeText);
        await vm.CommitSelectionAsync();

        Assert.Equal(0, export.Copies);
        Assert.False(closed);
        Assert.Equal(OverlayStage.Annotating, vm.Stage);
    }

    [WpfFact]
    public async Task Quick_copy_with_a_busy_clipboard_keeps_the_overlay_open_with_the_error()
    {
        using var temp = new TempFolder();
        var (vm, export, _) = Create(temp.Path);
        export.CopyError = "The clipboard is busy. Try again.";
        bool closed = false;
        vm.CloseRequested += (_, _) => closed = true;

        vm.QuickCopy = true;
        vm.Selection = new PixelRect(10, 10, 40, 20);
        await vm.CommitSelectionAsync();

        Assert.False(closed);
        Assert.Equal(export.CopyError, vm.StatusMessage);
        Assert.Equal(OverlayStage.Annotating, vm.Stage); // the user can press Ctrl+C again
    }

    [WpfFact]
    public async Task Quick_copy_still_copies_when_the_history_folder_cannot_be_written()
    {
        using var temp = new TempFolder();
        string blocker = Path.Combine(temp.Path, "not-a-folder");
        await File.WriteAllTextAsync(blocker, "x");
        var (vm, export, _) = Create(blocker);

        vm.QuickCopy = true;
        vm.Selection = new PixelRect(10, 10, 40, 20);
        await vm.CommitSelectionAsync();

        Assert.Equal(1, export.Copies);
        Assert.NotNull(vm.Session!.SaveError);
    }

    [WpfFact]
    public async Task A_quick_copy_click_without_a_region_cancels_and_writes_nothing()
    {
        using var temp = new TempFolder();
        var (vm, export, archive) = Create(temp.Path);
        vm.QuickCopy = true;
        vm.Selection = new PixelRect(10, 10, 0, 0);

        await vm.CommitSelectionAsync();

        Assert.Equal(0, export.Copies);
        Assert.Empty(archive.GetRecent(10));
    }
}

public class SaveErrorTests
{
    private static async Task<(DocumentSession Session, CaptureArchive Archive, FakeSettings Settings, string Blocker)> FailingCaptureAsync(TempFolder temp)
    {
        string blocker = Path.Combine(temp.Path, "not-a-folder");
        await File.WriteAllTextAsync(blocker, "a file where the history folder should be");
        var settings = new FakeSettings(blocker);
        var archive = new CaptureArchive(settings, NullLogger<CaptureArchive>.Instance);
        var session = archive.CreateSession(Pixels.Solid(10, 10, Colors.White), DateTimeOffset.Now);
        Assert.False(await archive.CreateEntryAsync(session));
        return (session, archive, settings, blocker);
    }

    [WpfFact]
    public async Task Choosing_another_folder_saves_there_and_new_captures_follow()
    {
        using var temp = new TempFolder();
        var (session, archive, settings, blocker) = await FailingCaptureAsync(temp);
        string good = Path.Combine(temp.Path, "good");
        var vm = new SaveErrorViewModel(session, archive, new FakeDialogs { NextFolder = good }, settings);
        bool closed = false;
        vm.CloseRequested += (_, _) => closed = true;
        Assert.Contains(blocker, vm.Message);

        await vm.ChooseFolderCommand.ExecuteAsync(null);

        Assert.True(closed);
        Assert.Null(session.SaveError);
        Assert.Equal(good, Path.GetDirectoryName(session.Entry!.ImagePath));
        Assert.True(File.Exists(session.Entry.DocumentPath));
        Assert.Equal(good, settings.Current.CaptureFolder); // the broken history folder is replaced
    }

    [WpfFact]
    public async Task A_folder_that_fails_too_keeps_the_window_open_with_a_message()
    {
        using var temp = new TempFolder();
        var (session, archive, settings, blocker) = await FailingCaptureAsync(temp);
        var vm = new SaveErrorViewModel(session, archive, new FakeDialogs { NextFolder = blocker }, settings);
        bool closed = false;
        vm.CloseRequested += (_, _) => closed = true;

        await vm.ChooseFolderCommand.ExecuteAsync(null);

        Assert.False(closed);
        Assert.NotNull(vm.StatusMessage);
        Assert.NotNull(session.SaveError);
        Assert.False(vm.IsBusy);
    }

    [WpfFact]
    public async Task Cancelling_the_folder_picker_changes_nothing()
    {
        using var temp = new TempFolder();
        var (session, archive, settings, blocker) = await FailingCaptureAsync(temp);
        var vm = new SaveErrorViewModel(session, archive, new FakeDialogs { NextFolder = null }, settings);

        await vm.ChooseFolderCommand.ExecuteAsync(null);

        Assert.Null(session.Entry);
        Assert.Equal(blocker, settings.Current.CaptureFolder);
    }

    [WpfFact]
    public async Task Retry_saves_once_the_problem_is_gone()
    {
        using var temp = new TempFolder();
        var (session, archive, settings, blocker) = await FailingCaptureAsync(temp);
        var vm = new SaveErrorViewModel(session, archive, new FakeDialogs(), settings);
        bool closed = false;
        vm.CloseRequested += (_, _) => closed = true;

        await vm.RetryCommand.ExecuteAsync(null);
        Assert.False(closed);
        Assert.Equal("Still not saved.", vm.StatusMessage);

        File.Delete(blocker); // e.g. the drive is back
        await vm.RetryCommand.ExecuteAsync(null);
        Assert.True(closed);
        Assert.True(File.Exists(session.Entry!.ImagePath));
    }

    [WpfFact]
    public async Task Moving_a_capture_saved_elsewhere_leaves_the_history_folder_setting_alone()
    {
        using var temp = new TempFolder();
        string first = Path.Combine(temp.Path, "first");
        var settings = new FakeSettings(first);
        var archive = new CaptureArchive(settings, NullLogger<CaptureArchive>.Instance);
        var session = archive.CreateSession(Pixels.Solid(10, 10, Colors.White), DateTimeOffset.Now);
        Assert.True(await archive.CreateEntryAsync(session));

        // History now points elsewhere, and the capture's own folder breaks (a removed drive, say).
        string current = Path.Combine(temp.Path, "current");
        await settings.SaveAsync(settings.Current with { CaptureFolder = current });
        Directory.Delete(first, recursive: true);
        await File.WriteAllTextAsync(first, "x");
        session.Document.Add(new RectangleAnnotation { Bounds = new RectD(1, 1, 5, 5) });
        Assert.False(await archive.SaveNowAsync(session));

        string rescue = Path.Combine(temp.Path, "rescue");
        var vm = new SaveErrorViewModel(session, archive, new FakeDialogs { NextFolder = rescue }, settings);
        Assert.Equal(first, vm.FailingFolder);
        await vm.ChooseFolderCommand.ExecuteAsync(null);

        Assert.Equal(rescue, Path.GetDirectoryName(session.Entry!.ImagePath));
        Assert.Single(CaptureDocument.FromJson(await File.ReadAllTextAsync(session.Entry.DocumentPath)).Annotations);
        Assert.Equal(current, settings.Current.CaptureFolder);
    }
}

public class KeyboardSettingsLinkTests
{
    [WpfFact]
    public void Settings_opens_the_Windows_keyboard_page()
    {
        using var temp = new TempFolder();
        var dialogs = new FakeDialogs();
        var vm = new SettingsViewModel(new FakeSettings(temp.Path), new FakeHotkeys(), new FakeStartup(), dialogs, new FakeColors(),
            NullLogger<SettingsViewModel>.Instance);

        vm.OpenKeyboardSettingsCommand.Execute(null);

        Assert.Equal(["ms-settings:easeofaccess-keyboard"], dialogs.OpenedLinks);
    }
}
