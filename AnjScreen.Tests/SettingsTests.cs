using AnjScreen.Models;
using AnjScreen.Services;
using AnjScreen.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace AnjScreen.Tests;

internal sealed class FakeHotkeys : IHotkeyService
{
    public HashSet<Hotkey> TakenByOtherApps { get; } = [];

    public int SuspendCount { get; private set; }

    public int ResumeCount { get; private set; }

    public event EventHandler<HotkeyAction>? Pressed { add { } remove { } }

    public IReadOnlyList<HotkeyAction> Failed => [];

    public IReadOnlyList<HotkeyAction> Apply(AppSettings settings) => [];

    public void Suspend() => SuspendCount++;

    public void Resume() => ResumeCount++;

    public bool IsAvailable(Hotkey hotkey) => !TakenByOtherApps.Contains(hotkey);

    public void Dispose()
    {
    }
}

internal sealed class FakeStartup : IStartupService
{
    public bool IsEnabled { get; private set; }

    public bool Allow { get; set; } = true;

    public bool SetEnabled(bool enabled)
    {
        if (Allow)
        {
            IsEnabled = enabled;
        }

        return Allow;
    }
}

internal sealed class FakeDialogs : IDialogService
{
    public string? NextFolder { get; set; }

    public string? PickSaveImagePath(string defaultFileName, ImageFileFormat defaultFormat) => null;

    public string? PickOpenImagePath(string? initialFolder) => null;

    public string? PickFolder(string? initialFolder) => NextFolder;

    public void ShowError(string message)
    {
    }

    public void RevealInExplorer(string path)
    {
    }

    public List<string> OpenedLinks { get; } = [];

    public void OpenLink(string uri) => OpenedLinks.Add(uri);

    public bool ConfirmAnswer { get; set; } = true;

    public List<string> Questions { get; } = [];

    public bool Confirm(string message)
    {
        Questions.Add(message);
        return ConfirmAnswer;
    }
}

internal sealed class FakeColors : IColorPickerService
{
    public RgbColor? NextChoice { get; set; }

    public bool IsPicking => false;

    public void StartPick()
    {
    }

    public RgbColor? ChooseColor(RgbColor initial) => NextChoice;
}

public class HotkeyTests
{
    [Theory]
    [InlineData(HotkeyModifiers.None, 0x2Cu, true)]                          // PrtScn
    [InlineData(HotkeyModifiers.None, 0x7Bu, true)]                          // F12
    [InlineData(HotkeyModifiers.None, 0x50u, false)]                         // P alone
    [InlineData(HotkeyModifiers.Win, 0x50u, false)]                          // Win+P belongs to Windows
    [InlineData(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x50u, true)] // Ctrl+Alt+P
    [InlineData(HotkeyModifiers.Control, 0x11u, false)]                      // Ctrl on its own
    [InlineData(HotkeyModifiers.Shift, 0x20u, true)]                         // Shift+Space
    public void IsValid_requires_a_modifier_for_typing_keys(HotkeyModifiers modifiers, uint vk, bool expected)
    {
        Assert.Equal(expected, new Hotkey(modifiers, vk).IsValid);
    }

    [Fact]
    public void Names_cover_common_keys()
    {
        Assert.Equal("Ctrl+Shift+Num5", new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x65).ToString());
        Assert.Equal("Alt+Insert", new Hotkey(HotkeyModifiers.Alt, 0x2D).ToString());
        Assert.Equal("Ctrl+]", new Hotkey(HotkeyModifiers.Control, 0xDD).ToString());
    }

    [Fact]
    public void Settings_json_does_not_store_derived_values()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(new Hotkey(HotkeyModifiers.Control, 0x50));
        Assert.DoesNotContain("IsValid", json);
    }
}

public class SettingsViewModelTests
{
    private static (SettingsViewModel Vm, FakeSettings Settings, FakeHotkeys Hotkeys, FakeStartup Startup) Create(string folder)
    {
        var settings = new FakeSettings(folder);
        var hotkeys = new FakeHotkeys();
        var startup = new FakeStartup();
        var vm = new SettingsViewModel(settings, hotkeys, startup, new FakeDialogs(), new FakeColors(), NullLogger<SettingsViewModel>.Instance);
        return (vm, settings, hotkeys, startup);
    }

    [Fact]
    public void Loads_current_settings_and_starts_clean()
    {
        using var temp = new TempFolder();
        var (vm, _, _, _) = Create(temp.Path);
        Assert.Equal(temp.Path, vm.CaptureFolder);
        Assert.Equal("PrtScn", vm.Hotkeys[0].Hotkey?.ToString());
        Assert.Equal("Ctrl+Alt+P", vm.Hotkeys[2].Hotkey?.ToString());
        Assert.False(vm.IsDirty);
        Assert.False(vm.ApplyCommand.CanExecute(null));
    }

    [Fact]
    public async Task Apply_saves_every_field()
    {
        using var temp = new TempFolder();
        var (vm, settings, _, startup) = Create(temp.Path);
        string other = Path.Combine(temp.Path, "elsewhere");
        vm.CaptureFolder = other;
        vm.Theme = AppTheme.Dark;
        vm.StartWithWindows = true;
        vm.NotifyOnSave = true;
        vm.ShowMagnifier = false;
        vm.SaveAsFormat = ImageFileFormat.Jpeg;
        vm.JpegQuality = 75;
        vm.AnnotationColor = new RgbColor(1, 2, 3);
        vm.AnnotationThickness = 6;
        vm.FontSize = 28;
        vm.ColorCopyFormat = ColorCopyFormat.CSharpWpf;
        vm.AutoCopyPickedColor = false;
        vm.Hotkeys[2].Hotkey = new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x43);
        Assert.True(vm.ApplyCommand.CanExecute(null));

        Assert.True(await vm.ApplyAsync());

        var s = settings.Current;
        Assert.Equal(other, s.CaptureFolder);
        Assert.True(Directory.Exists(other));
        Assert.Equal(AppTheme.Dark, s.Theme);
        Assert.True(s.StartWithWindows);
        Assert.True(startup.IsEnabled);
        Assert.True(s.NotifyOnSave);
        Assert.False(s.ShowMagnifier);
        Assert.Equal(ImageFileFormat.Jpeg, s.SaveAsFormat);
        Assert.Equal(75, s.JpegQuality);
        Assert.Equal(new RgbColor(1, 2, 3), s.AnnotationColor);
        Assert.Equal(6, s.AnnotationThickness);
        Assert.Equal(28, s.FontSize);
        Assert.Equal(ColorCopyFormat.CSharpWpf, s.ColorCopyFormat);
        Assert.False(s.AutoCopyPickedColor);
        Assert.Equal("Ctrl+Shift+C", s.PickColorHotkey?.ToString());
        Assert.False(vm.IsDirty);
    }

    [Fact]
    public async Task A_shortcut_taken_by_another_app_blocks_saving()
    {
        using var temp = new TempFolder();
        var (vm, settings, hotkeys, _) = Create(temp.Path);
        var taken = new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x4B); // Ctrl+Alt+K
        hotkeys.TakenByOtherApps.Add(taken);

        vm.Hotkeys[0].Hotkey = taken;

        Assert.Equal("In use by another app.", vm.Hotkeys[0].Error);
        Assert.False(await vm.ApplyAsync());
        Assert.True(vm.StatusIsError);
        Assert.Equal("PrtScn", settings.Current.CaptureRegionHotkey?.ToString()); // unchanged

        vm.Hotkeys[0].ClearCommand.Execute(null); // no shortcut is allowed
        Assert.Null(vm.Hotkeys[0].Error);
        Assert.True(await vm.ApplyAsync());
        Assert.Null(settings.Current.CaptureRegionHotkey);
    }

    [Fact]
    public async Task A_saved_shortcut_that_another_app_took_later_only_warns()
    {
        using var temp = new TempFolder();
        var settings = new FakeSettings(temp.Path);
        var hotkeys = new FakeHotkeys();
        hotkeys.TakenByOtherApps.Add(settings.Current.CaptureFullScreenHotkey!); // Shift+PrtScn, e.g. held by another screenshot tool
        var vm = new SettingsViewModel(settings, hotkeys, new FakeStartup(), new FakeDialogs(), new FakeColors(), NullLogger<SettingsViewModel>.Instance);
        vm.OnOpened();

        Assert.StartsWith("In use by another app", vm.Hotkeys[1].Error);
        Assert.False(vm.Hotkeys[1].IsBlocking);
        vm.FontSize = 24; // unrelated settings can still be saved
        Assert.True(await vm.ApplyAsync());
        Assert.Equal(24, settings.Current.FontSize);

        vm.Hotkeys[1].Hotkey = new Hotkey(HotkeyModifiers.Control, 0x2C);
        vm.Hotkeys[1].Hotkey = settings.Current.CaptureFullScreenHotkey; // back to the saved value: still only a warning
        Assert.False(vm.HasErrors);
    }

    [Fact]
    public void The_same_shortcut_twice_is_flagged_on_both_rows()
    {
        using var temp = new TempFolder();
        var (vm, _, _, _) = Create(temp.Path);
        vm.Hotkeys[1].Hotkey = vm.Hotkeys[0].Hotkey;
        Assert.Contains("Capture region", vm.Hotkeys[1].Error);
        Assert.Contains("Capture full screen", vm.Hotkeys[0].Error);
        Assert.True(vm.HasErrors);

        vm.Hotkeys[1].ResetToDefaultCommand.Execute(null);
        Assert.False(vm.HasErrors);
    }

    [Fact]
    public async Task An_unwritable_folder_blocks_saving()
    {
        using var temp = new TempFolder();
        var (vm, settings, _, _) = Create(temp.Path);
        string file = Path.Combine(temp.Path, "a-file");
        await File.WriteAllTextAsync(file, "x", TestContext.Current.CancellationToken);

        vm.CaptureFolder = Path.Combine(file, "sub"); // a folder inside a file cannot exist
        Assert.False(await vm.ApplyAsync());
        Assert.NotNull(vm.FolderError);
        Assert.Equal(temp.Path, settings.Current.CaptureFolder);

        vm.CaptureFolder = "relative\\path";
        Assert.False(await vm.ApplyAsync());
        Assert.Contains("full path", vm.FolderError);
    }

    [Fact]
    public async Task Start_with_Windows_failure_is_reported_and_nothing_is_saved()
    {
        using var temp = new TempFolder();
        var (vm, settings, _, startup) = Create(temp.Path);
        startup.Allow = false;
        vm.StartWithWindows = true;
        vm.FontSize = 30;
        Assert.False(await vm.ApplyAsync());
        Assert.True(vm.StatusIsError);
        Assert.Equal(20, settings.Current.FontSize);
    }

    [Fact]
    public void Opening_pauses_shortcuts_and_closing_resumes_them()
    {
        using var temp = new TempFolder();
        var (vm, _, hotkeys, _) = Create(temp.Path);
        vm.OnOpened();
        Assert.Equal(1, hotkeys.SuspendCount);
        vm.OnClosed();
        Assert.Equal(1, hotkeys.ResumeCount);
    }

    [Fact]
    public async Task Folder_validation_accepts_a_new_subfolder()
    {
        using var temp = new TempFolder();
        string sub = Path.Combine(temp.Path, "new", "nested");
        Assert.Null(await SettingsViewModel.ValidateFolderAsync(sub));
        Assert.Empty(Directory.EnumerateFileSystemEntries(sub)); // the write probe is removed
    }
}
