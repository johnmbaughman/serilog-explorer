using System.IO;
using System.Text;
using Moq;
using Serilog;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Tests serialized file operations, displayed state, and command availability.</summary>
public sealed class MainViewModelTests : IDisposable
{
    private readonly string _settingsDirectory = Path.Combine(Path.GetTempPath(), "SerilogExplorer-viewer-" + Guid.NewGuid().ToString("N"));
    private readonly ViewerSettingsStore _settingsStore;

    /// <summary>Creates isolated real settings for refresh resolution and post-read history transactions.</summary>
    public MainViewModelTests()
    {
        Directory.CreateDirectory(_settingsDirectory);
        _settingsStore = new(Path.Combine(_settingsDirectory, "settings.json"));
    }

    /// <summary>Deletes settings owned by this test fixture after viewer commands have completed.</summary>
    public void Dispose() => Directory.Delete(_settingsDirectory, true);

    /// <summary>Verifies: initial state identifies application and does not claim a file is loaded.</summary>
    [Fact]
    public void InitialStateIdentifiesApplicationAndDoesNotClaimAFileIsLoaded()
    {
        using MainViewModel viewModel = Create(() => null, (_, _) => throw new InvalidOperationException());

        Assert.Equal("Serilog Explorer", viewModel.Title);
        Assert.Equal("No log file loaded", viewModel.Status);
        Assert.Equal("No file selected", viewModel.CurrentFilePath);
        Assert.Empty(viewModel.Entries);
        Assert.Empty(viewModel.ErrorMessage);
        Assert.True(viewModel.OpenCommand.CanExecute(null));
        Assert.False(viewModel.RefreshCommand.CanExecute(null));
    }

    /// <summary>Verifies: open publishes snapshot warnings selection and notifications.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task OpenPublishesSnapshotWarningsSelectionAndNotifications()
    {
        LogSnapshot snapshot = Snapshot("first.log", "unrecognized\n" + Entry("first") + Entry("second"));
        using MainViewModel viewModel = Create(() => "first.log", (_, _) => Task.FromResult(snapshot));
        var changed = new List<string?>();
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await viewModel.OpenCommand.ExecuteAsync(null);

        Assert.Same(snapshot, viewModel.Snapshot);
        Assert.Equal("first.log", viewModel.CurrentFilePath);
        Assert.Equal(2, viewModel.Entries.Length);
        Assert.Equal(snapshot.Content.Entries[0], viewModel.SelectedEntry);
        Assert.Equal("unrecognized\n", viewModel.UnrecognizedText);
        Assert.Single(viewModel.Diagnostics);
        Assert.Contains("Warnings: 1", viewModel.WarningSummary);
        Assert.Equal("Entries: 2 / 2 | Warnings: 1", viewModel.Status);
        Assert.True(viewModel.HasEntries);
        Assert.True(viewModel.RefreshCommand.CanExecute(null));
        Assert.Contains(nameof(viewModel.Entries), changed);
        Assert.Contains(nameof(viewModel.SelectedEntry), changed);
        Assert.Contains(nameof(viewModel.Status), changed);

        viewModel.SelectedEntry = viewModel.Entries[1];
        Assert.Equal("Lines 4–5", viewModel.SelectedEntryLocation);
    }

    /// <summary>Verifies: refresh uses current path and replaces snapshot without opening picker.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task RefreshUsesCurrentPathAndReplacesSnapshotWithoutOpeningPicker()
    {
        int picks = 0;
        var loads = new List<string>();
        LogSnapshot original = Snapshot("first.log", Entry("original"));
        LogSnapshot refreshed = Snapshot("first.log", Entry("new") + Entry("another"));
        using MainViewModel viewModel = Create(() => { picks++; return "first.log"; }, (path, _) =>
        {
            loads.Add(path);
            return Task.FromResult(loads.Count == 1 ? original : refreshed);
        });

        await viewModel.OpenCommand.ExecuteAsync(null);
        await viewModel.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(1, picks);
        Assert.Equal(new[] { "first.log", "first.log" }, loads);
        Assert.Same(refreshed, viewModel.Snapshot);
        Assert.Equal(refreshed.Content.Entries[0], viewModel.SelectedEntry);
        Assert.Equal("Entries: 2 / 2 | Warnings: 0", viewModel.Status);
    }

    /// <summary>Verifies: failed open or refresh retains displayed state and retry recovers.</summary>
    /// <param name="openNewFile">Whether to exercise Open instead of Refresh.</param>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailedOpenOrRefreshRetainsDisplayedStateAndRetryRecovers(bool openNewFile)
    {
        LogSnapshot first = Snapshot("first.log", "prefix\n" + Entry("first") + Entry("second"));
        LogSnapshot recovered = Snapshot(openNewFile ? "second.log" : "first.log", Entry("recovered"));
        int attempts = 0;
        int picks = 0;
        using MainViewModel viewModel = Create(() => picks++ == 0 ? "first.log" : "second.log", (_, _) =>
        {
            attempts++;
            if (attempts == 2)
            {
                throw new IOException("File is unavailable");
            }

            return Task.FromResult(attempts == 1 ? first : recovered);
        });
        await viewModel.OpenCommand.ExecuteAsync(null);
        viewModel.SelectedEntry = viewModel.Entries[1];
        LogEntry selected = viewModel.SelectedEntry;
        CommunityToolkit.Mvvm.Input.IAsyncRelayCommand command = openNewFile ? viewModel.OpenCommand : viewModel.RefreshCommand;

        await command.ExecuteAsync(null);

        Assert.Same(first, viewModel.Snapshot);
        Assert.Same(selected, viewModel.SelectedEntry);
        Assert.Equal("first.log", viewModel.CurrentFilePath);
        Assert.Equal(first.Content.Diagnostics, viewModel.Diagnostics);
        Assert.Equal(first.Content.UnrecognizedText, viewModel.UnrecognizedText);
        Assert.Contains(openNewFile ? "second.log" : "first.log", viewModel.ErrorMessage);
        Assert.Contains("File is unavailable", viewModel.ErrorMessage);
        Assert.False(viewModel.IsBusy);
        Assert.True(viewModel.OpenCommand.CanExecute(null));
        Assert.True(viewModel.RefreshCommand.CanExecute(null));

        await command.ExecuteAsync(null);

        Assert.Same(recovered, viewModel.Snapshot);
        Assert.Empty(viewModel.ErrorMessage);
        Assert.Empty(viewModel.WarningSummary);
        Assert.Equal(recovered.Content.Entries[0], viewModel.SelectedEntry);
        Assert.Equal("Entries: 1 / 1 | Warnings: 0", viewModel.Status);
    }

    /// <summary>Verifies: picker cancellation leaves snapshot selection and existing error unchanged.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task PickerCancellationLeavesSnapshotSelectionAndExistingErrorUnchanged()
    {
        bool cancel = true;
        bool fail = false;
        LogSnapshot snapshot = Snapshot("first.log", Entry("first"));
        int calls = 0;
        using MainViewModel viewModel = Create(() => cancel ? null : "first.log", (_, _) =>
        {
            calls++;
            return fail ? throw new IOException("Failure") : Task.FromResult(snapshot);
        });
        await viewModel.OpenCommand.ExecuteAsync(null);
        Assert.Null(viewModel.Snapshot);
        Assert.Equal(0, calls);
        Assert.False(viewModel.IsBusy);

        cancel = false;
        await viewModel.OpenCommand.ExecuteAsync(null);
        fail = true;
        await viewModel.RefreshCommand.ExecuteAsync(null);
        string error = viewModel.ErrorMessage;
        LogEntry? selected = viewModel.SelectedEntry;
        cancel = true;

        await viewModel.OpenCommand.ExecuteAsync(null);

        Assert.Equal(2, calls);
        Assert.Same(snapshot, viewModel.Snapshot);
        Assert.Same(selected, viewModel.SelectedEntry);
        Assert.Equal(error, viewModel.ErrorMessage);
        Assert.False(viewModel.IsBusy);
    }

    /// <summary>Verifies: shared busy guard prevents overlapping commands and stale results.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task SharedBusyGuardPreventsOverlappingCommandsAndStaleResults()
    {
        var pending = new TaskCompletionSource<LogSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        int loads = 0;
        int picks = 0;
        using MainViewModel viewModel = Create(() => { picks++; return "first.log"; }, (_, _) =>
        {
            loads++;
            return pending.Task;
        });
        Task initial = viewModel.OpenCommand.ExecuteAsync(null);
        Assert.True(viewModel.IsBusy);
        Assert.False(viewModel.OpenCommand.CanExecute(null));
        Assert.False(viewModel.RefreshCommand.CanExecute(null));
        await viewModel.OpenCommand.ExecuteAsync(null);
        await viewModel.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(1, loads);
        Assert.Equal(1, picks);

        LogSnapshot snapshot = Snapshot("first.log", Entry("first"));
        pending.SetResult(snapshot);
        await initial;

        Assert.False(viewModel.IsBusy);
        Assert.Same(snapshot, viewModel.Snapshot);
        Assert.True(viewModel.OpenCommand.CanExecute(null));
        Assert.True(viewModel.RefreshCommand.CanExecute(null));
    }

    /// <summary>Verifies: empty and unrecognized snapshots have useful states.</summary>
    /// <param name="text">The input log content for this scenario.</param>
    /// <param name="description">The expected explanation of the resulting viewer state.</param>
    /// <param name="warnings">The expected number of diagnostics.</param>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Theory]
    [InlineData("", "This file is empty.", 0)]
    [InlineData("not a supported entry", "No supported entries found", 1)]
    public async Task EmptyAndUnrecognizedSnapshotsHaveUsefulStates(string text, string description, int warnings)
    {
        using MainViewModel viewModel = Create(() => "empty.log", (_, _) => Task.FromResult(Snapshot("empty.log", text)));

        await viewModel.OpenCommand.ExecuteAsync(null);

        Assert.False(viewModel.HasEntries);
        Assert.Null(viewModel.SelectedEntry);
        Assert.Empty(viewModel.Entries);
        Assert.Contains(description, viewModel.Description);
        Assert.Equal(warnings, viewModel.Diagnostics.Length);
        Assert.Empty(viewModel.ErrorMessage);
        Assert.True(viewModel.RefreshCommand.CanExecute(null));
    }

    /// <summary>Verifies: picker failure is reported and commands recover.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task PickerFailureIsReportedAndCommandsRecover()
    {
        using MainViewModel viewModel = Create(() => throw new InvalidOperationException("Dialog failed"), (_, _) => throw new InvalidOperationException());

        await viewModel.OpenCommand.ExecuteAsync(null);

        Assert.Contains("Could not select a log file", viewModel.ErrorMessage);
        Assert.Contains("Dialog failed", viewModel.ErrorMessage);
        Assert.False(viewModel.IsBusy);
        Assert.Null(viewModel.Snapshot);
        Assert.True(viewModel.OpenCommand.CanExecute(null));
        Assert.False(viewModel.RefreshCommand.CanExecute(null));
    }

    /// <summary>Verifies: closing cancels pending load and does not publish late results.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task ClosingCancelsPendingLoadAndDoesNotPublishLateResults()
    {
        var pending = new TaskCompletionSource<LogSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken token = default;
        MainViewModel viewModel = Create(() => "first.log", (_, cancellationToken) =>
        {
            token = cancellationToken;
            return pending.Task;
        });
        Task operation = viewModel.OpenCommand.ExecuteAsync(null);

        viewModel.Dispose();
        viewModel.Dispose();
        Assert.True(token.IsCancellationRequested);
        pending.SetResult(Snapshot("first.log", Entry("late result")));
        await operation;

        Assert.Null(viewModel.Snapshot);
        Assert.Empty(viewModel.ErrorMessage);
        Assert.False(viewModel.IsBusy);
        Assert.False(viewModel.OpenCommand.CanExecute(null));
        Assert.False(viewModel.RefreshCommand.CanExecute(null));
    }

    /// <summary>Verifies: load cancellation keeps previous snapshot and commands recover.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task LoadCancellationKeepsPreviousSnapshotAndCommandsRecover()
    {
        int attempts = 0;
        LogSnapshot snapshot = Snapshot("first.log", Entry("first"));
        using MainViewModel viewModel = Create(() => "first.log", (_, _) => ++attempts == 1
            ? Task.FromResult(snapshot) : Task.FromCanceled<LogSnapshot>(new CancellationToken(true)));
        await viewModel.OpenCommand.ExecuteAsync(null);

        await viewModel.RefreshCommand.ExecuteAsync(null);

        Assert.Same(snapshot, viewModel.Snapshot);
        Assert.Contains("canceled", viewModel.ErrorMessage);
        Assert.False(viewModel.IsBusy);
        Assert.True(viewModel.RefreshCommand.CanExecute(null));
    }

    private MainViewModel Create(Func<string?> picker, Func<string, CancellationToken, Task<LogSnapshot>> loader)
        => new(_ => picker() is { } path ? new(path, CompiledLogTemplate.Compile(ViewerSettings.Defaults.Templates[1])) : null,
            (request, token) => loader(request.FilePath, token), _settingsStore, Mock.Of<ILogger>());

    /// <summary>Verifies: pending refresh keeps previous rows and selection and rejects new open.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task PendingRefreshKeepsPreviousRowsAndSelectionAndRejectsNewOpen()
    {
        LogSnapshot original = Snapshot("first.log", Entry("first") + Entry("second"));
        var pending = new TaskCompletionSource<LogSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        int picks = 0;
        using MainViewModel viewModel = Create(() => { picks++; return "first.log"; }, (_, _) => ++calls == 1
            ? Task.FromResult(original) : pending.Task);
        await viewModel.OpenCommand.ExecuteAsync(null);
        viewModel.SelectedEntry = original.Content.Entries[1];

        Task refresh = viewModel.RefreshCommand.ExecuteAsync(null);
        Assert.True(viewModel.IsBusy);
        Assert.Same(original, viewModel.Snapshot);
        Assert.Equal(original.Content.Entries[1], viewModel.SelectedEntry);
        await viewModel.OpenCommand.ExecuteAsync(null);
        await viewModel.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(1, picks);
        Assert.Equal(2, calls);

        LogSnapshot updated = Snapshot("first.log", Entry("updated"));
        pending.SetResult(updated);
        await refresh;
        Assert.Same(updated, viewModel.Snapshot);
        Assert.Equal(updated.Content.Entries[0], viewModel.SelectedEntry);
    }

    /// <summary>Verifies: initial load failure keeps empty state and allows new open.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task InitialLoadFailureKeepsEmptyStateAndAllowsNewOpen()
    {
        bool fail = true;
        using MainViewModel viewModel = Create(() => "first.log", (_, _) => fail
            ? throw new IOException("Initial read failed") : Task.FromResult(Snapshot("first.log", Entry("retry"))));

        await viewModel.OpenCommand.ExecuteAsync(null);

        Assert.Null(viewModel.Snapshot);
        Assert.Null(viewModel.SelectedEntry);
        Assert.Equal("No log file loaded", viewModel.Status);
        Assert.Contains("Initial read failed", viewModel.ErrorMessage);
        Assert.True(viewModel.OpenCommand.CanExecute(null));
        Assert.False(viewModel.RefreshCommand.CanExecute(null));

        fail = false;
        await viewModel.OpenCommand.ExecuteAsync(null);
        Assert.NotNull(viewModel.Snapshot);
        Assert.Empty(viewModel.ErrorMessage);
    }

    private static string Entry(string message) => $"[2026/12/02 01:02:03 Information] : Example.Source : {message} \n\n";

    private static LogSnapshot Snapshot(string path, string text)
        => new(path, Encoding.UTF8.GetByteCount(text), Encoding.UTF8.GetByteCount(text), new LogParser().Parse(text));
}
