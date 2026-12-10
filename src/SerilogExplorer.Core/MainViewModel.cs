using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;

namespace SerilogExplorer.Core;

/// <summary>Owns the window's tabs, file selection, and pending opens. All operations belong on the UI thread.</summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly ObservableCollection<LogViewModel> _tabs = [];
    private readonly HashSet<LogViewModel> _pending = [];
    private readonly HashSet<string> _openingPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<LogSnapshot?, LogOpenRequest?> _selectLog;
    private readonly Func<LogViewModel, DuplicateFileChoice> _chooseDuplicate;
    private readonly Func<LogOpenRequest, CancellationToken, Task<LogSnapshot>> _loadSnapshot;
    private readonly ViewerSettingsStore _settingsStore;
    private readonly ILogger _logger;
    private bool _choosing;
    private bool _disposed;

    /// <summary>Creates an empty workspace sharing one settings store and stateless snapshot loader.</summary>
    /// <param name="selectLog">Returns an explicit selection using the active snapshot as context, or null on cancel.</param>
    /// <param name="chooseDuplicate">Presents the matching tab and returns the user's duplicate-file decision.</param>
    /// <param name="loadSnapshot">Reads independent immutable file/template requests.</param>
    /// <param name="settingsStore">Owns shared catalog and history transactions.</param>
    /// <param name="logger">Receives operation summaries and failures.</param>
    public MainViewModel(Func<LogSnapshot?, LogOpenRequest?> selectLog,
        Func<LogViewModel, DuplicateFileChoice> chooseDuplicate,
        Func<LogOpenRequest, CancellationToken, Task<LogSnapshot>> loadSnapshot,
        ViewerSettingsStore settingsStore, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(selectLog);
        ArgumentNullException.ThrowIfNull(chooseDuplicate);
        ArgumentNullException.ThrowIfNull(loadSnapshot);
        ArgumentNullException.ThrowIfNull(settingsStore);
        ArgumentNullException.ThrowIfNull(logger);
        _selectLog = selectLog;
        _chooseDuplicate = chooseDuplicate;
        _loadSnapshot = loadSnapshot;
        _settingsStore = settingsStore;
        _logger = logger;
        Tabs = new(_tabs);
    }

    /// <summary>Gets the application window title.</summary>
    public string Title => "Serilog Explorer";

    /// <summary>Gets durable tabs in display order; failed and pending opens are excluded.</summary>
    public ReadOnlyObservableCollection<LogViewModel> Tabs { get; }

    /// <summary>Gets whether there are no loaded file tabs.</summary>
    public bool IsEmpty => _tabs.Count == 0;

    /// <summary>Gets or sets the active tab used as context for subsequent window commands.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand), nameof(CloseCommand), nameof(NextTabCommand), nameof(PreviousTabCommand))]
    public partial LogViewModel? SelectedTab { get; set; }

    /// <summary>Gets the latest Open error; existing tab snapshots and their own errors are retained.</summary>
    [ObservableProperty]
    public partial string ErrorMessage { get; private set; } = "";

    /// <summary>Gets the number of independent reads that have not yet produced durable tabs.</summary>
    [ObservableProperty]
    public partial int PendingOpenCount { get; private set; }

    private bool CanOpen() => !_disposed && !_choosing;
    private bool CanRefresh() => !_disposed && SelectedTab?.RefreshCommand.CanExecute(null) == true;
    private bool CanClose() => !_disposed && SelectedTab is not null;
    private bool CanCycle() => !_disposed && _tabs.Count > 1;

    [RelayCommand(CanExecute = nameof(CanOpen), AllowConcurrentExecutions = true)]
    private async Task OpenAsync()
    {
        if (!CanOpen())
        {
            return;
        }
        LogViewModel? candidate = null;
        string? openingPath = null;
        bool ownsReservation = false;
        try
        {
            LogOpenRequest? request;
            _choosing = true;
            OpenCommand.NotifyCanExecuteChanged();
            try
            {
                request = _selectLog(SelectedTab?.Snapshot);
                if (request is null || _disposed)
                {
                    return;
                }
                openingPath = Path.GetFullPath(request.FilePath);
                LogViewModel? existing = _tabs.FirstOrDefault(tab => tab == SelectedTab && Matches(tab, openingPath))
                    ?? _tabs.FirstOrDefault(tab => Matches(tab, openingPath));
                if (existing is not null)
                {
                    DuplicateFileChoice choice = _chooseDuplicate(existing);
                    if (_disposed || choice == DuplicateFileChoice.Cancel)
                    {
                        return;
                    }
                    if (choice == DuplicateFileChoice.Switch)
                    {
                        SelectedTab = existing;
                        return;
                    }
                    request = existing.ResolveDuplicateRequest();
                }
            }
            finally
            {
                _choosing = false;
                OpenCommand.NotifyCanExecuteChanged();
            }
            if (!_openingPaths.Add(openingPath))
            {
                ErrorMessage = "This file is already being opened. Wait for its tab, then use Open again.";
                return;
            }
            ownsReservation = true;
            ErrorMessage = "";
            candidate = new(_loadSnapshot, _settingsStore, _logger);
            _pending.Add(candidate);
            PendingOpenCount = _pending.Count;
            if (await candidate.LoadAsync(request))
            {
                if (!_disposed)
                {
                    candidate.PropertyChanged += TabChanged;
                    candidate.RefreshCommand.CanExecuteChanged += TabCommandChanged;
                    _tabs.Add(candidate);
                    UpdateHeaders();
                    SelectedTab = candidate;
                    _pending.Remove(candidate);
                    candidate = null; // The durable collection now owns its lifetime.
                }
            }
            else if (!_disposed)
            {
                ErrorMessage = candidate.ErrorMessage;
            }
        }
        catch (Exception exception)
        {
            if (!_disposed)
            {
                ErrorMessage = "Could not open a log file. " + exception.Message;
                _logger.Error(exception, "Open log operation failed");
            }
        }
        finally
        {
            if (ownsReservation && openingPath is not null)
            {
                _openingPaths.Remove(openingPath);
            }
            if (candidate is not null)
            {
                _pending.Remove(candidate);
                candidate.Dispose();
            }
            PendingOpenCount = _pending.Count;
        }
    }

    private static bool Matches(LogViewModel tab, string path)
        => string.Equals(Path.GetFullPath(tab.CurrentFilePath), path, StringComparison.OrdinalIgnoreCase);

    [RelayCommand(CanExecute = nameof(CanRefresh), AllowConcurrentExecutions = true)]
    private Task RefreshAsync()
    {
        LogViewModel? target = SelectedTab;
        if (!CanRefresh() || target is null)
        {
            return Task.CompletedTask;
        }
        ErrorMessage = "";
        return target.RefreshCommand.ExecuteAsync(null);
    }

    [RelayCommand(CanExecute = nameof(CanClose))]
    private void Close() => CloseTab(SelectedTab);

    /// <summary>Closes one owned tab, canceling its reads and selecting a neighbor when necessary.</summary>
    /// <param name="tab">The tab to close; null or an unowned tab is ignored.</param>
    public void CloseTab(LogViewModel? tab)
    {
        if (_disposed || tab is null || !_tabs.Contains(tab))
        {
            return;
        }
        int index = _tabs.IndexOf(tab);
        bool active = SelectedTab == tab;
        tab.PropertyChanged -= TabChanged;
        tab.RefreshCommand.CanExecuteChanged -= TabCommandChanged;
        tab.Dispose();
        _tabs.Remove(tab);
        if (active)
        {
            SelectedTab = _tabs.Count == 0 ? null : _tabs[Math.Min(index, _tabs.Count - 1)];
        }
        UpdateHeaders();
    }

    [RelayCommand(CanExecute = nameof(CanCycle))]
    private void NextTab() => Cycle(1);

    [RelayCommand(CanExecute = nameof(CanCycle))]
    private void PreviousTab() => Cycle(-1);

    private void Cycle(int direction)
    {
        if (CanCycle())
        {
            SelectedTab = _tabs[(_tabs.IndexOf(SelectedTab!) + direction + _tabs.Count) % _tabs.Count];
        }
    }

    private void TabChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LogViewModel.IsBusy))
        {
            RefreshCommand.NotifyCanExecuteChanged();
        }
    }

    private void TabCommandChanged(object? sender, EventArgs e) => RefreshCommand.NotifyCanExecuteChanged();

    private void UpdateHeaders()
    {
        foreach (IGrouping<string, LogViewModel> group in _tabs.GroupBy(tab => Path.GetFileName(tab.CurrentFilePath), StringComparer.OrdinalIgnoreCase))
        {
            int index = 0;
            foreach (LogViewModel tab in group)
            {
                tab.TabTitle = group.Count() == 1 ? group.Key : $"{group.Key} ({++index})";
            }
        }
        OnPropertyChanged(nameof(IsEmpty));
        CloseCommand.NotifyCanExecuteChanged();
        NextTabCommand.NotifyCanExecuteChanged();
        PreviousTabCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Cancels all pending opens and tab reads, then releases their subscriptions; repeated calls are safe.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        foreach (LogViewModel tab in _tabs.Concat(_pending).Distinct())
        {
            tab.PropertyChanged -= TabChanged;
            tab.RefreshCommand.CanExecuteChanged -= TabCommandChanged;
            tab.Dispose();
        }
        OpenCommand.NotifyCanExecuteChanged();
        RefreshCommand.NotifyCanExecuteChanged();
        CloseCommand.NotifyCanExecuteChanged();
        NextTabCommand.NotifyCanExecuteChanged();
        PreviousTabCommand.NotifyCanExecuteChanged();
    }
}
