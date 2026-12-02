using System.IO;
using System.Windows;
using Serilog;
using SerilogExplorer.Core;

namespace SerilogExplorer;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            var logDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SerilogExplorer", "logs");
            Log.Logger = ApplicationLogging.Create(
                Path.Combine(AppContext.BaseDirectory, "appsettings.json"), logDirectory);
            Log.ForContext<App>().Information("Application starting. Diagnostic logs: {LogDirectory}", logDirectory);

            MainWindow = new MainWindow(new MainViewModel());
            MainWindow.Show();
        }
        catch (Exception exception)
        {
            Log.ForContext<App>().Fatal(exception, "Application startup failed");
            MessageBox.Show($"Serilog Explorer could not start.\n\n{exception.Message}",
                "Startup failed", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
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
