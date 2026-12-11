using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using MaterialDesignThemes.Wpf;
using Microsoft.Win32;
using Serilog;
using SerilogExplorer.Core;

namespace SerilogExplorer;

/// <summary>Owns WPF startup, diagnostic logging, settings initialization, and orderly shutdown.</summary>
public partial class App : Application
{
    private ReadingSettings _readingSettings = ReadingSettings.Default;
    private AppearanceViewModel? _appearance;
    private bool? _dark;
    private bool _watchingSystem;

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            string? localData = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            ApplicationPaths paths = ApplicationPaths.Prepare(AppContext.BaseDirectory,
                string.IsNullOrWhiteSpace(localData)
                    ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) : localData,
                OpenDefaultConfiguration);
            Log.Logger = ApplicationLogging.Create(
                paths.ConfigurationPath, paths.LogDirectory);
            Log.ForContext<App>().Information("Application starting. Diagnostic logs: {LogDirectory}", paths.LogDirectory);

            ReadingSettingsResult reading = ReadingSettings.Load(paths.ConfigurationPath);
            foreach (string warning in reading.Warnings)
            {
                Log.ForContext<App>().Warning("{ReadingWarning}", warning);
            }
            _readingSettings = reading.Settings;

            Exception? settingsError = null;
            var settingsStore = new ViewerSettingsStore(paths.ViewerSettingsPath);
            ViewerSettings settings = ViewerSettings.Defaults;
            try
            {
                settings = settingsStore.LoadOrCreate();
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                settingsError = exception;
                Log.ForContext<App>().Warning(exception, "Viewer settings are unavailable");
            }

            var loader = new LogSnapshotLoader();
            var viewModel = new MainViewModel(current => SelectLogFile(settingsStore, current), ChooseDuplicate,
                loader.LoadAsync, settingsStore, Log.ForContext<MainViewModel>());
            _appearance = new AppearanceViewModel(settings.Appearance, ApplyAppearance,
                mode => settingsStore.SetAppearance(mode), Log.ForContext<AppearanceViewModel>());
            MainWindow = new MainWindow(viewModel, settingsStore, _appearance);
            MainWindow.Closed += (_, _) => viewModel.Dispose();
            MainWindow.Show();
            try
            {
                SystemEvents.UserPreferenceChanged += SystemPreferenceChanged;
                _watchingSystem = true;
            }
            catch (Exception exception) when (exception is InvalidOperationException or ExternalException)
            {
                Log.ForContext<App>().Warning(exception, "Windows appearance change notifications are unavailable");
            }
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

    private static Stream OpenDefaultConfiguration()
        => typeof(App).Assembly.GetManifestResourceStream("SerilogExplorer.DefaultAppSettings.json")
            ?? throw new InvalidDataException("The built-in application configuration could not be loaded.");

    private LogOpenRequest? SelectLogFile(ViewerSettingsStore store, LogSnapshot? current)
    {
        var dialog = new OpenLogWindow(new OpenLogViewModel(store, current), store) { Owner = MainWindow };
        return dialog.ShowDialog() == true ? dialog.Request : null;
    }

    private void ApplyAppearance(AppearanceMode mode)
    {
        bool? systemDark = mode == AppearanceMode.System ? Theme.GetSystemTheme() switch
        {
            BaseTheme.Dark => true,
            BaseTheme.Light => false,
            _ => null
        } : null;
        bool dark = AppearanceViewModel.UsesDarkPalette(mode, systemDark);
        if (_dark != dark)
        {
            AppearancePresentation.Apply(Resources, _readingSettings, dark);
            _dark = dark;
        }
    }

    private void SystemPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (!Dispatcher.HasShutdownStarted)
        {
            Dispatcher.BeginInvoke(new Action(() => _appearance?.SystemAppearanceChanged()));
        }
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
        if (_watchingSystem)
        {
            SystemEvents.UserPreferenceChanged -= SystemPreferenceChanged;
            _watchingSystem = false;
        }
        _appearance = null;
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
