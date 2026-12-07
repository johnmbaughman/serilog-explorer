using System.Windows;
using SerilogExplorer.Core;

namespace SerilogExplorer;

/// <summary>Displays the log grid, filters, details, and diagnostics for the main view model.</summary>
public partial class MainWindow : Window
{
    /// <summary>Initializes the themed viewer and binds it to the supplied state.</summary>
    /// <param name="viewModel">The non-null main view model used as the window's data context.</param>
    public MainWindow(MainViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }
}
