using System.IO;
using System.Windows;
using Microsoft.Win32;
using Serilog;
using SerilogExplorer.Core;

namespace SerilogExplorer;

/// <summary>Owns WPF startup, diagnostic logging, settings initialization, and orderly shutdown.</summary>
public partial class App : Application
{
    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            string logDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SerilogExplorer", "logs");
            Log.Logger = ApplicationLogging.Create(
                Path.Combine(AppContext.BaseDirectory, "appsettings.json"), logDirectory);
            Log.ForContext<App>().Information("Application starting. Diagnostic logs: {LogDirectory}", logDirectory);

            Exception? settingsError = null;
            var settingsStore = new ViewerSettingsStore(Path.Combine(AppContext.BaseDirectory, "viewer-settings.json"));
            try
            {
                settingsStore.LoadOrCreate();
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                settingsError = exception;
                Log.ForContext<App>().Warning(exception, "Viewer settings are unavailable");
            }

            var loader = new LogSnapshotLoader();
            var viewModel = new MainViewModel(SelectLogFile, loader.LoadAsync, Log.ForContext<MainViewModel>());
            MainWindow = new MainWindow(viewModel, settingsStore);
            MainWindow.Closed += (_, _) => viewModel.Dispose();
            MainWindow.Show();
            if (settingsError is not null)
            {
                MessageBox.Show(MainWindow,
                    $"Viewer settings could not be loaded. Existing log viewing is still available.\n\n{settingsError.Message}",
                    "Settings unavailable", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (Exception exception)
        {
            Log.ForContext<App>().Fatal(exception, "Application startup failed");
            MessageBox.Show($"Serilog Explorer could not start.\n\n{exception.Message}",
                "Startup failed", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private string? SelectLogFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Open log file",
            Filter = "Log files (*.log;*.txt)|*.log;*.txt|All files (*.*)|*.*",
            CheckFileExists = true,
            RestoreDirectory = true,
            Multiselect = false
        };
        return dialog.ShowDialog(MainWindow) == true ? dialog.FileName : null;
    }

    /// <inheritdoc />
    protected override void OnExit(ExitEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        try
        {
            Log.ForContext<App>().Information("Application stopping with exit code {ExitCode}", e.ApplicationExitCode);
        }
        finally
        {
            Log.CloseAndFlush();
            base.OnExit(e);
        }
    }
}
