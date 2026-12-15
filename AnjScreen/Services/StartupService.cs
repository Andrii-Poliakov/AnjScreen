using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace AnjScreen.Services;

public interface IStartupService
{
    /// <summary>Whether Windows starts AnjScreen at sign-in (HKCU Run value).</summary>
    bool IsEnabled { get; }

    /// <summary>Adds or removes the Run value. Returns false if the registry could not be changed.</summary>
    bool SetEnabled(bool enabled);
}

/// <summary>Start with Windows through <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c>.</summary>
public sealed class StartupService(ILogger<StartupService> logger) : IStartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "AnjScreen";

    public bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string;
        }
    }

    public bool SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (enabled)
            {
                string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Unknown executable path.");
                key.SetValue(ValueName, $"\"{exe}\"");
            }
            else if (key.GetValue(ValueName) is not null)
            {
                key.DeleteValue(ValueName);
            }

            logger.LogInformation("Start with Windows: {Enabled}.", enabled);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or InvalidOperationException)
        {
            logger.LogWarning(ex, "Could not change the Start with Windows setting.");
            return false;
        }
    }
}
