using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AnjScreen.ViewModels;
using H.NotifyIcon;
using H.NotifyIcon.Core;

namespace AnjScreen.Services;

public interface ITrayService : IDisposable
{
    /// <summary>Creates the notification-area icon with <paramref name="dataContext"/> (the tray view model).</summary>
    void Initialize(object dataContext);

    void ShowNotification(string title, string message, bool isError = false);
}

public sealed class TrayService(IThemeService theme) : ITrayService
{
    private TaskbarIcon? _icon;
    private ResourceDictionary? _resources;

    public void Initialize(object dataContext)
    {
        _resources = new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/AnjScreen;component/Views/TrayIconView.xaml", UriKind.Absolute),
        };
        _icon = (TaskbarIcon)_resources["TrayIcon"];
        _icon.DataContext = dataContext;
        AttachMenu();
        theme.Changed += OnThemeChanged;
        _icon.ForceCreate(enablesEfficiencyMode: false);
    }

    public void ShowNotification(string title, string message, bool isError = false) =>
        _icon?.ShowNotification(title, message, isError ? NotificationIcon.Warning : NotificationIcon.Info);

    public void Dispose()
    {
        theme.Changed -= OnThemeChanged;
        _icon?.Dispose();
        _icon = null;
    }

    private void OnThemeChanged(object? sender, EventArgs e) => AttachMenu();

    /// <summary>A fresh menu picks up the current theme; a closed menu would keep its old colors.</summary>
    private void AttachMenu()
    {
        if (_icon is null || _resources is null)
        {
            return;
        }

        var menu = (ContextMenu)_resources["TrayMenu"];
        menu.DataContext = _icon.DataContext;
        if (menu.DataContext is TrayViewModel tray)
        {
            var midnight = new DispatcherTimer(DispatcherPriority.Normal, menu.Dispatcher);
            void RefreshDates()
            {
                var now = DateTimeOffset.Now;
                var today = now.LocalDateTime.Date;
                tray.RefreshRecentTitles(today);
                midnight.Interval = new DateTimeOffset(today.AddDays(1)) - now;
            }

            midnight.Tick += (_, _) => RefreshDates();
            menu.Opened += (_, _) =>
            {
                RefreshDates();
                midnight.Start();
            };
            menu.Closed += (_, _) => midnight.Stop();
        }

        _icon.ContextMenu = menu;
    }
}
