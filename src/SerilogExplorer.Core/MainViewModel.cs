using System.Collections.Immutable;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;
using Serilog.Events;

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
    private string searchText = "";
    private string startText = "";
    private string endText = "";
    private string filterError = "";
    private ImmutableArray<LogEntry> visibleEntries = [];
    private LogFilter appliedFilter;
    private bool changingFilters;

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
        ClearFiltersCommand = new RelayCommand(ClearFilters, () => !disposed);
        Levels = Enum.GetValues<LogEventLevel>().Select(level => new LogLevelSelection(level)).ToImmutableArray();
        foreach (var level in Levels)
        {
            level.PropertyChanged += LevelSelectionChanged;
        }

        LogFilter.TryCreate(Levels.Select(level => level.Level), "", "", "", out var initialFilter, out _);
        appliedFilter = initialFilter!;
    }

    public string Title => "Serilog Explorer";

    public IAsyncRelayCommand OpenCommand { get; }

    public IAsyncRelayCommand RefreshCommand { get; }

    public IRelayCommand ClearFiltersCommand { get; }

    public ImmutableArray<LogLevelSelection> Levels { get; }

    public ImmutableArray<LogEntry> VisibleEntries => visibleEntries;

    public int MatchingEntryCount => VisibleEntries.Length;

    public int TotalEntryCount => Entries.Length;

    public string SearchText
    {
        get => searchText;
        set
        {
            if (SetProperty(ref searchText, value ?? ""))
            {
                ApplyFilters();
            }
        }
    }

    public string StartText
    {
        get => startText;
        set
        {
            if (SetProperty(ref startText, value ?? ""))
            {
                ApplyFilters();
            }
        }
    }

    public string EndText
    {
        get => endText;
        set
        {
            if (SetProperty(ref endText, value ?? ""))
            {
                ApplyFilters();
            }
        }
    }

    public string FilterError
    {
        get => filterError;
        private set => SetProperty(ref filterError, value);
    }

    public LogSnapshot? Snapshot => snapshot;

    public ImmutableArray<LogEntry> Entries => snapshot?.Content.Entries ?? [];

    public ImmutableArray<LogDiagnostic> Diagnostics => snapshot?.Content.Diagnostics ?? [];

    public string UnrecognizedText => snapshot?.Content.UnrecognizedText ?? "";

    public string CurrentFilePath => snapshot?.FilePath ?? "No file selected";

    public bool HasEntries => !VisibleEntries.IsEmpty;

    public string WarningSummary => Diagnostics.IsEmpty ? ""
        : $"Warnings: {Diagnostics.Length:N0}. Inspect the Warnings and Unrecognized text tabs.";

    public string Status => IsBusy ? "Loading snapshot…"
        : snapshot is null ? "No log file loaded"
            : $"Entries: {MatchingEntryCount:N0} / {TotalEntryCount:N0} | Warnings: {Diagnostics.Length:N0}";

    public string Description => snapshot is null
        ? IsBusy ? "Reading the selected log file…" : "Open a log file to browse its entries."
        : HasEntries ? "" : !Entries.IsEmpty ? "No entries match the current filters."
            : snapshot.Content.OriginalText.Length == 0 ? "This file is empty."
                : "No supported entries found. Inspect the Warnings and Unrecognized text tabs.";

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
            OnPropertyChanged(nameof(WarningSummary));
            OnPropertyChanged(nameof(TotalEntryCount));
            ApplyFilters(resetSelection: true);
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
        ClearFiltersCommand.NotifyCanExecuteChanged();
    }

    private void LevelSelectionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LogLevelSelection.IsSelected))
        {
            ApplyFilters();
        }
    }

    private void ApplyFilters(bool resetSelection = false)
    {
        if (changingFilters || disposed)
        {
            return;
        }

        if (LogFilter.TryCreate(Levels.Where(level => level.IsSelected).Select(level => level.Level),
            StartText, EndText, SearchText, out var filter, out var error))
        {
            appliedFilter = filter!;
        }

        FilterError = error.Length == 0 ? "" : error + " The last valid filters remain applied.";
        var filtered = appliedFilter.Apply(Entries);
        // Save selection before notifying the grid, which may clear SelectedItem
        // while its ItemsSource changes. Preserve only entries still in this view.
        var nextSelection = !resetSelection && SelectedEntry is { } selected
            && filtered.Any(entry => ReferenceEquals(entry, selected)) ? selected : filtered.FirstOrDefault();
        visibleEntries = filtered;
        OnPropertyChanged(nameof(VisibleEntries));
        OnPropertyChanged(nameof(MatchingEntryCount));
        OnPropertyChanged(nameof(HasEntries));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(Description));
        SelectedEntry = nextSelection;
    }

    private void ClearFilters()
    {
        if (disposed)
        {
            return;
        }

        changingFilters = true;
        try
        {
            SearchText = "";
            StartText = "";
            EndText = "";
            foreach (var level in Levels)
            {
                level.IsSelected = true;
            }
        }
        finally
        {
            changingFilters = false;
        }

        ApplyFilters();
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
        foreach (var level in Levels)
        {
            level.PropertyChanged -= LevelSelectionChanged;
        }
        NotifyCommands();
    }
}
