using System.Windows;
using System.Windows.Threading;
using AnjScreen.Models;
using AnjScreen.Services;
using AnjScreen.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AnjScreen;

/// <summary>Tray application entry point: single instance, Generic Host + DI, global hotkeys.</summary>
public partial class App : Application
{
    private const string MutexName = @"Local\AnjScreen.SingleInstance";
    private const string ActivateEventName = @"Local\AnjScreen.Activate";
    private const string CaptureEventName = @"Local\AnjScreen.Capture";
    private const string PickColorEventName = @"Local\AnjScreen.PickColor";
    private const string SettingsEventName = @"Local\AnjScreen.Settings";

    /// <summary>Command-line switches: each asks the running instance (or this one) to do something.</summary>
    private static readonly (string Argument, string EventName)[] Commands =
    [
        ("--capture", CaptureEventName),
        ("--pick-color", PickColorEventName),
        ("--settings", SettingsEventName),
    ];

    private Mutex? _singleInstance;
    private readonly List<(EventWaitHandle Event, RegisteredWaitHandle Wait)> _signals = [];
    private readonly Dictionary<string, Action> _commandActions = [];
    private readonly Dictionary<string, EventWaitHandle> _events = [];
    private IHost? _host;
    private ILogger<App>? _logger;

    private IServiceProvider Services => _host!.Services;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        string? requested = Commands.FirstOrDefault(c => e.Args.Contains(c.Argument, StringComparer.OrdinalIgnoreCase)).EventName;
        if (!createdNew)
        {
            SignalRunningInstance(requested ?? ActivateEventName);
            Shutdown();
            return;
        }

        // Create the signal events right away: a second launch in the next few seconds (while the host starts)
        // sets its event, which stays set until the listener below is registered, so nothing is lost.
        foreach (string name in Commands.Select(c => c.EventName).Append(ActivateEventName))
        {
            _events[name] = new EventWaitHandle(false, EventResetMode.AutoReset, name);
        }

        _host = CreateHost();
        await _host.StartAsync();
        _logger = Services.GetRequiredService<ILogger<App>>();
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        var settings = Services.GetRequiredService<ISettingsService>();
        await settings.LoadAsync();
        await Services.GetRequiredService<IColorLibrary>().LoadAsync();

        var theme = Services.GetRequiredService<IThemeService>();
        theme.Apply(settings.Current.Theme);
        settings.Changed += (_, s) => theme.Apply(s.Theme);

        var tray = Services.GetRequiredService<ITrayService>();
        tray.Initialize(Services.GetRequiredService<TrayViewModel>());

        var hotkeys = Services.GetRequiredService<IHotkeyService>();
        hotkeys.Pressed += OnHotkeyPressed;
        ReportHotkeyFailures(hotkeys.Apply(settings.Current), settings.Current, tray);
        settings.Changed += (_, s) => ReportHotkeyFailures(hotkeys.Apply(s), s, tray);

        Services.GetRequiredService<ISaveErrorService>().Start();
        Services.GetRequiredService<ICaptureArchive>().EntryCreated += (_, entry) =>
        {
            if (settings.Current.NotifyOnSave)
            {
                tray.ShowNotification("Screenshot saved", Path.GetFileName(entry.ImagePath));
            }
        };

        // A second launch signals this instance instead of starting another one.
        ListenForSignal(ActivateEventName, () => tray.ShowNotification("AnjScreen is already running", "Find it in the notification area."));
        ListenForSignal(CaptureEventName, () => RunCommand(HotkeyAction.CaptureRegion));
        ListenForSignal(PickColorEventName, () => RunCommand(HotkeyAction.PickColor));
        ListenForSignal(SettingsEventName, Services.GetRequiredService<ISettingsWindowService>().Show);
        _logger.LogInformation("AnjScreen started; capture folder {Folder}.", settings.Current.CaptureFolder);

        if (requested is not null)
        {
            _ = Dispatcher.BeginInvoke(_commandActions[requested]);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        foreach (var (signal, wait) in _signals)
        {
            wait.Unregister(null);
            signal.Dispose();
        }

        if (_host is not null)
        {
            Services.GetService<IHotkeyService>()?.Dispose();
            Services.GetService<ITrayService>()?.Dispose();
            _host.Dispose();
        }

        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    private static IHost CreateHost()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Logging.AddDebug();
        builder.Logging.AddProvider(new FileLoggerProvider());
        builder.Logging.SetMinimumLevel(LogLevel.Information);

        var services = builder.Services;
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<IHotkeyService, HotkeyService>();
        services.AddSingleton<IScreenCaptureService, ScreenCaptureService>();
        services.AddSingleton<ICaptureArchive, CaptureArchive>();
        services.AddSingleton<IClipboardService, ClipboardService>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<IExportService, ExportService>();
        services.AddSingleton<IEditorWindowService, EditorWindowService>();
        services.AddSingleton<ICaptureCoordinator, CaptureCoordinator>();
        services.AddSingleton<IColorLibrary, ColorLibrary>();
        services.AddSingleton<IColorPickerService, ColorPickerService>();
        services.AddSingleton<IStartupService, StartupService>();
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<ISettingsWindowService, SettingsWindowService>();
        services.AddSingleton<ISaveErrorService, SaveErrorService>();
        services.AddSingleton<IHistoryWindowService, HistoryWindowService>();
        services.AddSingleton<IThumbnailService, ThumbnailService>();
        services.AddSingleton<ITrayService, TrayService>();
        services.AddSingleton<TrayViewModel>();
        return builder.Build();
    }

    private void OnHotkeyPressed(object? sender, HotkeyAction action) => RunCommand(action);

    private void RunCommand(HotkeyAction action)
    {
        var coordinator = Services.GetRequiredService<ICaptureCoordinator>();
        if (Services.GetRequiredService<IColorPickerService>().IsPicking)
        {
            return; // one full-screen overlay at a time
        }

        switch (action)
        {
            case HotkeyAction.CaptureRegion:
                coordinator.StartRegionCapture();
                break;
            case HotkeyAction.CaptureFullScreen:
                _ = coordinator.CaptureFullScreenAsync();
                break;
            case HotkeyAction.PickColor:
                if (!coordinator.IsOverlayOpen)
                {
                    Services.GetRequiredService<IColorPickerService>().StartPick();
                }

                break;
        }
    }

    private static void ReportHotkeyFailures(IReadOnlyList<HotkeyAction> failed, AppSettings settings, ITrayService tray)
    {
        if (failed.Count == 0)
        {
            return;
        }

        var keys = string.Join(", ", failed.Select(a => settings.GetHotkey(a)?.ToString()));
        string hint = failed.Any(a => settings.GetHotkey(a)?.VirtualKey == Hotkey.VkPrintScreen)
            ? " If PrtScn is taken, turn off \"Use the Print screen key to open screen capture\" in Windows Settings › Accessibility › Keyboard."
            : string.Empty;
        tray.ShowNotification("Shortcut unavailable", $"{keys} is used by another app. Use the tray menu instead.{hint}", isError: true);
    }

    private void ListenForSignal(string name, Action action)
    {
        _commandActions[name] = action;
        var signal = _events[name];
        var wait = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => Dispatcher.BeginInvoke(action), null, Timeout.Infinite, executeOnlyOnce: false);
        _signals.Add((signal, wait));
    }

    private static void SignalRunningInstance(string eventName)
    {
        try
        {
            using var signal = EventWaitHandle.OpenExisting(eventName);
            // We were just launched by the user, so we may hand our foreground right to the running instance;
            // otherwise its capture overlay could not take keyboard focus.
            Interop.NativeMethods.AllowSetForegroundWindow(Interop.NativeMethods.ASFW_ANY);
            signal.Set();
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            // The other instance is still starting; nothing to signal.
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger?.LogError(e.Exception, "Unhandled UI exception.");
        MessageBox.Show($"Something went wrong:\n\n{e.Exception.Message}", "AnjScreen", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true; // keep the tray app alive
    }
}
