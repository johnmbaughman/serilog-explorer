using CommunityToolkit.Mvvm.Input;

namespace SerilogExplorer.Core;

/// <summary>Coordinates explicit Open requests, current-definition Refresh, and post-read history persistence.</summary>
public sealed partial class LogViewModel
{
    private bool _historyRecorded;
    private bool CanRead() => !IsBusy && !_disposed;
    private bool CanRefresh() => CanRead() && Snapshot is not null;
    private bool CanClearFilters() => !_disposed;

    /// <summary>Reads an explicit request into this viewer, retaining its snapshot on failure.</summary>
    /// <param name="request">The immutable file/template choice owned by this read.</param>
    /// <returns>Whether a snapshot was published successfully before disposal.</returns>
    public Task<bool> LoadAsync(LogOpenRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ReadAsync(() => request);
    }

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task RefreshAsync() => CanRefresh() ? ReadAsync(() => ResolveRefresh(Snapshot!)) : Task.CompletedTask;

    private async Task<bool> ReadAsync(Func<LogOpenRequest> resolveRequest, bool automatic = false,
        CancellationToken cancellationToken = default, int autoGeneration = 0)
    {
        if (!CanRead())
        {
            return false;
        }
        IsBusy = true;
        IsAutoRefreshing = automatic;
        string? path = Snapshot?.FilePath;
        try
        {
            LogOpenRequest request = resolveRequest();
            path = request.FilePath;
            if (!automatic)
            {
                ErrorMessage = "";
            }
            LogSnapshot loaded = await _loadSnapshot(request, automatic ? cancellationToken : _lifetime.Token);
            if (_disposed || (automatic && !CanPublishAutomatic(autoGeneration)))
            {
                return false;
            }
            LogEntry? previousSelection = SelectedEntry;
            Snapshot = loaded;
            ApplyFilters(resetSelection: true);
            AutoRefreshWarning = "";
            if (automatic)
            {
                PreserveAutomaticSelection(previousSelection);
            }
            else
            {
                RecordHistory(loaded, request.IsTemporary);
                _logger.Information("Loaded log snapshot {FilePath} with {TemplateName}: {EntryCount} entries, {WarningCount} warnings",
                    loaded.FilePath, loaded.Template.Name, Entries.Length, Diagnostics.Length);
            }
            return true;
        }
        catch (OperationCanceledException)
        {
            if (automatic)
            {
                if (CanPublishAutomatic(autoGeneration) && !cancellationToken.IsCancellationRequested)
                {
                    ReportAutomaticFailure(new OperationCanceledException("The automatic read was canceled."), path ?? "");
                }
            }
            else if (!_disposed)
            {
                ErrorMessage = "Loading was canceled. The displayed snapshot was kept.";
            }
        }
        catch (Exception exception)
        {
            if (automatic)
            {
                if (CanPublishAutomatic(autoGeneration))
                {
                    ReportAutomaticFailure(exception, path ?? "");
                }
            }
            else if (!_disposed)
            {
                ErrorMessage = path is null ? $"Could not load a log file. {exception.Message}"
                    : $"Could not load '{path}'. {exception.Message}";
                _logger.Error(exception, "Log file operation failed for {FilePath}", path);
            }
        }
        finally
        {
            IsAutoRefreshing = false;
            IsBusy = false;
        }
        return false;
    }

    /// <summary>Resolves this tab's template choice for an intentional duplicate without changing this tab.</summary>
    /// <returns>A current saved definition, or the explicitly selected temporary definition.</returns>
    internal LogOpenRequest ResolveDuplicateRequest()
    {
        LogSnapshot snapshot = Snapshot ?? throw new InvalidOperationException("The tab has no loaded file.");
        return snapshot.UsesTemporaryTemplate
            ? new(snapshot.FilePath, CompiledLogTemplate.Compile(snapshot.Template), true)
            : ResolveRefresh(snapshot);
    }

    private LogOpenRequest ResolveRefresh(LogSnapshot snapshot)
    {
        if (snapshot.UsesTemporaryTemplate)
        {
            throw new InvalidOperationException("This snapshot used a temporary built-in template. Use Open to choose a template again.");
        }
        ViewerSettings settings = _settingsStore.LoadOrCreate();
        string fullPath = Path.GetFullPath(snapshot.FilePath);
        // A failed write may leave an older file association behind; it must not override the choice actually loaded.
        RecentLogFile? recent = _historyRecorded ? settings.History.Files.FirstOrDefault(file =>
            string.Equals(file.Path, fullPath, StringComparison.OrdinalIgnoreCase)) : null;
        if (recent is not null && recent.TemplateName is null)
        {
            throw new InvalidOperationException("The associated template was deleted. Use Open to choose a valid template.");
        }
        // Another instance can open this path with a different template. Keep this view's named choice when it still exists.
        LogTemplate? current = settings.Templates.FirstOrDefault(item => string.Equals(item.Name, snapshot.Template.Name, StringComparison.OrdinalIgnoreCase));
        LogTemplate definition = current ?? settings.Templates.FirstOrDefault(item => string.Equals(item.Name, recent?.TemplateName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("The associated template was deleted or is unavailable. Use Open to choose a valid template.");
        return new(snapshot.FilePath, CompiledLogTemplate.Compile(definition));
    }

    private void RecordHistory(LogSnapshot loaded, bool temporary)
    {
        _historyRecorded = false;
        if (temporary)
        {
            HistoryWarning = "Opened with a temporary built-in template. Recent history was not saved. "
                + "Repair settings and use Open to choose a saved template before manually refreshing.";
            return;
        }
        try
        {
            _settingsStore.RecordOpen(loaded.FilePath, loaded.Template.Name);
            _historyRecorded = true;
            HistoryWarning = "";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        {
            HistoryWarning = "The log was loaded, but recent history could not be saved. " + exception.Message;
            _logger.Warning(exception, "Could not record successful log read for {FilePath}", loaded.FilePath);
        }
    }
}
