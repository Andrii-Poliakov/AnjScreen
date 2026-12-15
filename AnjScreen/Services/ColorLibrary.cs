using System.Text.Json;
using AnjScreen.Models;
using Microsoft.Extensions.Logging;

namespace AnjScreen.Services;

/// <summary>Recent colors, favorite colors and the shades target, kept between runs.</summary>
public interface IColorLibrary
{
    /// <summary>Newest first; at most <see cref="AppSettings.ColorHistoryLimit"/> colors.</summary>
    IReadOnlyList<ArgbColor> History { get; }

    /// <summary>In the order they were added.</summary>
    IReadOnlyList<ArgbColor> Favorites { get; }

    /// <summary>The color the third shades row runs to.</summary>
    ArgbColor ShadeTarget { get; }

    /// <summary>Raised on the UI thread after any change.</summary>
    event EventHandler? Changed;

    Task LoadAsync();

    /// <summary>Puts <paramref name="color"/> first in the history (moving it if it is already there).</summary>
    void AddToHistory(ArgbColor color);

    void RemoveFromHistory(ArgbColor color);

    void ClearHistory();

    bool IsFavorite(ArgbColor color);

    void AddFavorite(ArgbColor color);

    void RemoveFavorite(ArgbColor color);

    void SetShadeTarget(ArgbColor color);

    /// <summary>Waits for pending writes (tests, shutdown).</summary>
    Task FlushAsync();
}

/// <summary>
/// <see cref="IColorLibrary"/> stored as JSON in <c>%LOCALAPPDATA%\AnjScreen\colors.json</c>.
/// Changes are made in memory on the UI thread and written in the background, one write at a time.
/// </summary>
public sealed class ColorLibrary : IColorLibrary
{
    public const int MaxFavorites = 100;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly ISettingsService _settings;
    private readonly ILogger<ColorLibrary> _logger;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly List<ArgbColor> _history = [];
    private readonly List<ArgbColor> _favorites = [];
    private Task _lastWrite = Task.CompletedTask;

    public ColorLibrary(ISettingsService settings, ILogger<ColorLibrary> logger, string? filePath = null)
    {
        _settings = settings;
        _logger = logger;
        FilePath = filePath ?? DefaultFilePath;
        settings.Changed += (_, s) =>
        {
            if (Trim(s.ColorHistoryLimit))
            {
                Commit();
            }
        };
    }

    public static string DefaultFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnjScreen", "colors.json");

    public string FilePath { get; }

    public IReadOnlyList<ArgbColor> History => _history;

    public IReadOnlyList<ArgbColor> Favorites => _favorites;

    public ArgbColor ShadeTarget { get; private set; } = DefaultShadeTarget;

    public static ArgbColor DefaultShadeTarget { get; } = new(255, 0xFF, 0xC1, 0x07);

    public event EventHandler? Changed;

    public async Task LoadAsync()
    {
        if (!File.Exists(FilePath))
        {
            return;
        }

        try
        {
            await using var stream = File.OpenRead(FilePath);
            var data = await JsonSerializer.DeserializeAsync<ColorLibraryData>(stream, JsonOptions);
            _history.Clear();
            _favorites.Clear();
            _history.AddRange((data?.History ?? []).Distinct());
            _favorites.AddRange((data?.Favorites ?? []).Distinct().Take(MaxFavorites));
            ShadeTarget = data?.ShadeTarget ?? DefaultShadeTarget;
            Trim(_settings.Current.ColorHistoryLimit);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Color library {Path} could not be read; starting empty.", FilePath);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void AddToHistory(ArgbColor color)
    {
        int limit = _settings.Current.ColorHistoryLimit;
        if (limit <= 0 || (_history.Count > 0 && _history[0] == color))
        {
            return;
        }

        _history.Remove(color);
        _history.Insert(0, color);
        Trim(limit);
        Commit();
    }

    public void RemoveFromHistory(ArgbColor color)
    {
        if (_history.Remove(color))
        {
            Commit();
        }
    }

    public void ClearHistory()
    {
        if (_history.Count > 0)
        {
            _history.Clear();
            Commit();
        }
    }

    public bool IsFavorite(ArgbColor color) => _favorites.Contains(color);

    public void AddFavorite(ArgbColor color)
    {
        if (_favorites.Contains(color))
        {
            return;
        }

        if (_favorites.Count >= MaxFavorites)
        {
            _favorites.RemoveAt(0);
        }

        _favorites.Add(color);
        Commit();
    }

    public void RemoveFavorite(ArgbColor color)
    {
        if (_favorites.Remove(color))
        {
            Commit();
        }
    }

    public void SetShadeTarget(ArgbColor color)
    {
        if (ShadeTarget != color)
        {
            ShadeTarget = color;
            Commit();
        }
    }

    public async Task FlushAsync()
    {
        try
        {
            await _lastWrite;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Already logged by WriteAsync.
        }
    }

    private bool Trim(int limit)
    {
        limit = Math.Max(0, limit);
        if (_history.Count <= limit)
        {
            return false;
        }

        _history.RemoveRange(limit, _history.Count - limit);
        return true;
    }

    private void Commit()
    {
        var snapshot = new ColorLibraryData([.. _history], [.. _favorites], ShadeTarget);
        _lastWrite = WriteAsync(snapshot);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private async Task WriteAsync(ColorLibraryData data)
    {
        await _writeGate.WaitAsync().ConfigureAwait(false);
        try
        {
            string json = JsonSerializer.Serialize(data, JsonOptions);
            await AtomicFile.WriteAllTextAsync(FilePath, json).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Color library {Path} could not be saved.", FilePath);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private sealed record ColorLibraryData(List<ArgbColor>? History, List<ArgbColor>? Favorites, ArgbColor? ShadeTarget);
}
