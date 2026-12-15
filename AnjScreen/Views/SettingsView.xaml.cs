using System.ComponentModel;
using System.Windows;
using AnjScreen.ViewModels;

namespace AnjScreen.Views;

/// <summary>The Settings window. Pauses global shortcuts while open so they can be recorded.</summary>
public partial class SettingsView : Window
{
    private bool _closeConfirmed;

    public SettingsView(SettingsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        ViewModel = viewModel;
        viewModel.CloseRequested += OnCloseRequested;
        Loaded += (_, _) => viewModel.OnOpened();
        Closed += (_, _) =>
        {
            viewModel.CloseRequested -= OnCloseRequested;
            viewModel.OnClosed();
        };
    }

    public SettingsViewModel ViewModel { get; }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        _closeConfirmed = true; // the title-bar X means Cancel
    }

    private void OnCloseRequested(object? sender, EventArgs e)
    {
        if (!_closeConfirmed)
        {
            Close();
        }
    }
}
