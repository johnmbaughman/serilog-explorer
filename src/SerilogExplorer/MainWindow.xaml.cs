using System.Windows;
using SerilogExplorer.Core;

namespace SerilogExplorer;

/// <summary>Displays the log grid, filters, details, and diagnostics for a single-file viewer.</summary>
public partial class MainWindow : Window
{
    private readonly ViewerSettingsStore _settingsStore;

    /// <summary>Initializes the themed viewer and binds it to the supplied state.</summary>
    /// <param name="viewModel">The non-null single-file view model used as the window's data context.</param>
    /// <param name="settingsStore">The catalog transaction owner shared with startup initialization.</param>
    public MainWindow(LogViewModel viewModel, ViewerSettingsStore settingsStore)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(settingsStore);
        InitializeComponent();
        DataContext = viewModel;
        ViewerHost.Content = new LogViewerView(viewModel);
        _settingsStore = settingsStore;
    }

    private void ManageTemplates(object sender, RoutedEventArgs e)
        => new TemplateEditorWindow(new TemplateEditorViewModel(_settingsStore)) { Owner = this }.ShowDialog();
}
