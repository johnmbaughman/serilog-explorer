using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SerilogExplorer.Core;

/// <summary>Owns stable typed ordering and the reset/pause boundary between browsing and watching.</summary>
public sealed partial class LogViewModel
{
    /// <summary>Gets the active ordering key; Source means original file order.</summary>
    [ObservableProperty]
    public partial LogSortColumn SortColumn { get; private set; }

    /// <summary>Gets whether the selected column is ordered descending.</summary>
    [ObservableProperty]
    public partial bool SortDescending { get; private set; }

    /// <summary>Gets why watching was paused by browsing controls, or blank when it was not paused by them.</summary>
    [ObservableProperty]
    public partial string WatchingPauseReason { get; private set; } = "";

    /// <summary>Cycles a header through ascending, descending, then source-file order; another column starts ascending.</summary>
    /// <param name="column">The typed column to order, or Source to restore original order.</param>
    public void CycleSort(LogSortColumn column)
    {
        if (!Enum.IsDefined(column))
        {
            throw new ArgumentOutOfRangeException(nameof(column));
        }
        if (_disposed)
        {
            return;
        }
        PauseWatching("column ordering");
        if (column == LogSortColumn.Source || (SortColumn == column && SortDescending))
        {
            SortColumn = LogSortColumn.Source;
            SortDescending = false;
        }
        else if (SortColumn == column)
        {
            SortDescending = true;
        }
        else
        {
            SortDescending = false;
            SortColumn = column;
        }
        ApplyFilters();
    }

    private ImmutableArray<LogEntry> ApplyOrdering(ImmutableArray<LogEntry> entries)
        => SortColumn switch
        {
            LogSortColumn.Timestamp => (SortDescending ? entries.OrderByDescending(entry => entry.Timestamp)
                : entries.OrderBy(entry => entry.Timestamp)).ToImmutableArray(),
            LogSortColumn.Level => (SortDescending ? entries.OrderByDescending(entry => entry.Level)
                : entries.OrderBy(entry => entry.Level)).ToImmutableArray(),
            LogSortColumn.Message => (SortDescending ? entries.OrderByDescending(entry => entry.Message, StringComparer.OrdinalIgnoreCase)
                : entries.OrderBy(entry => entry.Message, StringComparer.OrdinalIgnoreCase)).ToImmutableArray(),
            _ => entries
        };

    private void PauseWatching(string reason)
    {
        if (!_changingFilters && !_disposed && AutoRefreshEnabled)
        {
            AutoRefreshEnabled = false;
            WatchingPauseReason = $"Watching paused by {reason}. Enable Auto-refresh to resume; all filters, log levels, and ordering will reset.";
        }
    }

    private void FilterControlsChanged()
    {
        if (!_changingFilters)
        {
            PauseWatching("filter changes");
            ApplyFilters();
        }
    }

    private void ResetBrowsingForWatching()
    {
        ResetFilterControls();
        SortColumn = LogSortColumn.Source;
        SortDescending = false;
        WatchingPauseReason = "";
        ApplyFilters();
    }
}
