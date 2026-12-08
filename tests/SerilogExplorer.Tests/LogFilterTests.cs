using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Serilog.Events;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Tests exact-level, timestamp, and literal-text filtering.</summary>
public sealed class LogFilterTests
{
    /// <summary>Verifies: default filters keep every entry in file order without changing it.</summary>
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

    /// <summary>Verifies: level selection uses exact levels.</summary>
    /// <param name="level">The exact Serilog severity selected by the filter.</param>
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

    /// <summary>Verifies: multiple levels are a union and empty selection matches nothing.</summary>
    [Fact]
    public void MultipleLevelsAreAUnionAndEmptySelectionMatchesNothing()
    {
        ImmutableArray<LogEntry> entries = FilterTestData.Snapshot().Content.Entries;

        Assert.Equal(new[] { LogEventLevel.Error, LogEventLevel.Warning },
            Create(levels: [LogEventLevel.Error, LogEventLevel.Warning]).Apply(entries).Select(entry => entry.Level));
        Assert.Empty(Create(levels: []).Apply(entries));
    }

    /// <summary>Verifies: time bounds are inclusive optional and do not reorder entries.</summary>
    /// <param name="start">The lower timestamp-bound input under test.</param>
    /// <param name="end">The upper timestamp-bound input under test.</param>
    /// <param name="count">The expected number of matching entries.</param>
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

    /// <summary>Verifies: search is a literal case insensitive substring of the complete raw entry.</summary>
    /// <param name="search">The literal search text to apply to complete raw entries.</param>
    /// <param name="count">The expected number of matching entries.</param>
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

    /// <summary>Verifies: active filters combine with and.</summary>
    [Fact]
    public void ActiveFiltersCombineWithAnd()
    {
        ImmutableArray<LogEntry> filtered = Create(levels: [LogEventLevel.Error, LogEventLevel.Information],
            start: "2026/12/02 10:00:02", end: "2026/12/02 10:00:03", search: "alpha")
            .Apply(FilterTestData.Snapshot().Content.Entries);

        Assert.Equal(LogEventLevel.Information, Assert.Single(filtered).Level);
    }

    /// <summary>Verifies: invalid bounds cannot produce an applicable filter.</summary>
    /// <param name="start">The lower timestamp-bound input under test.</param>
    /// <param name="end">The upper timestamp-bound input under test.</param>
    /// <param name="message">The expected validation-message fragment.</param>
    [Theory]
    [InlineData("not a date", "", "From")]
    [InlineData("2026/12/02 10:00:00.", "", "From")]
    [InlineData("2026/12/02 10:00:00.12345678", "", "From")]
    [InlineData("2026/12/02 10:00:00.123 +15:00", "", "From")]
    [InlineData("2026/02/29 10:00:00", "", "From")]
    [InlineData("2026/12/02 25:00:00", "", "From")]
    [InlineData("2026/12/02 10:00:00Z", "", "From")]
    [InlineData("", "invalid", "To")]
    [InlineData("2026/12/02 10:00:03", "2026/12/02 10:00:02", "earlier than or equal")]
    public void InvalidBoundsCannotProduceAnApplicableFilter(string start, string end, string message)
    {
        Assert.False(LogFilter.TryCreate(Enum.GetValues<LogEventLevel>(), start, end, "", out var filter, out var error));
        Assert.Null(filter);
        Assert.Contains(message, error);
    }

    /// <summary>Verifies: date parsing and search are culture independent.</summary>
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

    /// <summary>Verifies: selected levels are captured and empty snapshots are valid.</summary>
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

/// <summary>Provides a shared multi-level, out-of-time-order fixture for filter tests.</summary>
internal static class FilterTestData
{
    /// <summary>The representative raw fixture, including source context, multiline content, and literal search markers.</summary>
    public const string Text = "[2026/12/02 10:00:03 Error] : Service.API : FIRST failure\nSystem.InvalidOperationException: Needle\n   at Demo.Method()\n\n"
        + "[2026/12/02 10:00:01 Warning] : Worker.Beta : beta [.*]\n\n"
        + "[2026/12/02 10:00:02 Information] : Service.API : alpha message\n\n"
        + "[2026/12/02 10:00:00 Verbose] : Worker : trace\n\n"
        + "[2026/12/02 10:00:02 Debug] : Worker : literal [.*] marker\n\n"
        + "[2026/12/02 10:00:04 Fatal] : Worker : end\n\n";

    /// <summary>Creates a parsed snapshot for filter and view-model tests.</summary>
    /// <param name="path">The synthetic file identity to attach to the snapshot.</param>
    /// <param name="text">The decoded log content to parse and measure as UTF-8.</param>
    /// <returns>A snapshot containing the supplied text and its parsed entries.</returns>
    public static LogSnapshot Snapshot(string path = "filter.log", string text = Text)
        => new(path, Encoding.UTF8.GetByteCount(text), Encoding.UTF8.GetByteCount(text), new LogParser().Parse(text));
}
