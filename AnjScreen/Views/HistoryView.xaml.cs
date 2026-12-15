using System.Windows;
using AnjScreen.ViewModels;

namespace AnjScreen.Views;

/// <summary>Thumbnail history of every capture in the history folder.</summary>
public partial class HistoryView : Window
{
    public HistoryView(HistoryViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Loaded += async (_, _) => await viewModel.RefreshAsync();
        Closed += (_, _) => viewModel.Detach();
    }
}
