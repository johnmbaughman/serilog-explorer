using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Serilog.Events;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

public sealed class LogFilterTests
{
    [Fact]
    public void DefaultFiltersKeepEveryEntryInFileOrderWithoutChangingIt()
    {
        LogSnapshot snapshot = FilterTestData.Snapshot();
        ImmutableArray<LogEntry> entries = snapshot.Content.Entries;

        ImmutableArray<LogEntry> filtered = Create().Apply(entries);

        Assert.Equal<LogEntry>(entries, filtered);
        Assert.Equal(snapshot.Content.OriginalText, string.Concat(filtered.Select(entry => entry.RawText)));
        Assert.True(filtered[0].Timestamp > filtered[1].Timestamp);
        for (int i = 0; i < entries.Length; i++)
        {
            Assert.Same(entries[i], filtered[i]);
        }
    }

    [Theory]
    [InlineData(LogEventLevel.Verbose)]
    [InlineData(LogEventLevel.Debug)]
    [InlineData(LogEventLevel.Information)]
    [InlineData(LogEventLevel.Warning)]
    [InlineData(LogEventLevel.Error)]
    [InlineData(LogEventLevel.Fatal)]
    public void LevelSelectionUsesExactLevels(LogEventLevel level)
    {
        ImmutableArray<LogEntry> filtered = Create(levels: [level]).Apply(FilterTestData.Snapshot().Content.Entries);
        Assert.Equal(level, Assert.Single(filtered).Level);
    }

    [Fact]
    public void MultipleLevelsAreAUnionAndEmptySelectionMatchesNothing()
    {
        ImmutableArray<LogEntry> entries = FilterTestData.Snapshot().Content.Entries;

        Assert.Equal(new[] { LogEventLevel.Error, LogEventLevel.Warning },
            Create(levels: [LogEventLevel.Error, LogEventLevel.Warning]).Apply(entries).Select(entry => entry.Level));
        Assert.Empty(Create(levels: []).Apply(entries));
    }

    [Theory]
    [InlineData("2026/12/02 10:00:02", "2026/12/02 10:00:03", 3)]
    [InlineData("2026/12/02 10:00:02", "2026/12/02 10:00:02", 2)]
    [InlineData("2026/12/02 10:00:02", "", 4)]
    [InlineData("", "2026/12/02 10:00:02", 4)]
    [InlineData("0001/01/01 00:00:00", "9999/12/31 23:59:59", 6)]
    [InlineData(" 2026/12/02 10:00:02 ", " 2026/12/02 10:00:02 ", 2)]
    public void TimeBoundsAreInclusiveOptionalAndDoNotReorderEntries(string start, string end, int count)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(end);
        ImmutableArray<LogEntry> entries = FilterTestData.Snapshot().Content.Entries;
        ImmutableArray<LogEntry> filtered = Create(start: start, end: end).Apply(entries);

        Assert.Equal(count, filtered.Length);
        Assert.Equal(filtered, entries.Where(filtered.Contains));
        if (start.Trim() == "2026/12/02 10:00:02" && end.Trim() == "2026/12/02 10:00:02")
        {
            Assert.All(filtered, entry => Assert.Equal(2, entry.Timestamp.Second));
        }
    }

    [Theory]
    [InlineData("service.api", 2)]
    [InlineData("NEEDLE", 1)]
    [InlineData("failure\nSystem", 1)]
    [InlineData("warning", 1)]
    [InlineData("10:00:04", 1)]
    [InlineData("[.*]", 2)]
    [InlineData("^alpha", 0)]
    [InlineData("  alpha", 0)]
    [InlineData("no such content", 0)]
    public void SearchIsALiteralCaseInsensitiveSubstringOfTheCompleteRawEntry(string search, int count)
    {
        ImmutableArray<LogEntry> filtered = Create(search: search).Apply(FilterTestData.Snapshot().Content.Entries);
        Assert.Equal(count, filtered.Length);
    }

    [Fact]
    public void ActiveFiltersCombineWithAnd()
    {
        ImmutableArray<LogEntry> filtered = Create(levels: [LogEventLevel.Error, LogEventLevel.Information],
            start: "2026/12/02 10:00:02", end: "2026/12/02 10:00:03", search: "alpha")
            .Apply(FilterTestData.Snapshot().Content.Entries);

        Assert.Equal(LogEventLevel.Information, Assert.Single(filtered).Level);
    }

    [Theory]
    [InlineData("not a date", "", "From")]
    [InlineData("2026/02/29 10:00:00", "", "From")]
    [InlineData("2026/12/02 25:00:00", "", "From")]
    [InlineData("2026-12-02 10:00:00", "", "From")]
    [InlineData("2026/12/02 10:00:00Z", "", "From")]
    [InlineData("2026/12/02 10:00:00.100", "", "From")]
    [InlineData("", "invalid", "To")]
    [InlineData("2026/12/02 10:00:03", "2026/12/02 10:00:02", "earlier than or equal")]
    public void InvalidBoundsCannotProduceAnApplicableFilter(string start, string end, string message)
    {
        Assert.False(LogFilter.TryCreate(Enum.GetValues<LogEventLevel>(), start, end, "", out var filter, out var error));
        Assert.Null(filter);
        Assert.Contains(message, error);
    }

    [Fact]
    public void DateParsingAndSearchAreCultureIndependent()
    {
        CultureInfo culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new("tr-TR");
            ImmutableArray<LogEntry> filtered = Create(start: "2026/12/02 10:00:03", search: "first")
                .Apply(FilterTestData.Snapshot().Content.Entries);
            Assert.Equal(LogEventLevel.Error, Assert.Single(filtered).Level);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void SelectedLevelsAreCapturedAndEmptySnapshotsAreValid()
    {
        var levels = new List<LogEventLevel> { LogEventLevel.Error };
        LogFilter filter = Create(levels: levels);
        levels.Clear();

        Assert.Equal(LogEventLevel.Error, Assert.Single(filter.Apply(FilterTestData.Snapshot().Content.Entries)).Level);
        Assert.Empty(filter.Apply(ImmutableArray<LogEntry>.Empty));
    }

    private static LogFilter Create(IEnumerable<LogEventLevel>? levels = null, string start = "", string end = "", string search = "")
    {
        Assert.True(LogFilter.TryCreate(levels ?? Enum.GetValues<LogEventLevel>(), start, end, search,
            out var filter, out var error), error);
        return Assert.IsType<LogFilter>(filter);
    }
}

internal static class FilterTestData
{
    public const string Text = "[2026/12/02 10:00:03 Error] : Service.API : FIRST failure\nSystem.InvalidOperationException: Needle\n   at Demo.Method()\n\n"
        + "[2026/12/02 10:00:01 Warning] : Worker.Beta : beta [.*]\n\n"
        + "[2026/12/02 10:00:02 Information] : Service.API : alpha message\n\n"
        + "[2026/12/02 10:00:00 Verbose] : Worker : trace\n\n"
        + "[2026/12/02 10:00:02 Debug] : Worker : literal [.*] marker\n\n"
        + "[2026/12/02 10:00:04 Fatal] : Worker : end\n\n";

    public static LogSnapshot Snapshot(string path = "filter.log", string text = Text)
        => new(path, Encoding.UTF8.GetByteCount(text), Encoding.UTF8.GetByteCount(text), new LogParser().Parse(text));
}
