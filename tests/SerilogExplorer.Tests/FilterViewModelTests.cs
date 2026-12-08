using System.IO;
using Moq;
using Serilog;
using Serilog.Events;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Tests observable filtering, selection, and failure preservation.</summary>
public sealed class FilterViewModelTests : IDisposable
{
    private readonly string _settingsDirectory = Path.Combine(Path.GetTempPath(), "SerilogExplorer-viewer-" + Guid.NewGuid().ToString("N"));
    private readonly ViewerSettingsStore _settingsStore;

    /// <summary>Creates isolated real settings for refresh resolution and post-read history transactions.</summary>
    public FilterViewModelTests()
    {
        Directory.CreateDirectory(_settingsDirectory);
        _settingsStore = new(Path.Combine(_settingsDirectory, "settings.json"));
    }

    /// <summary>Deletes settings owned by this test fixture after viewer commands have completed.</summary>
    public void Dispose() => Directory.Delete(_settingsDirectory, true);

    /// <summary>Verifies: filtering updates counts and notifications without changing snapshot.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task FilteringUpdatesCountsAndNotificationsWithoutChangingSnapshot()
    {
        LogSnapshot snapshot = FilterTestData.Snapshot();
        using MainViewModel model = Create((_, _) => Task.FromResult(snapshot));
        await model.OpenCommand.ExecuteAsync(null);
        var changes = new List<string?>();
        model.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        model.SearchText = "needle";

        Assert.Same(snapshot, model.Snapshot);
        Assert.Equal(6, model.TotalEntryCount);
        Assert.Equal(1, model.MatchingEntryCount);
        Assert.Equal("Entries: 1 / 6 | Warnings: 0", model.Status);
        Assert.Same(snapshot.Content.Entries[0], Assert.Single(model.VisibleEntries));
        Assert.Equal(model.VisibleEntries[0], model.SelectedEntry);
        Assert.Contains(nameof(model.VisibleEntries), changes);
        Assert.Contains(nameof(model.Status), changes);
        Assert.Contains(nameof(model.MatchingEntryCount), changes);
    }

    /// <summary>Verifies: selection is preserved while visible and cleared when nothing matches.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task SelectionIsPreservedWhileVisibleAndClearedWhenNothingMatches()
    {
        using MainViewModel model = Create((_, _) => Task.FromResult(FilterTestData.Snapshot()));
        await model.OpenCommand.ExecuteAsync(null);
        model.SelectedEntry = model.Entries[2];
        LogEntry selected = model.SelectedEntry;

        model.SearchText = "service.api";
        Assert.Same(selected, model.SelectedEntry);
        Assert.Equal(2, model.MatchingEntryCount);
        model.SearchText = "beta";
        Assert.Equal(LogEventLevel.Warning, model.SelectedEntry?.Level);
        model.SearchText = "no match";
        Assert.Null(model.SelectedEntry);
        Assert.False(model.HasEntries);
        Assert.Equal("No entries match the current filters.", model.Description);
        Assert.Equal(6, model.TotalEntryCount);
        Assert.Equal(0, model.MatchingEntryCount);
        Assert.Empty(model.FilterError);
    }

    /// <summary>Verifies: levels bounds and search combine and clear restores all controls and rows.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task LevelsBoundsAndSearchCombineAndClearRestoresAllControlsAndRows()
    {
        using MainViewModel model = Create((_, _) => Task.FromResult(FilterTestData.Snapshot()));
        await model.OpenCommand.ExecuteAsync(null);
        foreach (LogLevelSelection level in model.Levels)
        {
            level.IsSelected = level.Level is LogEventLevel.Information or LogEventLevel.Error;
        }

        model.StartText = "2026/12/02 10:00:02";
        model.EndText = "2026/12/02 10:00:03";
        model.SearchText = "alpha";
        Assert.Equal(LogEventLevel.Information, Assert.Single(model.VisibleEntries).Level);
        model.EndText = "invalid";
        Assert.NotEmpty(model.FilterError);

        model.ClearFiltersCommand.Execute(null);

        Assert.All(model.Levels, level => Assert.True(level.IsSelected));
        Assert.Empty(model.StartText);
        Assert.Empty(model.EndText);
        Assert.Empty(model.SearchText);
        Assert.Empty(model.FilterError);
        Assert.Equal<LogEntry>(model.Entries, model.VisibleEntries);
        Assert.Equal(6, model.MatchingEntryCount);
    }

    /// <summary>Verifies: deselecting all levels is a valid zero match filter.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task DeselectingAllLevelsIsAValidZeroMatchFilter()
    {
        using MainViewModel model = Create((_, _) => Task.FromResult(FilterTestData.Snapshot()));
        await model.OpenCommand.ExecuteAsync(null);
        foreach (LogLevelSelection level in model.Levels)
        {
            level.IsSelected = false;
        }

        Assert.Empty(model.VisibleEntries);
        Assert.Null(model.SelectedEntry);
        Assert.Empty(model.FilterError);
        model.ClearFiltersCommand.Execute(null);
        Assert.Equal(6, model.MatchingEntryCount);
    }

    /// <summary>Verifies: invalid input retains last valid results and correction applies current controls.</summary>
    /// <param name="reversedRange">Whether to exercise reversed bounds instead of an invalid timestamp.</param>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InvalidInputRetainsLastValidResultsAndCorrectionAppliesCurrentControls(bool reversedRange)
    {
        using MainViewModel model = Create((_, _) => Task.FromResult(FilterTestData.Snapshot()));
        await model.OpenCommand.ExecuteAsync(null);
        model.SearchText = "service.api";
        model.EndText = "2026/12/02 10:00:03";
        System.Collections.Immutable.ImmutableArray<LogEntry> previous = model.VisibleEntries;

        model.StartText = reversedRange ? "2026/12/02 10:00:04" : "2026/02/30 00:00:00";
        model.SearchText = "beta";

        Assert.NotEmpty(model.FilterError);
        Assert.Contains("last valid", model.FilterError);
        Assert.Equal<LogEntry>(previous, model.VisibleEntries);
        Assert.Equal(6, model.TotalEntryCount);
        model.StartText = "";
        Assert.Empty(model.FilterError);
        Assert.Equal(LogEventLevel.Warning, Assert.Single(model.VisibleEntries).Level);
    }

    /// <summary>Verifies: filters set before open and changes during loading apply to the new snapshot.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task FiltersSetBeforeOpenAndChangesDuringLoadingApplyToTheNewSnapshot()
    {
        var pending = new TaskCompletionSource<LogSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        using MainViewModel model = Create((_, _) => pending.Task);
        model.SearchText = "needle";
        Task operation = model.OpenCommand.ExecuteAsync(null);
        Assert.True(model.IsBusy);
        model.SearchText = "beta";

        pending.SetResult(FilterTestData.Snapshot());
        await operation;

        Assert.Equal(LogEventLevel.Warning, Assert.Single(model.VisibleEntries).Level);
        Assert.Equal("beta", model.SearchText);
        Assert.Equal(6, model.TotalEntryCount);
    }

    /// <summary>Verifies: refresh with invalid date uses last valid filter against new data.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task RefreshWithInvalidDateUsesLastValidFilterAgainstNewData()
    {
        LogSnapshot original = FilterTestData.Snapshot();
        LogSnapshot updated = FilterTestData.Snapshot(text: FilterTestData.Text
            + "[2026/12/02 10:00:02 Error] : New.Source : new entry\n");
        int loads = 0;
        using MainViewModel model = Create((_, _) => Task.FromResult(++loads == 1 ? original : updated));
        await model.OpenCommand.ExecuteAsync(null);
        model.StartText = "2026/12/02 10:00:02";
        model.EndText = "2026/12/02 10:00:03";
        Assert.Equal(3, model.MatchingEntryCount);
        model.StartText = "2026/12/02 10:00:04";

        await model.RefreshCommand.ExecuteAsync(null);

        Assert.NotEmpty(model.FilterError);
        Assert.Same(updated, model.Snapshot);
        Assert.Equal(7, model.TotalEntryCount);
        Assert.Equal(4, model.MatchingEntryCount);
        Assert.All(model.VisibleEntries, entry => Assert.Contains(updated.Content.Entries, candidate => ReferenceEquals(entry, candidate)));
    }

    /// <summary>Verifies: open or refresh keeps filters and failed reads keep the filtered view.</summary>
    /// <param name="openNew">Whether to exercise Open instead of Refresh.</param>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OpenOrRefreshKeepsFiltersAndFailedReadsKeepTheFilteredView(bool openNew)
    {
        int loads = 0;
        using MainViewModel model = Create((path, _) => ++loads == 2 ? throw new IOException("Read failed")
            : Task.FromResult(FilterTestData.Snapshot(path)));
        await model.OpenCommand.ExecuteAsync(null);
        model.SearchText = "beta";
        LogEntry? selected = model.SelectedEntry;
        System.Collections.Immutable.ImmutableArray<LogEntry> previous = model.VisibleEntries;
        CommunityToolkit.Mvvm.Input.IAsyncRelayCommand command = openNew ? model.OpenCommand : model.RefreshCommand;

        await command.ExecuteAsync(null);

        Assert.Equal<LogEntry>(previous, model.VisibleEntries);
        Assert.Same(selected, model.SelectedEntry);
        Assert.Contains("Read failed", model.ErrorMessage);
        Assert.Equal("beta", model.SearchText);
        await command.ExecuteAsync(null);
        Assert.Empty(model.ErrorMessage);
        Assert.Equal("beta", model.SearchText);
        Assert.Equal(LogEventLevel.Warning, Assert.Single(model.VisibleEntries).Level);
    }

    /// <summary>Verifies: warnings and unrecognized content remain available when no entries match.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task WarningsAndUnrecognizedContentRemainAvailableWhenNoEntriesMatch()
    {
        LogSnapshot snapshot = FilterTestData.Snapshot(text: "unrecognized prefix\n" + FilterTestData.Text);
        using MainViewModel model = Create((_, _) => Task.FromResult(snapshot));
        await model.OpenCommand.ExecuteAsync(null);

        model.SearchText = "no matching entry";

        Assert.Empty(model.VisibleEntries);
        Assert.Equal(snapshot.Content.Diagnostics, model.Diagnostics);
        Assert.Single(model.Diagnostics);
        Assert.Equal("unrecognized prefix\n", model.UnrecognizedText);
        Assert.Contains("Warnings: 1", model.Status);
        Assert.Equal(snapshot.Content.OriginalText, model.Snapshot!.Content.OriginalText);
    }

    private MainViewModel Create(Func<string, CancellationToken, Task<LogSnapshot>> loader)
        => new(_ => new("filter.log", CompiledLogTemplate.Compile(ViewerSettings.Defaults.Templates[1])),
            (request, token) => loader(request.FilePath, token), _settingsStore, Mock.Of<ILogger>());

    /// <summary>Verifies: null filter inputs normalize to empty and restore unrestricted results.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task NullFilterInputsNormalizeToEmptyAndRestoreUnrestrictedResults()
    {
        using MainViewModel model = Create((_, _) => Task.FromResult(FilterTestData.Snapshot()));
        await model.OpenCommand.ExecuteAsync(null);
        model.SearchText = "needle";
        Assert.Equal(1, model.MatchingEntryCount);

        model.SearchText = null!;
        Assert.Equal("", model.SearchText);
        Assert.Equal(6, model.MatchingEntryCount);
        model.StartText = "2026/12/02 10:00:03";
        Assert.Equal(2, model.MatchingEntryCount);
        model.StartText = null!;
        Assert.Equal("", model.StartText);
        Assert.Equal(6, model.MatchingEntryCount);
        model.EndText = "2026/12/02 10:00:01";
        Assert.Equal(2, model.MatchingEntryCount);
        model.EndText = null!;
        Assert.Equal("", model.EndText);
        Assert.Equal(6, model.MatchingEntryCount);
        Assert.Empty(model.FilterError);
    }
}
