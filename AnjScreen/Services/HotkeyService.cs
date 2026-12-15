using System.Windows.Interop;
using AnjScreen.Interop;
using AnjScreen.Models;
using Microsoft.Extensions.Logging;

namespace AnjScreen.Services;

public interface IHotkeyService : IDisposable
{
    event EventHandler<HotkeyAction>? Pressed;

    /// <summary>(Re)registers every hotkey in <paramref name="settings"/>. Returns the actions whose hotkey could not be registered.</summary>
    IReadOnlyList<HotkeyAction> Apply(AppSettings settings);

    /// <summary>The actions whose configured hotkey failed to register on the last <see cref="Apply"/>.</summary>
    IReadOnlyList<HotkeyAction> Failed { get; }

    /// <summary>
    /// Releases every shortcut until <see cref="Resume"/> (while the Settings window records keys, so pressing
    /// PrtScn there does not start a capture). <see cref="Apply"/> during a suspension takes effect on resume.
    /// </summary>
    void Suspend();

    void Resume();

    /// <summary>True if <paramref name="hotkey"/> can be registered now, i.e. no other app holds it.</summary>
    bool IsAvailable(Hotkey hotkey);
}

/// <summary>Global shortcuts through <c>RegisterHotKey</c> on a message-only window. Must be created on the UI thread.</summary>
public sealed class HotkeyService : IHotkeyService
{
    private readonly ILogger<HotkeyService> _logger;
    private readonly HwndSource _source;
    private readonly HashSet<int> _registered = [];
    private List<HotkeyAction> _failed = [];
    private AppSettings? _settings;
    private int _suspended;
    private const int ProbeId = 0x7F00;

    public HotkeyService(ILogger<HotkeyService> logger)
    {
        _logger = logger;
        var parameters = new HwndSourceParameters("AnjScreen.Hotkeys")
        {
            ParentWindow = new nint(-3), // HWND_MESSAGE: message-only window
            WindowStyle = 0,
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    /// <summary>Every action has a global shortcut.</summary>
    public static IReadOnlyList<HotkeyAction> SupportedActions { get; } = Enum.GetValues<HotkeyAction>();

    public event EventHandler<HotkeyAction>? Pressed;

    public IReadOnlyList<HotkeyAction> Failed => _failed;

    public IReadOnlyList<HotkeyAction> Apply(AppSettings settings)
    {
        _settings = settings;
        UnregisterAll();
        if (_suspended > 0)
        {
            _failed = [];
            return _failed;
        }

        var failed = new List<HotkeyAction>();
        foreach (var action in SupportedActions)
        {
            var hotkey = settings.GetHotkey(action);
            if (hotkey is null)
            {
                continue;
            }

            int id = (int)action + 1;
            if (NativeMethods.RegisterHotKey(_source.Handle, id, (uint)hotkey.Modifiers | NativeMethods.MOD_NOREPEAT, hotkey.VirtualKey))
            {
                _registered.Add(id);
                _logger.LogInformation("Hotkey {Hotkey} registered for {Action}.", hotkey, action);
            }
            else
            {
                failed.Add(action);
                _logger.LogWarning("Hotkey {Hotkey} for {Action} could not be registered (error {Error}).",
                    hotkey, action, System.Runtime.InteropServices.Marshal.GetLastPInvokeError());
            }
        }

        _failed = failed;
        return failed;
    }

    public void Suspend()
    {
        if (_suspended++ == 0)
        {
            UnregisterAll();
            _logger.LogInformation("Hotkeys suspended.");
        }
    }

    public void Resume()
    {
        if (_suspended > 0 && --_suspended == 0 && _settings is not null)
        {
            Apply(_settings);
        }
    }

    public bool IsAvailable(Hotkey hotkey)
    {
        if (_settings is not null
            && SupportedActions.Any(a => _registered.Contains((int)a + 1) && _settings.GetHotkey(a) == hotkey))
        {
            return true; // currently held by this app
        }

        if (!NativeMethods.RegisterHotKey(_source.Handle, ProbeId, (uint)hotkey.Modifiers | NativeMethods.MOD_NOREPEAT, hotkey.VirtualKey))
        {
            return false;
        }

        NativeMethods.UnregisterHotKey(_source.Handle, ProbeId);
        return true;
    }

    private void UnregisterAll()
    {
        foreach (int id in _registered)
        {
            NativeMethods.UnregisterHotKey(_source.Handle, id);
        }

        _registered.Clear();
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY)
        {
            int id = (int)wParam;
            if (_registered.Contains(id))
            {
                handled = true;
                _logger.LogInformation("Hotkey pressed: {Action}.", (HotkeyAction)(id - 1));
                Pressed?.Invoke(this, (HotkeyAction)(id - 1));
            }
        }

        return 0;
    }

    public void Dispose()
    {
        UnregisterAll();
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}
