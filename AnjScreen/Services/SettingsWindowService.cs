using AnjScreen.ViewModels;
using AnjScreen.Views;
using Microsoft.Extensions.DependencyInjection;

namespace AnjScreen.Services;

public interface ISettingsWindowService
{
    /// <summary>Shows the Settings window, or brings the open one to the front.</summary>
    void Show();
}

public sealed class SettingsWindowService(IServiceProvider services) : ISettingsWindowService
{
    private SettingsView? _window;

    public void Show()
    {
        if (_window is not null)
        {
            if (_window.WindowState == System.Windows.WindowState.Minimized)
            {
                _window.WindowState = System.Windows.WindowState.Normal;
            }

            OverlayPlacement.Focus(_window);
            return;
        }

        var vm = ActivatorUtilities.CreateInstance<SettingsViewModel>(services);
        _window = new SettingsView(vm);
        _window.Closed += (_, _) => _window = null;
        _window.Show();
        OverlayPlacement.Focus(_window);
    }
}
