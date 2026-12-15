using System.Collections.ObjectModel;
using AnjScreen.Models;
using AnjScreen.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace AnjScreen.ViewModels;

/// <summary>A value with a display name, for combo boxes.</summary>
public sealed record ChoiceOption<T>(T Value, string Name);

/// <summary>One global shortcut row in Settings.</summary>
public sealed partial class HotkeySettingViewModel : ObservableObject
{
    public HotkeySettingViewModel(HotkeyAction action, string label, Hotkey? hotkey, Hotkey? defaultHotkey)
    {
        Action = action;
        Label = label;
        Hotkey = hotkey;
        DefaultHotkey = defaultHotkey;
    }

    /// <summary>The value currently saved in settings.</summary>
    public Hotkey? SavedHotkey { get; set; }

    public HotkeyAction Action { get; }

    public string Label { get; }

    public Hotkey? DefaultHotkey { get; }

    [ObservableProperty]
    public partial Hotkey? Hotkey { get; set; }

    /// <summary>Why this shortcut cannot be used ("In use by another app"), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? Error { get; set; }

    public bool HasError => Error is not null;

    /// <summary>
    /// Whether the error stops saving. A saved shortcut that another app has since taken only warns, so it
    /// does not block saving unrelated settings; a newly entered one that cannot work blocks.
    /// </summary>
    [ObservableProperty]
    public partial bool IsBlocking { get; set; }

    [RelayCommand]
    private void Clear() => Hotkey = null;

    [RelayCommand]
    private void ResetToDefault() => Hotkey = DefaultHotkey;
}

/// <summary>A copy button the color window may show, with its example text for #3366CC.</summary>
public sealed partial class ColorFormatChoiceViewModel(ColorCopyFormat format) : ObservableObject
{
    public ColorCopyFormat Format { get; } = format;

    public string Name { get; } = ColorFormats.DisplayName(format);

    public string Example { get; } = ColorFormats.Format(ColorFormats.Example, format);

    public string Description { get; } = ColorFormats.Description(format);

    [ObservableProperty]
    public partial bool IsVisible { get; set; }
}

/// <summary>
/// The Settings window: edits a copy of <see cref="AppSettings"/> and commits it with OK/Apply after
/// validating the folder and the shortcuts. Invalid settings are never saved.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settings;
    private readonly IHotkeyService _hotkeys;
    private readonly IStartupService _startup;
    private readonly IDialogService _dialogs;
    private readonly IColorPickerService _colors;
    private readonly ILogger<SettingsViewModel> _logger;
    private bool _loading;

    public SettingsViewModel(
        ISettingsService settings,
        IHotkeyService hotkeys,
        IStartupService startup,
        IDialogService dialogs,
        IColorPickerService colors,
        ILogger<SettingsViewModel> logger)
    {
        _settings = settings;
        _hotkeys = hotkeys;
        _startup = startup;
        _dialogs = dialogs;
        _colors = colors;
        _logger = logger;

        var defaults = new AppSettings();
        Hotkeys =
        [
            new HotkeySettingViewModel(HotkeyAction.CaptureRegion, "Capture region", null, defaults.CaptureRegionHotkey),
            new HotkeySettingViewModel(HotkeyAction.CaptureFullScreen, "Capture full screen", null, defaults.CaptureFullScreenHotkey),
            new HotkeySettingViewModel(HotkeyAction.PickColor, "Pick screen color", null, defaults.PickColorHotkey),
        ];
        VisibleFormatChoices = ColorFormats.All.Select(f => new ColorFormatChoiceViewModel(f)).ToList();
        foreach (var choice in VisibleFormatChoices)
        {
            choice.PropertyChanged += (_, _) =>
            {
                OnPropertyChanged(nameof(HasNoVisibleFormats));
                MarkDirty();
            };
        }

        foreach (var row in Hotkeys)
        {
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(HotkeySettingViewModel.Hotkey))
                {
                    ValidateHotkeys();
                    MarkDirty();
                }
            };
        }

        Load(settings.Current, startup.IsEnabled);
    }

    // ----- General -----

    [ObservableProperty]
    public partial bool StartWithWindows { get; set; }

    public IReadOnlyList<ChoiceOption<AppTheme>> Themes { get; } =
    [
        new(AppTheme.System, "Use the Windows setting"),
        new(AppTheme.Light, "Light"),
        new(AppTheme.Dark, "Dark"),
    ];

    [ObservableProperty]
    public partial AppTheme Theme { get; set; }

    [ObservableProperty]
    public partial bool NotifyOnSave { get; set; }

    // ----- Capture -----

    [ObservableProperty]
    public partial string CaptureFolder { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFolderError))]
    public partial string? FolderError { get; set; }

    public bool HasFolderError => FolderError is not null;

    [ObservableProperty]
    public partial bool ShowMagnifier { get; set; }

    public IReadOnlyList<ChoiceOption<ImageFileFormat>> ImageFormats { get; } =
    [
        new(ImageFileFormat.Png, "PNG (lossless)"),
        new(ImageFileFormat.Jpeg, "JPG"),
        new(ImageFileFormat.Bmp, "BMP"),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsJpeg))]
    public partial ImageFileFormat SaveAsFormat { get; set; }

    public bool IsJpeg => SaveAsFormat == ImageFileFormat.Jpeg;

    [ObservableProperty]
    public partial double JpegQuality { get; set; }

    // ----- Hotkeys -----

    public ObservableCollection<HotkeySettingViewModel> Hotkeys { get; }

    // ----- Annotations -----

    public IReadOnlyList<RgbColor> PresetColors => AnnotationToolbarViewModel.PresetColors;

    [ObservableProperty]
    public partial RgbColor AnnotationColor { get; set; }

    [ObservableProperty]
    public partial double AnnotationThickness { get; set; }

    [ObservableProperty]
    public partial double FontSize { get; set; }

    // ----- Color picker -----

    public IReadOnlyList<ChoiceOption<ColorCopyFormat>> CopyFormats { get; } = ColorFormats.All
        .Select(f => new ChoiceOption<ColorCopyFormat>(f, $"{ColorFormats.DisplayName(f)}  —  {ColorFormats.Format(ColorFormats.Example, f)}"))
        .ToList();

    [ObservableProperty]
    public partial ColorCopyFormat ColorCopyFormat { get; set; }

    [ObservableProperty]
    public partial bool AutoCopyPickedColor { get; set; }

    /// <summary>The copy buttons the color window shows (at least one).</summary>
    public IReadOnlyList<ColorFormatChoiceViewModel> VisibleFormatChoices { get; }

    public bool HasNoVisibleFormats => !VisibleFormatChoices.Any(c => c.IsVisible);

    /// <summary>How many recent colors to keep (0 = off).</summary>
    [ObservableProperty]
    public partial double ColorHistoryLimit { get; set; }

    /// <summary>Colors in each shades row.</summary>
    [ObservableProperty]
    public partial double ShadeCount { get; set; }

    public int MaxColorHistoryLimit => AppSettings.MaxColorHistoryLimit;

    public int MinShadeCount => AppSettings.MinShadeCount;

    public int MaxShadeCount => AppSettings.MaxShadeCount;

    // ----- State -----

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    public partial bool IsDirty { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool StatusIsError { get; set; }

    public bool HasErrors => FolderError is not null || Hotkeys.Any(h => h.IsBlocking) || HasNoVisibleFormats;

    /// <summary>Asks the window to close (after OK or Cancel).</summary>
    public event EventHandler? CloseRequested;

    /// <summary>Called when the window opens: our shortcuts are released so they can be recorded and tested.</summary>
    public void OnOpened()
    {
        _hotkeys.Suspend();
        ValidateHotkeys();
    }

    /// <summary>Called when the window closes: shortcuts are registered again (with the saved values).</summary>
    public void OnClosed() => _hotkeys.Resume();

    /// <summary>Builds the settings to save from the fields (no validation).</summary>
    public AppSettings ToSettings() => _settings.Current with
    {
        CaptureFolder = CaptureFolder.Trim(),
        CaptureRegionHotkey = HotkeyFor(HotkeyAction.CaptureRegion),
        CaptureFullScreenHotkey = HotkeyFor(HotkeyAction.CaptureFullScreen),
        PickColorHotkey = HotkeyFor(HotkeyAction.PickColor),
        AnnotationColor = AnnotationColor,
        AnnotationThickness = Math.Clamp(Math.Round(AnnotationThickness), 1, 40),
        FontSize = Math.Clamp(Math.Round(FontSize), 8, 96),
        ShowMagnifier = ShowMagnifier,
        SaveAsFormat = SaveAsFormat,
        JpegQuality = (int)Math.Clamp(Math.Round(JpegQuality), 10, 100),
        ColorCopyFormat = ColorCopyFormat,
        AutoCopyPickedColor = AutoCopyPickedColor,
        VisibleColorFormats = new(VisibleFormatChoices.Where(c => c.IsVisible).Select(c => c.Format)),
        ColorHistoryLimit = (int)Math.Clamp(Math.Round(ColorHistoryLimit), 0, AppSettings.MaxColorHistoryLimit),
        ShadeCount = (int)Math.Clamp(Math.Round(ShadeCount), AppSettings.MinShadeCount, AppSettings.MaxShadeCount),
        StartWithWindows = StartWithWindows,
        Theme = Theme,
        NotifyOnSave = NotifyOnSave,
    };

    /// <summary>Validates and saves. Returns true when the settings were saved.</summary>
    public async Task<bool> ApplyAsync()
    {
        ValidateHotkeys();
        FolderError = await ValidateFolderAsync(CaptureFolder);
        if (HasErrors)
        {
            SetStatus(FolderError ?? (HasNoVisibleFormats ? "Choose at least one copy button on the Color picker tab." : "Fix the highlighted shortcuts first."), isError: true);
            return false;
        }

        var next = ToSettings();
        if (next.StartWithWindows != _startup.IsEnabled && !_startup.SetEnabled(next.StartWithWindows))
        {
            SetStatus("Windows did not allow changing “Start with Windows”.", isError: true);
            return false;
        }

        try
        {
            await _settings.SaveAsync(next);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Saving settings failed.");
            SetStatus($"Settings could not be saved: {ex.Message}", isError: true);
            return false;
        }

        foreach (var row in Hotkeys)
        {
            row.SavedHotkey = row.Hotkey;
        }

        ValidateHotkeys();
        IsDirty = false;
        SetStatus("Settings saved.", isError: false);
        return true;
    }

    /// <summary>
    /// Checks that the folder can be created and written to. Returns an error message or null.
    /// </summary>
    internal static Task<string?> ValidateFolderAsync(string folder) => Task.Run<string?>(() =>
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return "Choose a folder for captures.";
        }

        try
        {
            string full = Path.GetFullPath(folder.Trim());
            if (!Path.IsPathFullyQualified(folder.Trim()))
            {
                return "Use a full path, for example C:\\Users\\you\\Pictures\\AnjScreen.";
            }

            Directory.CreateDirectory(full);
            string probe = Path.Combine(full, $".anjscreen-write-test-{Guid.NewGuid():N}");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return $"AnjScreen cannot write to this folder: {ex.Message}";
        }
    });

    partial void OnStartWithWindowsChanged(bool value) => MarkDirty();

    partial void OnThemeChanged(AppTheme value) => MarkDirty();

    partial void OnNotifyOnSaveChanged(bool value) => MarkDirty();

    partial void OnCaptureFolderChanged(string value)
    {
        FolderError = null;
        MarkDirty();
    }

    partial void OnShowMagnifierChanged(bool value) => MarkDirty();

    partial void OnSaveAsFormatChanged(ImageFileFormat value) => MarkDirty();

    partial void OnJpegQualityChanged(double value) => MarkDirty();

    partial void OnAnnotationColorChanged(RgbColor value) => MarkDirty();

    partial void OnAnnotationThicknessChanged(double value) => MarkDirty();

    partial void OnFontSizeChanged(double value) => MarkDirty();

    partial void OnColorCopyFormatChanged(ColorCopyFormat value) => MarkDirty();

    partial void OnAutoCopyPickedColorChanged(bool value) => MarkDirty();

    partial void OnColorHistoryLimitChanged(double value) => MarkDirty();

    partial void OnShadeCountChanged(double value) => MarkDirty();

    [RelayCommand]
    private void BrowseFolder()
    {
        string? folder = _dialogs.PickFolder(CaptureFolder);
        if (folder is not null)
        {
            CaptureFolder = folder;
        }
    }

    /// <summary>Windows › Accessibility › Keyboard, where the Print screen key can be given to the Snipping Tool.</summary>
    public const string KeyboardSettingsUri = "ms-settings:easeofaccess-keyboard";

    [RelayCommand]
    private void OpenKeyboardSettings() => _dialogs.OpenLink(KeyboardSettingsUri);

    [RelayCommand]
    private void OpenFolder()
    {
        if (Directory.Exists(CaptureFolder))
        {
            _dialogs.RevealInExplorer(CaptureFolder);
        }
        else
        {
            SetStatus("This folder does not exist yet; it is created on the next capture or when you apply.", isError: false);
        }
    }

    [RelayCommand]
    private void ResetFolder() => CaptureFolder = AppSettings.DefaultCaptureFolder;

    [RelayCommand]
    private void SetAnnotationColor(RgbColor color) => AnnotationColor = color;

    [RelayCommand]
    private void ChooseAnnotationColor()
    {
        if (_colors.ChooseColor(AnnotationColor) is { } color)
        {
            AnnotationColor = color;
        }
    }

    [RelayCommand]
    private async Task Ok()
    {
        if (!IsDirty || await ApplyAsync())
        {
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    [RelayCommand(CanExecute = nameof(IsDirty))]
    private Task Apply() => ApplyAsync();

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(this, EventArgs.Empty);

    private void Load(AppSettings s, bool startWithWindows)
    {
        _loading = true;
        try
        {
            StartWithWindows = startWithWindows;
            Theme = s.Theme;
            NotifyOnSave = s.NotifyOnSave;
            CaptureFolder = s.CaptureFolder;
            ShowMagnifier = s.ShowMagnifier;
            SaveAsFormat = s.SaveAsFormat;
            JpegQuality = s.JpegQuality;
            AnnotationColor = s.AnnotationColor;
            AnnotationThickness = s.AnnotationThickness;
            FontSize = s.FontSize;
            ColorCopyFormat = s.ColorCopyFormat;
            AutoCopyPickedColor = s.AutoCopyPickedColor;
            foreach (var choice in VisibleFormatChoices)
            {
                choice.IsVisible = s.VisibleColorFormats.Contains(choice.Format);
            }

            ColorHistoryLimit = s.ColorHistoryLimit;
            ShadeCount = s.ShadeCount;
            foreach (var row in Hotkeys)
            {
                row.Hotkey = s.GetHotkey(row.Action);
                row.SavedHotkey = row.Hotkey;
            }
        }
        finally
        {
            _loading = false;
        }

        IsDirty = false;
    }

    private Hotkey? HotkeyFor(HotkeyAction action) => Hotkeys.First(h => h.Action == action).Hotkey;

    private void ValidateHotkeys()
    {
        foreach (var row in Hotkeys)
        {
            if (row.Hotkey is not { } hotkey)
            {
                row.Error = null;
            }
            else if (Hotkeys.FirstOrDefault(o => o != row && o.Hotkey == hotkey) is { } other)
            {
                row.Error = $"Also set for “{other.Label}”.";
            }
            else if (!hotkey.IsValid)
            {
                row.Error = "Add Ctrl, Alt or Shift to this key.";
            }
            else if (!_hotkeys.IsAvailable(hotkey))
            {
                bool unchanged = hotkey == row.SavedHotkey;
                row.Error = unchanged
                    ? "In use by another app, so it does not work right now. Choose another shortcut or close that app."
                    : "In use by another app.";
                row.IsBlocking = !unchanged;
                continue;
            }
            else
            {
                row.Error = null;
            }

            row.IsBlocking = row.Error is not null;
        }

        OnPropertyChanged(nameof(HasErrors));
    }

    private void MarkDirty()
    {
        if (!_loading)
        {
            IsDirty = true;
            StatusMessage = string.Empty;
        }
    }

    private void SetStatus(string message, bool isError)
    {
        StatusMessage = message;
        StatusIsError = isError;
    }
}
