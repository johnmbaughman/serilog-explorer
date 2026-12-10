using System.IO;
using Moq;
using Serilog;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Tests one tab's read guard, snapshot publication, cancellation, and failure preservation.</summary>
public sealed class LogViewModelTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SerilogExplorer-tab-" + Guid.NewGuid().ToString("N"));
    private readonly ViewerSettingsStore _store;

    /// <summary>Creates isolated settings for each tab read scenario.</summary>
    public LogViewModelTests()
    {
        Directory.CreateDirectory(_directory);
        _store = new(Path.Combine(_directory, "settings.json"));
    }

    /// <summary>Checks empty state and publication of entries, selection, diagnostics, and notifications.</summary>
    [Fact]
    public async Task ReadPublishesSnapshotAndNotifications()
    {
        LogSnapshot snapshot = Snapshot("prefix\n" + Entry("first") + Entry("second"));
        using LogViewModel model = Create((_, _) => Task.FromResult(snapshot));
        Assert.Equal("No log file loaded", model.Status);
        Assert.False(model.RefreshCommand.CanExecute(null));
        var changed = new List<string?>();
        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.True(await model.LoadAsync(Request()));
        Assert.Same(snapshot, model.Snapshot);
        Assert.Equal(2, model.Entries.Length);
        Assert.Same(model.Entries[0], model.SelectedEntry);
        Assert.Single(model.Diagnostics);
        Assert.Equal("prefix\n", model.UnrecognizedText);
        Assert.Equal("Entries: 2 / 2 | Warnings: 1", model.Status);
        Assert.Contains(nameof(model.Entries), changed);
        Assert.Contains(nameof(model.SelectedEntry), changed);
        Assert.Contains(nameof(model.Status), changed);
        Assert.True(model.RefreshCommand.CanExecute(null));
    }

    /// <summary>A failed or canceled refresh preserves filters, rows, selection, and identity; retry recovers.</summary>
    /// <param name="cancel">Whether the second read is canceled instead of failing.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedRefreshPreservesStateAndRetryRecovers(bool cancel)
    {
        int calls = 0;
        LogSnapshot original = Snapshot(Entry("first") + Entry("second"));
        LogSnapshot updated = Snapshot(Entry("second updated"));
        using LogViewModel model = Create((_, _) => ++calls == 1 ? Task.FromResult(original)
            : calls == 2 ? cancel ? Task.FromCanceled<LogSnapshot>(new CancellationToken(true))
                : throw new IOException("Unavailable") : Task.FromResult(updated));
        await model.LoadAsync(Request());
        model.SearchText = "second";
        LogEntry? selected = model.SelectedEntry;
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.Same(original, model.Snapshot);
        Assert.Same(selected, model.SelectedEntry);
        Assert.Single(model.VisibleEntries);
        Assert.NotEmpty(model.ErrorMessage);
        Assert.False(model.IsBusy);
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.Same(updated, model.Snapshot);
        Assert.Equal("second", model.SearchText);
        Assert.Empty(model.ErrorMessage);
    }

    /// <summary>Direct reads and Refresh share one per-tab guard while old rows remain visible.</summary>
    [Fact]
    public async Task PendingRefreshRejectsOverlapsAndPreservesRows()
    {
        int calls = 0;
        var pending = new TaskCompletionSource<LogSnapshot>();
        LogSnapshot original = Snapshot(Entry("first"));
        using LogViewModel model = Create((_, _) => ++calls == 1 ? Task.FromResult(original) : pending.Task);
        await model.LoadAsync(Request());
        Task refresh = model.RefreshCommand.ExecuteAsync(null);
        Assert.True(model.IsBusy);
        Assert.Same(original, model.Snapshot);
        Assert.False(await model.LoadAsync(Request()));
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(2, calls);
        pending.SetResult(Snapshot(Entry("updated")));
        await refresh;
        Assert.False(model.IsBusy);
        Assert.Contains("updated", model.SelectedEntry!.Message);
    }

    /// <summary>Disposal cancels a pending read and suppresses late results even if a loader ignores cancellation.</summary>
    [Fact]
    public async Task DisposalSuppressesLatePublication()
    {
        var pending = new TaskCompletionSource<LogSnapshot>();
        CancellationToken token = default;
        var model = Create((_, cancellation) => { token = cancellation; return pending.Task; });
        Task<bool> read = model.LoadAsync(Request());
        model.Dispose();
        model.Dispose();
        Assert.True(token.IsCancellationRequested);
        pending.SetResult(Snapshot(Entry("late")));
        Assert.False(await read);
        Assert.Null(model.Snapshot);
        Assert.Empty(model.ErrorMessage);
        Assert.False(await model.LoadAsync(Request()));
        Assert.False(model.RefreshCommand.CanExecute(null));
    }

    /// <summary>Initial read failure leaves an empty reusable viewer, and a subsequent explicit read succeeds.</summary>
    [Fact]
    public async Task InitialFailureCanRecover()
    {
        int calls = 0;
        using LogViewModel model = Create((_, _) => ++calls == 1 ? throw new IOException("Initial failure")
            : Task.FromResult(Snapshot(Entry("retry"))));
        Assert.False(await model.LoadAsync(Request()));
        Assert.Null(model.Snapshot);
        Assert.Contains("Initial failure", model.ErrorMessage);
        Assert.True(await model.LoadAsync(Request()));
        Assert.Empty(model.ErrorMessage);
        await Assert.ThrowsAsync<ArgumentNullException>(() => model.LoadAsync(null!));
    }

    /// <summary>Empty and unrecognized snapshots remain inspectable with useful status messages.</summary>
    /// <param name="text">The source content.</param>
    /// <param name="description">The expected explanatory text.</param>
    /// <param name="warnings">The expected diagnostic count.</param>
    [Theory]
    [InlineData("", "This file is empty.", 0)]
    [InlineData("unsupported", "No supported entries found", 1)]
    public async Task EmptyAndUnrecognizedSnapshotsRemainUseful(string text, string description, int warnings)
    {
        using LogViewModel model = Create((_, _) => Task.FromResult(Snapshot(text)));
        Assert.True(await model.LoadAsync(Request()));
        Assert.Empty(model.Entries);
        Assert.Null(model.SelectedEntry);
        Assert.Contains(description, model.Description);
        Assert.Equal(warnings, model.Diagnostics.Length);
    }

    private LogViewModel Create(Func<LogOpenRequest, CancellationToken, Task<LogSnapshot>> load)
        => new(load, _store, Mock.Of<ILogger>());

    private static LogOpenRequest Request() => new("first.log", CompiledLogTemplate.Compile(ViewerSettings.Defaults.Templates[1]));
    private static string Entry(string message) => $"[2026/12/02 01:02:03 Information] : Example.Source : {message} \n\n";
    private static LogSnapshot Snapshot(string text) => new("first.log", text.Length, text.Length, new LogParser().Parse(text));

    /// <summary>Deletes only the temporary settings owned by this fixture.</summary>
    public void Dispose() => Directory.Delete(_directory, true);
}
