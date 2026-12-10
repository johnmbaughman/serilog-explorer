using System.Windows.Controls;
using SerilogExplorer.Core;

namespace SerilogExplorer;

/// <summary>Displays one file's filters, entries, details, and operation feedback in a reusable view.</summary>
public partial class LogViewerView : UserControl
{
    /// <summary>Initializes the file view and binds it to its independent viewer state.</summary>
    /// <param name="viewModel">The single-file state displayed by this view instance.</param>
    public LogViewerView(LogViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }
}
