using System.IO;
using System.Windows;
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
            string? localData = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            ApplicationPaths paths = ApplicationPaths.Prepare(AppContext.BaseDirectory,
                string.IsNullOrWhiteSpace(localData)
                    ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) : localData);
            Log.Logger = ApplicationLogging.Create(
                paths.ConfigurationPath, paths.LogDirectory);
            Log.ForContext<App>().Information("Application starting. Diagnostic logs: {LogDirectory}", paths.LogDirectory);

            ReadingSettingsResult reading = ReadingSettings.Load(paths.ConfigurationPath);
            foreach (string warning in reading.Warnings)
            {
                Log.ForContext<App>().Warning("{ReadingWarning}", warning);
            }
            ReadingPresentation.Apply(Resources, reading.Settings.Resolve(dark: false));

            Exception? settingsError = null;
            var settingsStore = new ViewerSettingsStore(paths.ViewerSettingsPath);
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
            var viewModel = new MainViewModel(current => SelectLogFile(settingsStore, current), ChooseDuplicate,
                loader.LoadAsync, settingsStore, Log.ForContext<MainViewModel>());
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

    private LogOpenRequest? SelectLogFile(ViewerSettingsStore store, LogSnapshot? current)
    {
        var dialog = new OpenLogWindow(new OpenLogViewModel(store, current), store) { Owner = MainWindow };
        return dialog.ShowDialog() == true ? dialog.Request : null;
    }

    private DuplicateFileChoice ChooseDuplicate(LogViewModel existing)
    {
        var dialog = new DuplicateFileWindow(existing) { Owner = MainWindow };
        dialog.ShowDialog();
        return dialog.Choice;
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
