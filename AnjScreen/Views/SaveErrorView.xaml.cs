using System.Windows;
using AnjScreen.ViewModels;

namespace AnjScreen.Views;

/// <summary>A small window in the corner of the screen; it does not take the keyboard from the capture overlay.</summary>
public partial class SaveErrorView : Window
{
    public SaveErrorView(SaveErrorViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.CloseRequested += OnCloseRequested;
        Loaded += (_, _) => PlaceInCorner();
        SizeChanged += (_, _) => PlaceInCorner();
        Closed += (_, _) =>
        {
            viewModel.CloseRequested -= OnCloseRequested;
            viewModel.Detach();
        };
    }

    private void OnCloseRequested(object? sender, EventArgs e) => Close();

    private void PlaceInCorner()
    {
        var work = SystemParameters.WorkArea;
        double margin = (double)FindResource("ToastMargin");
        Left = work.Right - ActualWidth - margin;
        Top = work.Bottom - ActualHeight - margin;
    }
}
