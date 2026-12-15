using System.Collections.ObjectModel;
using System.ComponentModel;
using AnjScreen.Models;
using AnjScreen.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnjScreen.ViewModels;

public enum NamedColorOrder { Alphabetical, Hue }

public enum ColorWindowMode
{
    /// <summary>Result of a screen pick: copy buttons, "Pick again" and Close.</summary>
    Picker,

    /// <summary>Choosing a color for something else (annotation, settings): OK and Cancel. Alpha is hidden.</summary>
    Dialog,
}

/// <summary>
/// The color window: the editor, copy buttons (the formats chosen in Settings), recent and favorite colors,
/// shades towards black, white and a chosen color, and the named colors.
/// </summary>
public sealed partial class ColorViewModel : ObservableObject, IDisposable
{
    private readonly IClipboardService _clipboard;
    private readonly ISettingsService _settings;
    private readonly IColorLibrary _library;
    private readonly Func<ArgbColor, ArgbColor?>? _chooseColor;
    private readonly Func<Task<RgbColor?>>? _pickShadeColor;

    public ColorViewModel(
        ArgbColor color,
        ColorWindowMode mode,
        IClipboardService clipboard,
        ISettingsService settings,
        IColorLibrary library,
        Func<ArgbColor, ArgbColor?>? chooseColor = null,
        Func<Task<RgbColor?>>? pickShadeColor = null)
    {
        _clipboard = clipboard;
        _settings = settings;
        _library = library;
        _chooseColor = chooseColor;
        _pickShadeColor = pickShadeColor;
        Mode = mode;
        Editor = new ColorEditorViewModel(color, allowsAlpha: mode == ColorWindowMode.Picker);
        Editor.PropertyChanged += OnEditorPropertyChanged;
        library.Changed += OnLibraryChanged;
        settings.Changed += OnSettingsChanged;
        RefreshCopyFormats();
        RefreshLibrary();
        RefreshShades();
        RefreshNamedColors();
    }

    public ColorWindowMode Mode { get; }

    public bool IsDialog => Mode == ColorWindowMode.Dialog;

    public bool IsPicker => Mode == ColorWindowMode.Picker;

    public ColorEditorViewModel Editor { get; }

    /// <summary>The copy buttons chosen in Settings, in display order.</summary>
    public ObservableCollection<ColorFormatOptionViewModel> CopyFormats { get; } = [];

    public ObservableCollection<ArgbColor> History { get; } = [];

    public ObservableCollection<ArgbColor> Favorites { get; } = [];

    [ObservableProperty]
    public partial bool HasHistory { get; private set; }

    [ObservableProperty]
    public partial bool HasFavorites { get; private set; }

    /// <summary>Whether the edited color is a favorite (the star button).</summary>
    [ObservableProperty]
    public partial bool IsFavorite { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<ArgbColor> ShadesToBlack { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<ArgbColor> ShadesToWhite { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<ArgbColor> ShadesToTarget { get; private set; } = [];

    /// <summary>The color the third shades row runs to.</summary>
    [ObservableProperty]
    public partial ArgbColor ShadeTarget { get; private set; }

    /// <summary>Filter for the named colors list (part of a name or a HEX value).</summary>
    [ObservableProperty]
    public partial string NamedFilter { get; set; } = string.Empty;

    [ObservableProperty]
    public partial NamedColorOrder NamedOrder { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<NamedColor> NamedColorList { get; private set; } = [];

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool StatusIsError { get; set; }

    /// <summary>Asks the window to close: true = OK, false = Cancel/Close.</summary>
    public event EventHandler<bool>? CloseRequested;

    /// <summary>"Pick again" in picker mode.</summary>
    public event EventHandler? PickAgainRequested;

    /// <summary>Starts over from a newly picked color.</summary>
    public void ShowPicked(ArgbColor color)
    {
        Editor.Reset(color);
        StatusMessage = string.Empty;
    }

    public Task CopyAsync(ColorCopyFormat format) => CopyTextAsync(Editor.FormatAs(format), Editor.Color);

    public void Dispose()
    {
        Editor.PropertyChanged -= OnEditorPropertyChanged;
        _library.Changed -= OnLibraryChanged;
        _settings.Changed -= OnSettingsChanged;
    }

    [RelayCommand]
    private Task Copy(ColorCopyFormat format) => CopyAsync(format);

    /// <summary>Copies <paramref name="color"/> (a shade) in the preferred format from Settings.</summary>
    [RelayCommand]
    private Task CopyColor(ArgbColor color) => CopyTextAsync(ColorFormats.Format(color, _settings.Current.ColorCopyFormat), color);

    [RelayCommand]
    private void UseColor(ArgbColor color) => Editor.SetColor(color);

    [RelayCommand]
    private void UseNamed(NamedColor? named)
    {
        if (named is not null)
        {
            Editor.SetColor(ArgbColor.FromRgb(named.Color, Editor.Color.A));
        }
    }

    [RelayCommand]
    private void ToggleFavorite()
    {
        if (_library.IsFavorite(Editor.Color))
        {
            _library.RemoveFavorite(Editor.Color);
        }
        else
        {
            _library.AddFavorite(Editor.Color);
        }
    }

    [RelayCommand]
    private void AddFavorite(ArgbColor color) => _library.AddFavorite(color);

    [RelayCommand]
    private void RemoveFavorite(ArgbColor color) => _library.RemoveFavorite(color);

    [RelayCommand]
    private void RemoveFromHistory(ArgbColor color) => _library.RemoveFromHistory(color);

    [RelayCommand]
    private void ClearHistory() => _library.ClearHistory();

    [RelayCommand]
    private void SetShadeTarget(ArgbColor color) => _library.SetShadeTarget(color);

    /// <summary>Opens the color dialog to choose the color the third shades row runs to.</summary>
    [RelayCommand]
    private void ChooseShadeTarget()
    {
        if (_chooseColor?.Invoke(ShadeTarget) is { } chosen)
        {
            _library.SetShadeTarget(chosen);
        }
    }

    [RelayCommand]
    private void ResetToOriginal() => Editor.SetColor(Editor.Original);

    [RelayCommand]
    private async Task PickShadeTarget()
    {
        if (_pickShadeColor is not null && await _pickShadeColor() is { } picked)
        {
            _library.SetShadeTarget(ArgbColor.FromRgb(picked));
        }
    }

    [RelayCommand]
    private void PickAgain() => PickAgainRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void Ok() => CloseRequested?.Invoke(this, true);

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke(this, false);

    partial void OnNamedFilterChanged(string value) => RefreshNamedColors();

    partial void OnNamedOrderChanged(NamedColorOrder value) => RefreshNamedColors();

    private async Task CopyTextAsync(string text, ArgbColor color)
    {
        bool ok = await _clipboard.SetTextAsync(text);
        StatusIsError = !ok;
        StatusMessage = ok ? $"Copied {text}" : "The clipboard is busy. Try again.";
        if (ok)
        {
            _library.AddToHistory(color);
        }
    }

    private void OnEditorPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ColorEditorViewModel.Color))
        {
            IsFavorite = _library.IsFavorite(Editor.Color);
            RefreshShades();
        }
    }

    private void OnLibraryChanged(object? sender, EventArgs e)
    {
        RefreshLibrary();
        RefreshShades();
    }

    private void OnSettingsChanged(object? sender, AppSettings settings)
    {
        RefreshCopyFormats();
        RefreshShades();
    }

    private void RefreshCopyFormats()
    {
        var visible = _settings.Current.VisibleColorFormats;
        CopyFormats.Clear();
        foreach (var option in Editor.Formats.Where(o => visible.Contains(o.Format)))
        {
            CopyFormats.Add(option);
        }
    }

    private void RefreshLibrary()
    {
        Replace(History, _library.History);
        Replace(Favorites, _library.Favorites);
        HasHistory = History.Count > 0;
        HasFavorites = Favorites.Count > 0;
        IsFavorite = _library.IsFavorite(Editor.Color);
        ShadeTarget = _library.ShadeTarget;
    }

    private void RefreshShades()
    {
        int count = _settings.Current.ShadeCount;
        var color = Editor.Color;
        ShadesToBlack = ColorShades.Ramp(color, ArgbColor.Black.WithAlpha(color.A), count);
        ShadesToWhite = ColorShades.Ramp(color, ArgbColor.White.WithAlpha(color.A), count);
        ShadesToTarget = ColorShades.Ramp(color, _library.ShadeTarget, count);
    }

    private void RefreshNamedColors()
    {
        string filter = NamedFilter.Trim().TrimStart('#');
        var matches = NamedColors.All.Where(n => n.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || n.Hex.Contains(filter, StringComparison.OrdinalIgnoreCase));
        if (NamedOrder == NamedColorOrder.Hue)
        {
            // Neutrals have no hue. Group them first, from black to white.
            matches = matches.Select(n => (Named: n, Hsl: ColorSpaces.ToHsl(n.Color)))
                .OrderBy(c => c.Hsl.S == 0 ? -1 : c.Hsl.H)
                .ThenBy(c => c.Hsl.L)
                .ThenBy(c => c.Named.Name, StringComparer.Ordinal)
                .Select(c => c.Named);
        }
        else
        {
            matches = matches.OrderBy(n => n.Name, StringComparer.OrdinalIgnoreCase);
        }

        NamedColorList = matches.ToList();
    }

    private static void Replace(ObservableCollection<ArgbColor> target, IReadOnlyList<ArgbColor> source)
    {
        if (target.SequenceEqual(source))
        {
            return;
        }

        target.Clear();
        foreach (var c in source)
        {
            target.Add(c);
        }
    }
}
