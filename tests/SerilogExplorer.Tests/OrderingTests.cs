using System.IO;
using Moq;
using Serilog;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Tests typed stable column ordering, selection, refresh, and independent tab state.</summary>
public sealed class OrderingTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SerilogExplorer-order-" + Guid.NewGuid().ToString("N"));
    private readonly ViewerSettingsStore _store;
    private readonly LogOpenRequest _request;
    private readonly LogSnapshot _snapshot;

    /// <summary>Creates deliberately unsorted entries with equal timestamps and case-insensitive message ties.</summary>
    public OrderingTests()
    {
        Directory.CreateDirectory(_directory);
        _store = new(Path.Combine(_directory, "settings.json"));
        _request = new(Path.Combine(_directory, "order.log"), CompiledLogTemplate.Compile(ViewerSettings.Defaults.Templates[1]));
        string text = "[2026/12/02 12:00:02 Error] : Source : zeta\n"
            + "[2026/12/02 12:00:00 Fatal] : Source : Alpha\n"
            + "[2026/12/02 12:00:01 Verbose] : Source : alpha\n"
            + "[2026/12/02 12:00:00 Debug] : Source : beta\n";
        _snapshot = new(_request.FilePath, text.Length, text.Length, new LogParser().Parse(text));
    }

    /// <summary>Each header cycles typed ascending/descending/source order, preserving stable ties and selection.</summary>
    /// <param name="column">The selected typed key.</param>
    /// <param name="ascending">Source indices expected in ascending order.</param>
    /// <param name="descending">Source indices expected in descending order.</param>
    [Theory]
    [InlineData(LogSortColumn.Timestamp, new[] { 1, 3, 2, 0 }, new[] { 0, 2, 1, 3 })]
    [InlineData(LogSortColumn.Level, new[] { 2, 3, 0, 1 }, new[] { 1, 0, 3, 2 })]
    [InlineData(LogSortColumn.Message, new[] { 1, 2, 3, 0 }, new[] { 0, 3, 1, 2 })]
    public async Task SortCycleUsesTypedStableKeys(LogSortColumn column, int[] ascending, int[] descending)
    {
        using LogViewModel model = await Open();
        model.SelectedEntry = model.Entries[2];
        LogEntry selected = model.SelectedEntry;
        model.CycleSort(column);
        Assert.Equal(ascending.Select(index => model.Entries[index]), model.VisibleEntries);
        Assert.Same(selected, model.SelectedEntry);
        model.CycleSort(column);
        Assert.Equal(descending.Select(index => model.Entries[index]), model.VisibleEntries);
        Assert.Same(selected, model.SelectedEntry);
        model.CycleSort(column);
        Assert.Equal<LogEntry>(model.Entries, model.VisibleEntries);
        Assert.Same(selected, model.SelectedEntry);
    }

    /// <summary>Filters and manual Refresh retain the selected ordering while another tab remains independent.</summary>
    [Fact]
    public async Task SortingSurvivesFiltersAndManualRefreshAndStaysPerTab()
    {
        using LogViewModel first = await Open();
        using LogViewModel second = await Open();
        first.CycleSort(LogSortColumn.Level);
        first.CycleSort(LogSortColumn.Level);
        first.SearchText = "alpha";
        Assert.Equal(new[] { first.Entries[1], first.Entries[2] }, first.VisibleEntries);
        await first.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(LogSortColumn.Level, first.SortColumn);
        Assert.True(first.SortDescending);
        Assert.Equal(2, first.VisibleEntries.Length);
        Assert.Equal(LogSortColumn.Source, second.SortColumn);
        Assert.Empty(second.SearchText);
        second.AutoRefreshEnabled = true;
        first.AutoRefreshEnabled = true;
        first.SearchText = "zeta";
        Assert.False(first.AutoRefreshEnabled);
        Assert.True(second.AutoRefreshEnabled);
        Assert.Equal(4, second.VisibleEntries.Length);
    }

    /// <summary>Invalid keys cannot change ordering or pause watching; empty and disposed views remain safe.</summary>
    [Fact]
    public async Task InvalidKeysAndDisposedViewsDoNotMutateState()
    {
        using LogViewModel model = await Open();
        model.AutoRefreshEnabled = true;
        Assert.Throws<ArgumentOutOfRangeException>(() => model.CycleSort((LogSortColumn)999));
        Assert.True(model.AutoRefreshEnabled);
        Assert.Equal(LogSortColumn.Source, model.SortColumn);
        model.Dispose();
        model.CycleSort(LogSortColumn.Level);
        Assert.Equal(LogSortColumn.Source, model.SortColumn);
        using var empty = new LogViewModel((_, _) => Task.FromResult(_snapshot), _store, Mock.Of<ILogger>());
        empty.CycleSort(LogSortColumn.Timestamp);
        Assert.Empty(empty.VisibleEntries);
    }

    private async Task<LogViewModel> Open()
    {
        var model = new LogViewModel((_, _) => Task.FromResult(_snapshot), _store, Mock.Of<ILogger>());
        await model.LoadAsync(_request);
        return model;
    }

    /// <summary>Removes only this fixture's temporary settings.</summary>
    public void Dispose() => Directory.Delete(_directory, true);
}
