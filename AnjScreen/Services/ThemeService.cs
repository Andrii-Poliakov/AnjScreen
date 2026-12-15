using System.Windows;
using AnjScreen.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace AnjScreen.Services;

public interface IThemeService
{
    /// <summary>Applies the theme to every AnjScreen window, panel and the tray menu.</summary>
    void Apply(AppTheme theme);

    /// <summary>Whether the light palette is in use now (for System, whatever Windows apps use).</summary>
    bool IsLight { get; }

    /// <summary>Raised after the light/dark palette changed (by the setting, or by Windows in System mode).</summary>
    event EventHandler? Changed;
}

/// <summary>
/// Two parts. The Fluent theme for standard controls: <c>Fluent.xaml</c> follows Windows, <c>Fluent.Light.xaml</c>
/// and <c>Fluent.Dark.xaml</c> force a theme. And AnjScreen's own panel palette (overlay toolbars, editor
/// panels, size label): <c>Theme.Dark.xaml</c> or <c>Theme.Light.xaml</c>. Both are merged dictionaries that are
/// swapped; everything that uses them does so through DynamicResource, so open windows update too.
/// </summary>
public sealed class ThemeService : IThemeService, IDisposable
{
    private const string FluentPrefix = "pack://application:,,,/PresentationFramework.Fluent;component/Themes/";
    private const string PalettePrefix = "pack://application:,,,/AnjScreen;component/Resources/";
    private const string DarkPalette = "Theme.Dark.xaml";
    private const string LightPalette = "Theme.Light.xaml";
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private readonly ILogger<ThemeService> _logger;
    private readonly Func<bool> _windowsUsesLightApps;
    private AppTheme? _current;
    private ResourceDictionary? _systemDictionary;
    private bool _paletteIsLight; // App.xaml starts with the dark palette

    public ThemeService(ILogger<ThemeService> logger)
        : this(logger, WindowsUsesLightApps)
    {
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    internal ThemeService(ILogger<ThemeService> logger, Func<bool> windowsUsesLightApps)
    {
        _logger = logger;
        _windowsUsesLightApps = windowsUsesLightApps;
    }

    public bool IsLight => _paletteIsLight;

    public event EventHandler? Changed;

    /// <summary>Light or dark for a theme setting; <paramref name="windowsUsesLightApps"/> decides System.</summary>
    public static bool ResolveIsLight(AppTheme theme, bool windowsUsesLightApps) => theme switch
    {
        AppTheme.Light => true,
        AppTheme.Dark => false,
        _ => windowsUsesLightApps,
    };

    public void Apply(AppTheme theme)
    {
        if (Application.Current is not { } app)
        {
            return;
        }

        if (_current != theme)
        {
            ApplyFluent(app, theme);
        }

        ApplyPalette(app, ResolveIsLight(theme, _windowsUsesLightApps()));
    }

    public void Dispose() => SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;

    private void ApplyFluent(Application app, AppTheme theme)
    {
        var dictionaries = app.Resources.MergedDictionaries;
        int index = IndexOf(dictionaries, d => d.Source?.OriginalString.StartsWith(FluentPrefix, StringComparison.OrdinalIgnoreCase) == true);

        if (index >= 0 && _current is null)
        {
            // App.xaml merges Fluent.xaml, which follows Windows. Keep that instance: a freshly loaded copy
            // draws controls washed out in the dark theme.
            _systemDictionary = dictionaries[index];
        }

        if (theme == AppTheme.System && _systemDictionary is not null)
        {
            if (index >= 0)
            {
                dictionaries[index] = _systemDictionary;
            }

            _current = theme;
            _logger.LogInformation("Theme: {Theme}.", theme);
            return;
        }

        string file = theme switch
        {
            AppTheme.Light => "Fluent.Light.xaml",
            AppTheme.Dark => "Fluent.Dark.xaml",
            _ => "Fluent.xaml",
        };

        var dictionary = TryLoad(FluentPrefix + file);
        if (dictionary is null)
        {
            return;
        }

        if (index >= 0)
        {
            dictionaries[index] = dictionary;
        }
        else
        {
            dictionaries.Insert(0, dictionary);
        }

        _current = theme;
        _logger.LogInformation("Theme: {Theme}.", theme);
    }

    private void ApplyPalette(Application app, bool light)
    {
        var dictionaries = app.Resources.MergedDictionaries;
        int index = IndexOf(dictionaries, d => d.Source?.OriginalString is { } s
            && (s.EndsWith(DarkPalette, StringComparison.OrdinalIgnoreCase) || s.EndsWith(LightPalette, StringComparison.OrdinalIgnoreCase)));
        if (light == _paletteIsLight && index >= 0)
        {
            return;
        }

        var palette = TryLoad(PalettePrefix + (light ? LightPalette : DarkPalette));
        if (palette is null)
        {
            return;
        }

        if (index >= 0)
        {
            dictionaries[index] = palette;
        }
        else
        {
            // Right after the Fluent dictionary, before Styles.xaml.
            int fluent = IndexOf(dictionaries, d => d.Source?.OriginalString.StartsWith(FluentPrefix, StringComparison.OrdinalIgnoreCase) == true);
            dictionaries.Insert(fluent + 1, palette);
        }

        _paletteIsLight = light;
        _logger.LogInformation("Panel colors: {Palette}.", light ? "light" : "dark");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private ResourceDictionary? TryLoad(string uri)
    {
        try
        {
            return new ResourceDictionary { Source = new Uri(uri, UriKind.Absolute) };
        }
        catch (Exception ex) when (ex is IOException or System.Windows.Markup.XamlParseException)
        {
            _logger.LogWarning(ex, "Theme dictionary {Uri} could not be loaded; keeping the current one.", uri);
            return null;
        }
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        // Windows switched between light and dark apps: in System mode, the panels follow.
        if (e.Category != UserPreferenceCategory.General || _current != AppTheme.System)
        {
            return;
        }

        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (_current == AppTheme.System && Application.Current is { } app)
            {
                ApplyPalette(app, _windowsUsesLightApps());
            }
        });
    }

    private static int IndexOf(IList<ResourceDictionary> dictionaries, Func<ResourceDictionary, bool> match)
    {
        for (int i = 0; i < dictionaries.Count; i++)
        {
            if (match(dictionaries[i]))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Windows › Personalization › Colors › "Choose your default app mode". Missing means light.</summary>
    private static bool WindowsUsesLightApps()
    {
        using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
        return key?.GetValue("AppsUseLightTheme") is not int value || value != 0;
    }
}
