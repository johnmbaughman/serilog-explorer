using Moq;
using Serilog;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Proves that browsing edits pause watching and resume clears every filter including severity.</summary>
public sealed partial class AutoRefreshTests
{
    /// <summary>Every filter control, including invalid text and Clear, pauses active watching.</summary>
    /// <param name="control">The browsing control to edit.</param>
    [Theory]
    [InlineData("search")]
    [InlineData("start")]
    [InlineData("end")]
    [InlineData("level")]
    [InlineData("clear")]
    [InlineData("sort")]
    public async Task BrowsingEditsPauseAndResumeResetsAllFiltersAndOrder(string control)
    {
        using LogViewModel model = await Open();
        switch (control)
        {
            case "search": model.SearchText = "second"; break;
            case "start": model.StartText = "invalid"; break;
            case "end": model.EndText = "invalid"; break;
            case "level": model.Levels[2].IsSelected = false; break;
            case "clear": model.ClearFiltersCommand.Execute(null); break;
            case "sort": model.CycleSort(LogSortColumn.Message); break;
        }
        Assert.False(model.AutoRefreshEnabled);
        Assert.Contains("paused", model.WatchingPauseReason);
        model.SearchText = "missing";
        model.StartText = "2026/12/02 01:02:03";
        model.EndText = "invalid";
        foreach (LogLevelSelection level in model.Levels) { level.IsSelected = false; }
        model.CycleSort(LogSortColumn.Level);
        Assert.NotEmpty(model.FilterError);
        model.AutoRefreshEnabled = true;
        Assert.Empty(model.SearchText);
        Assert.Empty(model.StartText);
        Assert.Empty(model.EndText);
        Assert.Empty(model.FilterError);
        Assert.Empty(model.WatchingPauseReason);
        Assert.All(model.Levels, level => Assert.True(level.IsSelected));
        Assert.Equal(LogSortColumn.Source, model.SortColumn);
        Assert.False(model.SortDescending);
        Assert.Equal<LogEntry>(model.Entries, model.VisibleEntries);
        System.IO.File.AppendAllText(_path, Entry("arrived after resume"));
        await model.CheckForUpdatesAsync();
        Assert.Equal(3, model.VisibleEntries.Length);
    }

    /// <summary>A filter edit cancels an automatic read and suppresses its result even after immediate resume.</summary>
    [Fact]
    public async Task FilterPauseSuppressesAnInFlightAutomaticRead()
    {
        var pending = new TaskCompletionSource<LogSnapshot>();
        var started = new TaskCompletionSource();
        int calls = 0;
        CancellationToken token = default;
        using var model = new LogViewModel((request, cancellation) =>
        {
            if (++calls == 1) { return _loader.LoadAsync(request, cancellation); }
            token = cancellation;
            started.SetResult();
            return pending.Task;
        }, _store, Mock.Of<ILogger>());
        await model.LoadAsync(Request());
        model.AutoRefreshEnabled = true;
        LogSnapshot original = model.Snapshot!;
        System.IO.File.AppendAllText(_path, Entry("late"));
        Task read = model.CheckForUpdatesAsync();
        await started.Task;
        model.Levels[2].IsSelected = false;
        Assert.False(model.AutoRefreshEnabled);
        Assert.True(token.IsCancellationRequested);
        model.AutoRefreshEnabled = true;
        Assert.All(model.Levels, level => Assert.True(level.IsSelected));
        pending.SetResult(await _loader.LoadAsync(Request()));
        await read;
        Assert.Same(original, model.Snapshot);
        Assert.Empty(model.AutoRefreshWarning);
    }
}
