using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using AnjScreen.Interop;
using AnjScreen.ViewModels;

namespace AnjScreen.Views;

/// <summary>The color window: picker result (copy, pick again) or a color dialog (OK/Cancel).</summary>
public partial class ColorView : Window
{
    public ColorView(ColorViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        ViewModel = viewModel;
        SourceInitialized += (_, _) => FitHeightToMonitor();
        LocationChanged += (_, _) => FitHeightToMonitor();
        DpiChanged += (_, _) => FitHeightToMonitor();
        viewModel.CloseRequested += OnCloseRequested;
        Closed += (_, _) =>
        {
            viewModel.CloseRequested -= OnCloseRequested;
            viewModel.Dispose();
        };
    }

    public ColorViewModel ViewModel { get; }

    private void FitHeightToMonitor()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != 0 && MonitorEnumerator.GetWindowWorkArea(hwnd) is { } work)
        {
            MaxHeight = Math.Floor(work.Height / VisualTreeHelper.GetDpi(this).DpiScaleY);
        }
    }

    private void OnCloseRequested(object? sender, bool accepted)
    {
        if (ViewModel.IsDialog) // dialog mode is always shown with ShowDialog
        {
            DialogResult = accepted;
        }
        else
        {
            Close();
        }
    }
}
