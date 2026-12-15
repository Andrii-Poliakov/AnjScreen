using System.Text.Json;
using System.Text.Json.Serialization;
using AnjScreen.Models;
using Microsoft.Extensions.Logging;

namespace AnjScreen.Services;

public interface ISettingsService
{
    AppSettings Current { get; }

    event EventHandler<AppSettings>? Changed;

    Task LoadAsync();

    Task SaveAsync(AppSettings settings);
}

/// <summary>Per-user settings in <c>%LOCALAPPDATA%\AnjScreen\settings.json</c>, written atomically.</summary>
public sealed class SettingsService(ILogger<SettingsService> logger, string? filePath = null) : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string DefaultFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnjScreen", "settings.json");

    public string FilePath { get; } = filePath ?? DefaultFilePath;

    public AppSettings Current { get; private set; } = new();

    public event EventHandler<AppSettings>? Changed;

    public async Task LoadAsync()
    {
        if (!File.Exists(FilePath))
        {
            Current = new AppSettings();
            return;
        }

        try
        {
            await using var stream = File.OpenRead(FilePath);
            Current = await JsonSerializer.DeserializeAsync<AppSettings>(stream, JsonOptions) ?? new AppSettings();
            if (string.IsNullOrWhiteSpace(Current.CaptureFolder))
            {
                Current = Current with { CaptureFolder = AppSettings.DefaultCaptureFolder };
            }

            Current = Current.Normalized();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Settings file {Path} could not be read; using defaults.", FilePath);
            Current = new AppSettings();
        }
    }

    public async Task SaveAsync(AppSettings settings)
    {
        string json = JsonSerializer.Serialize(settings, JsonOptions);
        await AtomicFile.WriteAllTextAsync(FilePath, json);
        Current = settings;
        Changed?.Invoke(this, settings);
    }
}
