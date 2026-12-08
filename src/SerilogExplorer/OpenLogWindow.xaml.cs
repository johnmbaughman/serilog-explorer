using System.IO;
using System.Windows;
using Microsoft.Win32;
using SerilogExplorer.Core;

namespace SerilogExplorer;

/// <summary>Presents a file/template selection and native browsing without loading logs or changing history.</summary>
public partial class OpenLogWindow : Window
{
    private readonly OpenLogViewModel _viewModel;
    private readonly ViewerSettingsStore _store;

    /// <summary>Binds the selection dialog to current choices and its existing catalog editor.</summary>
    /// <param name="viewModel">The file/template selection state.</param>
    /// <param name="store">The shared catalog transaction owner.</param>
    public OpenLogWindow(OpenLogViewModel viewModel, ViewerSettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(store);
        InitializeComponent();
        _viewModel = viewModel;
        _store = store;
        DataContext = viewModel;
    }

    /// <summary>Gets the immutable selection only after explicit successful dialog acceptance.</summary>
    public LogOpenRequest? Request { get; private set; }

    private void AcceptSelection(object sender, RoutedEventArgs e)
    {
        if (_viewModel.TryCreateRequest(out LogOpenRequest? request))
        {
            Request = request;
            DialogResult = true;
        }
    }

    private void BrowseFile(object sender, RoutedEventArgs e)
    {
        try
        {
            string? directory = _viewModel.BrowseDirectory;
            var dialog = new OpenFileDialog
            {
                Title = "Open log file",
                Filter = "Log files (*.log;*.txt)|*.log;*.txt|All files (*.*)|*.*",
                CheckFileExists = true,
                RestoreDirectory = true,
                Multiselect = false,
                InitialDirectory = directory is not null && Directory.Exists(directory) ? directory : ""
            };
            if (dialog.ShowDialog(this) == true)
            {
                _viewModel.PathText = dialog.FileName;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _viewModel.ErrorMessage = "Could not browse for a log file. " + exception.Message;
        }
    }

    private void ManageTemplates(object sender, RoutedEventArgs e)
    {
        new TemplateEditorWindow(new TemplateEditorViewModel(_store)) { Owner = this }.ShowDialog();
        _viewModel.ReloadCommand.Execute(null);
    }
}
