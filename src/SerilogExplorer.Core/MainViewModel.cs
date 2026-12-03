using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;

namespace SerilogExplorer.Core;

/// <summary>Owns the displayed snapshot. Construct and execute commands on the UI thread.</summary>
public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly Func<string?> selectFile;
    private readonly Func<string, CancellationToken, Task<LogSnapshot>> loadSnapshot;
    private readonly ILogger logger;
    private readonly CancellationTokenSource lifetime = new();
    private LogSnapshot? snapshot;
    private LogEntry? selectedEntry;
    private bool isBusy;
    private bool disposed;
    private string errorMessage = "";

    public MainViewModel(Func<string?> selectFile,
        Func<string, CancellationToken, Task<LogSnapshot>> loadSnapshot, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(selectFile);
        ArgumentNullException.ThrowIfNull(loadSnapshot);
        ArgumentNullException.ThrowIfNull(logger);
        this.selectFile = selectFile;
        this.loadSnapshot = loadSnapshot;
        this.logger = logger;
        OpenCommand = new AsyncRelayCommand(() => LoadAsync(selectNewFile: true), CanOpen);
        RefreshCommand = new AsyncRelayCommand(() => LoadAsync(selectNewFile: false), CanRefresh);
    }

    public string Title => "Serilog Explorer";

    public IAsyncRelayCommand OpenCommand { get; }

    public IAsyncRelayCommand RefreshCommand { get; }

    public LogSnapshot? Snapshot => snapshot;

    public ImmutableArray<LogEntry> Entries => snapshot?.Content.Entries ?? [];

    public ImmutableArray<LogDiagnostic> Diagnostics => snapshot?.Content.Diagnostics ?? [];

    public string UnrecognizedText => snapshot?.Content.UnrecognizedText ?? "";

    public string CurrentFilePath => snapshot?.FilePath ?? "No file selected";

    public bool HasEntries => !Entries.IsEmpty;

    public string WarningSummary => Diagnostics.IsEmpty ? ""
        : $"Warnings: {Diagnostics.Length:N0}. Inspect the Warnings and Unrecognized text tabs.";

    public string Status => IsBusy ? "Loading snapshot…"
        : snapshot is null ? "No log file loaded" : $"Entries: {Entries.Length:N0} | Warnings: {Diagnostics.Length:N0}";

    public string Description => snapshot is null
        ? IsBusy ? "Reading the selected log file…" : "Open a log file to browse its entries."
        : HasEntries ? "" : snapshot.Content.OriginalText.Length == 0
            ? "This file is empty." : "No supported entries found. Inspect the Warnings and Unrecognized text tabs.";

    public string SelectedEntryLocation => SelectedEntry is { } entry
        ? $"Lines {entry.StartLine:N0}–{entry.EndLine:N0}" : "Select an entry to inspect its details.";

    public LogEntry? SelectedEntry
    {
        get => selectedEntry;
        set
        {
            if (SetProperty(ref selectedEntry, value))
            {
                OnPropertyChanged(nameof(SelectedEntryLocation));
            }
        }
    }

    public string ErrorMessage
    {
        get => errorMessage;
        private set => SetProperty(ref errorMessage, value);
    }

    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetProperty(ref isBusy, value))
            {
                OnPropertyChanged(nameof(Status));
                OnPropertyChanged(nameof(Description));
                NotifyCommands();
            }
        }
    }

    private bool CanOpen() => !IsBusy && !disposed;

    private bool CanRefresh() => CanOpen() && snapshot is not null;

    private async Task LoadAsync(bool selectNewFile)
    {
        // Commands run on the UI thread. Guard their shared operation as well as
        // CanExecute, including direct ExecuteAsync calls while a load is pending.
        if (!CanOpen() || (!selectNewFile && snapshot is null))
        {
            return;
        }

        IsBusy = true;
        string? path = null;
        try
        {
            path = selectNewFile ? selectFile() : snapshot!.FilePath;
            if (path is null)
            {
                return;
            }

            ErrorMessage = "";
            var loaded = await loadSnapshot(path, lifetime.Token);
            if (disposed)
            {
                return;
            }

            snapshot = loaded;
            OnPropertyChanged(nameof(Snapshot));
            OnPropertyChanged(nameof(Entries));
            OnPropertyChanged(nameof(Diagnostics));
            OnPropertyChanged(nameof(UnrecognizedText));
            OnPropertyChanged(nameof(CurrentFilePath));
            OnPropertyChanged(nameof(HasEntries));
            OnPropertyChanged(nameof(WarningSummary));
            OnPropertyChanged(nameof(Description));
            SelectedEntry = Entries.IsEmpty ? null : Entries[0];
            logger.Information("Loaded log snapshot {FilePath}: {EntryCount} entries, {WarningCount} warnings",
                loaded.FilePath, Entries.Length, Diagnostics.Length);
        }
        catch (OperationCanceledException)
        {
            if (!disposed)
            {
                ErrorMessage = "Loading was canceled. The displayed snapshot was kept.";
            }
        }
        catch (Exception exception)
        {
            if (!disposed)
            {
                ErrorMessage = path is null ? $"Could not select a log file. {exception.Message}"
                    : $"Could not load '{path}'. {exception.Message}";
                logger.Error(exception, "Log file operation failed for {FilePath}", path);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void NotifyCommands()
    {
        OpenCommand.NotifyCanExecuteChanged();
        RefreshCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        lifetime.Cancel();
        lifetime.Dispose();
        NotifyCommands();
    }
}
