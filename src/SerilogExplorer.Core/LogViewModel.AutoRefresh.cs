using CommunityToolkit.Mvvm.ComponentModel;

namespace SerilogExplorer.Core;

/// <summary>Coordinates change checks and frozen-definition automatic reads without owning a timer.</summary>
public sealed partial class LogViewModel
{
    private bool _checkingUpdates;
    private int _autoGeneration;
    private CancellationTokenSource? _automaticCancellation;

    /// <summary>Gets or sets whether this tab should check its loaded path for changes; initially disabled.</summary>
    [ObservableProperty]
    public partial bool AutoRefreshEnabled { get; set; }

    /// <summary>Gets or sets whether successful automatic reads select the last matching entry.</summary>
    [ObservableProperty]
    public partial bool FollowNewest { get; set; }

    /// <summary>Gets whether an automatic snapshot read is replacing this tab's content.</summary>
    [ObservableProperty]
    public partial bool IsAutoRefreshing { get; private set; }

    /// <summary>Gets recoverable automatic-update feedback, separately from manual file-operation errors.</summary>
    [ObservableProperty]
    public partial string AutoRefreshWarning { get; private set; } = "";

    partial void OnAutoRefreshEnabledChanged(bool value)
    {
        _autoGeneration++;
        if (!value)
        {
            _automaticCancellation?.Cancel();
            AutoRefreshWarning = "";
        }
        else if (!_disposed)
        {
            ResetBrowsingForWatching();
            if (FollowNewest)
            {
                SelectedEntry = VisibleEntries.LastOrDefault();
            }
        }
    }

    partial void OnFollowNewestChanged(bool value)
    {
        if (value && AutoRefreshEnabled && !_disposed)
        {
            SelectedEntry = VisibleEntries.LastOrDefault();
        }
    }

    /// <summary>Checks the loaded path off-thread and rereads detected changes using the loaded definition. Invoke on the UI thread.</summary>
    /// <returns>A task completing after this check or automatic read; concurrent checks and same-tab reads are skipped.</returns>
    public async Task CheckForUpdatesAsync()
    {
        if (!AutoRefreshEnabled || _disposed || _checkingUpdates || IsBusy || Snapshot is null)
        {
            return;
        }
        _checkingUpdates = true;
        int generation = _autoGeneration;
        LogSnapshot baseline = Snapshot;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _automaticCancellation = operation;
        try
        {
            LogFileStamp stamp = await Task.Run(() => LogFileStamp.FromPath(baseline.FilePath), operation.Token);
            if (!CanPublishAutomatic(generation) || IsBusy || !ReferenceEquals(Snapshot, baseline))
            {
                return;
            }
            if (stamp == baseline.FileStamp)
            {
                AutoRefreshWarning = "";
                return;
            }
            var request = new LogOpenRequest(baseline.FilePath, CompiledLogTemplate.Compile(baseline.Template), baseline.UsesTemporaryTemplate);
            await ReadAsync(() => request, automatic: true, operation.Token, generation);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
            // Disabling or disposing a tab is an intentional stop, not an automatic-update failure.
        }
        catch (Exception exception)
        {
            if (CanPublishAutomatic(generation))
            {
                ReportAutomaticFailure(exception, baseline.FilePath);
            }
        }
        finally
        {
            _automaticCancellation = null;
            _checkingUpdates = false;
        }
    }

    private bool CanPublishAutomatic(int generation)
        => !_disposed && AutoRefreshEnabled && generation == _autoGeneration;

    private void ReportAutomaticFailure(Exception exception, string path)
    {
        string warning = $"Auto-refresh could not update '{path}'. {exception.Message} The last snapshot was kept; checking will continue.";
        if (AutoRefreshWarning != warning)
        {
            AutoRefreshWarning = warning;
            _logger.Warning(exception, "Automatic log read failed for {FilePath}", path);
        }
    }

    private void PreserveAutomaticSelection(LogEntry? previous)
    {
        SelectedEntry = FollowNewest ? VisibleEntries.LastOrDefault()
            : previous is null ? VisibleEntries.FirstOrDefault()
                : VisibleEntries.FirstOrDefault(entry => entry.StartLine == previous.StartLine
                    && entry.RawText.StartsWith(previous.RawText, StringComparison.Ordinal)) ?? VisibleEntries.FirstOrDefault();
    }
}
