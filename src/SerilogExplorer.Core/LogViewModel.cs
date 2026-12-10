using System.Collections.Immutable;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;
using Serilog.Events;

namespace SerilogExplorer.Core;

/// <summary>Owns one file viewer's snapshot, filters, selection, diagnostics, and read lifetime. Use it on the UI thread.</summary>
public sealed partial class LogViewModel : ObservableObject, IDisposable
{
    private readonly Func<LogOpenRequest, CancellationToken, Task<LogSnapshot>> _loadSnapshot;
    private readonly ViewerSettingsStore _settingsStore;
    private readonly ILogger _logger;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _disposed;
    private LogFilter _appliedFilter;
    private bool _changingFilters;

    /// <summary>Creates the viewer state and its generated commands; use it on the UI thread.</summary>
    /// <param name="loadSnapshot">Loads the selected immutable request using the supplied cancellation token.</param>
    /// <param name="settingsStore">Resolves current named definitions and records successful reads transactionally.</param>
    /// <param name="logger">Receives operation summaries and failures without logging individual displayed entries.</param>
    public LogViewModel(Func<LogOpenRequest, CancellationToken, Task<LogSnapshot>> loadSnapshot, ViewerSettingsStore settingsStore, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(settingsStore);
        ArgumentNullException.ThrowIfNull(loadSnapshot);
        ArgumentNullException.ThrowIfNull(logger);
        _settingsStore = settingsStore;
        _loadSnapshot = loadSnapshot;
        _logger = logger;
        Levels = Enum.GetValues<LogEventLevel>().Select(level => new LogLevelSelection(level)).ToImmutableArray();
        foreach (LogLevelSelection level in Levels)
        {
            level.PropertyChanged += LevelSelectionChanged;
        }

        LogFilter.TryCreate(Levels.Select(level => level.Level), "", "", "", out var initialFilter, out _);
        _appliedFilter = initialFilter!;
    }

    /// <summary>Gets the file label assigned by the workspace, including a suffix for duplicate basenames.</summary>
    [ObservableProperty]
    public partial string TabTitle { get; internal set; } = "Log";

    /// <summary>Gets the observable choices for all six exact Serilog severities.</summary>
    public ImmutableArray<LogLevelSelection> Levels { get; }

    /// <summary>Gets the entries matching the last valid filters in the selected stable ordering.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MatchingEntryCount), nameof(HasEntries), nameof(Status), nameof(Description))]
    public partial ImmutableArray<LogEntry> VisibleEntries { get; private set; } = [];

    /// <summary>Gets the number of entries currently visible after filtering.</summary>
    public int MatchingEntryCount => VisibleEntries.Length;

    /// <summary>Gets the number of parsed entries in the loaded snapshot.</summary>
    public int TotalEntryCount => Entries.Length;

    /// <summary>Gets or sets the case-insensitive literal search text for complete raw entries.</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    /// <summary>Gets or sets the optional inclusive lower timestamp bound as written in the log.</summary>
    [ObservableProperty]
    public partial string StartText { get; set; } = "";

    /// <summary>Gets or sets the optional inclusive upper timestamp bound as written in the log.</summary>
    [ObservableProperty]
    public partial string EndText { get; set; } = "";

    /// <summary>Gets validation feedback while the last valid filters remain applied.</summary>
    [ObservableProperty]
    public partial string FilterError { get; private set; } = "";

    /// <summary>Gets the last successfully loaded snapshot, retained when another load fails.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Entries), nameof(Diagnostics), nameof(UnrecognizedText),
        nameof(CurrentFilePath), nameof(CurrentTemplateName), nameof(TabToolTip), nameof(WarningSummary), nameof(TotalEntryCount), nameof(Status), nameof(Description),
        nameof(EarliestLogTimestamp), nameof(LatestLogTimestamp))]
    public partial LogSnapshot? Snapshot { get; private set; }

    /// <summary>Gets the full file path and actual loaded template for the tab's tooltip.</summary>
    public string TabToolTip => CurrentFilePath + Environment.NewLine + CurrentTemplateName;

    /// <summary>Gets all parsed entries from the loaded snapshot, before filtering.</summary>
    public ImmutableArray<LogEntry> Entries => Snapshot?.Content.Entries ?? [];

    /// <summary>Gets parsing and file-change warnings for the loaded snapshot.</summary>
    public ImmutableArray<LogDiagnostic> Diagnostics => Snapshot?.Content.Diagnostics ?? [];

    /// <summary>Gets source content before the first recognized entry.</summary>
    public string UnrecognizedText => Snapshot?.Content.UnrecognizedText ?? "";

    /// <summary>Gets the loaded file path, or a placeholder when no file is selected.</summary>
    public string CurrentFilePath => Snapshot?.FilePath ?? "No file selected";

    /// <summary>Gets the definition actually used for the displayed snapshot, including temporary selection provenance.</summary>
    public string CurrentTemplateName => Snapshot is null ? "" : "Template: " + Snapshot.Template.Name
        + (Snapshot.UsesTemporaryTemplate ? " (temporary built-in)" : "");

    /// <summary>Gets optional captured core header fields as readable rendered text, without reconstructing property types.</summary>
    public string SelectedEntryFields => SelectedEntry is null ? "" : string.Join(Environment.NewLine,
        SelectedEntry.RenderedFields.Where(pair => pair.Key != "SourceContext").OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => $"{pair.Key}: {pair.Value}"));

    /// <summary>Gets whether the filtered view contains any entries.</summary>
    public bool HasEntries => !VisibleEntries.IsEmpty;

    /// <summary>Gets a warning-count summary, or an empty string when there are no warnings.</summary>
    public string WarningSummary => Diagnostics.IsEmpty ? ""
        : $"Warnings: {Diagnostics.Length:N0}. Inspect the Warnings and Unrecognized text tabs.";

    /// <summary>Gets loading state or matching/total entry and warning counts.</summary>
    public string Status => IsBusy ? "Loading snapshot…"
        : Snapshot is null ? "No log file loaded"
            : $"Entries: {MatchingEntryCount:N0} / {TotalEntryCount:N0} | Warnings: {Diagnostics.Length:N0}";

    /// <summary>Gets explanatory text for loading, empty, unrecognized, or zero-match states.</summary>
    public string Description => Snapshot is null
        ? IsBusy ? "Reading the selected log file…" : "Open a log file to browse its entries."
        : HasEntries ? "" : !Entries.IsEmpty ? "No entries match the current filters."
            : Snapshot.Content.OriginalText.Length == 0 ? "This file is empty."
                : "No supported entries found. Inspect the Warnings and Unrecognized text tabs.";

    /// <summary>Gets the selected entry's inclusive source line range, or a selection prompt.</summary>
    public string SelectedEntryLocation => SelectedEntry is { } entry
        ? $"Lines {entry.StartLine:N0}–{entry.EndLine:N0}" : "Select an entry to inspect its details.";

    /// <summary>Gets or sets the entry displayed in the details and raw-entry panes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedEntryLocation), nameof(SelectedEntryFields))]
    public partial LogEntry? SelectedEntry { get; set; }

    /// <summary>Gets the latest file-operation error while retaining the displayed snapshot.</summary>
    [ObservableProperty]
    public partial string ErrorMessage { get; private set; } = "";

    /// <summary>Gets a history/settings warning for the displayed successful read, without treating the read as a failure.</summary>
    [ObservableProperty]
    public partial string HistoryWarning { get; private set; } = "";

    /// <summary>Gets whether selection or loading is in progress and conflicting commands are disabled.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status), nameof(Description))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand), nameof(ClearFiltersCommand))]
    public partial bool IsBusy { get; private set; }

    partial void OnSearchTextChanged(string value)
    {
        if (value is null)
        {
            SearchText = "";
            return;
        }

        FilterControlsChanged();
    }

    partial void OnStartTextChanged(string value)
    {
        if (value is null)
        {
            StartText = "";
            return;
        }

        FilterControlsChanged();
    }

    partial void OnEndTextChanged(string value)
    {
        if (value is null)
        {
            EndText = "";
            return;
        }

        FilterControlsChanged();
    }

    private void NotifyCommands()
    {
        // Disposal changes a non-observable lifecycle guard, so invalidate the
        // generated commands explicitly as well as through IsBusy notifications.
        RefreshCommand.NotifyCanExecuteChanged();
        ClearFiltersCommand.NotifyCanExecuteChanged();
    }

    private void LevelSelectionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LogLevelSelection.IsSelected))
        {
            FilterControlsChanged();
        }
    }

    private void ApplyFilters(bool resetSelection = false)
    {
        if (_changingFilters || _disposed)
        {
            return;
        }

        if (LogFilter.TryCreate(Levels.Where(level => level.IsSelected).Select(level => level.Level),
            StartText, EndText, SearchText, out var filter, out var error))
        {
            _appliedFilter = filter!;
        }

        FilterError = error.Length == 0 ? "" : error + " The last valid filters remain applied.";
        ImmutableArray<LogEntry> filtered = ApplyOrdering(_appliedFilter.Apply(Entries));
        // Save selection before notifying the grid, which may clear SelectedItem
        // while its ItemsSource changes. Preserve only entries still in this view.
        LogEntry? nextSelection = !resetSelection && SelectedEntry is { } selected
            && filtered.Any(entry => ReferenceEquals(entry, selected)) ? selected : filtered.FirstOrDefault();
        VisibleEntries = filtered;
        SelectedEntry = nextSelection;
    }

    [RelayCommand(CanExecute = nameof(CanClearFilters))]
    private void ClearFilters()
    {
        if (_disposed)
        {
            return;
        }

        PauseWatching("clearing filters");
        ResetFilterControls();
        ApplyFilters();
    }

    private void ResetFilterControls()
    {
        _changingFilters = true;
        try
        {
            SearchText = "";
            StartText = "";
            EndText = "";
            foreach (LogLevelSelection level in Levels)
            {
                level.IsSelected = true;
            }
        }
        finally
        {
            _changingFilters = false;
        }

    }

    /// <summary>Cancels active loading, releases subscriptions and lifetime resources, and disables commands; repeated calls are safe.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _autoGeneration++;
        _automaticCancellation?.Cancel();
        _lifetime.Cancel();
        _lifetime.Dispose();
        foreach (LogLevelSelection level in Levels)
        {
            level.PropertyChanged -= LevelSelectionChanged;
        }
        NotifyCommands();
    }
}
