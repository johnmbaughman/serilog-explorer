using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using Moq;
using Serilog;
using Serilog.Events;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Tests calendar drafts, minute-inclusive bounds, range guidance, and exact timestamp compatibility.</summary>
public sealed class TimestampPickerTests
{
    /// <summary>Blank and invalid bounds seed from the corresponding log edge without applying any bound.</summary>
    /// <param name="upper">Whether the picker edits the upper bound.</param>
    /// <param name="bound">Blank or invalid current input.</param>
    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "")]
    [InlineData(false, "invalid")]
    [InlineData(true, "invalid")]
    public void DraftSeedsFromRelevantLogEdge(bool upper, string bound)
    {
        var earliest = new DateTime(2025, 2, 3, 4, 5, 6);
        var latest = new DateTime(2026, 8, 9, 10, 11, 12);
        var draft = new TimestampPickerViewModel(bound, upper, earliest, latest);
        DateTime expected = upper ? latest : earliest;
        Assert.Equal(expected.Date, draft.SelectedDate);
        Assert.Equal(expected.Date, draft.InitialDisplayDate);
        Assert.Equal(expected.Hour, draft.Hour);
        Assert.Equal(expected.Minute, draft.Minute);
        Assert.Contains("2025/02/03 04:05", draft.RangeGuidance);
        Assert.Contains("2026/08/09 10:11", draft.RangeGuidance);
        Assert.Equal(Enumerable.Range(0, 24), draft.Hours);
        Assert.Equal(Enumerable.Range(0, 60), draft.Minutes);
    }

    /// <summary>A valid exact bound seeds wall-clock date/hour/minute without timezone conversion.</summary>
    [Fact]
    public void ExistingExactBoundSeedsMinuteDraftAndAllowsOutsideDates()
    {
        var draft = new TimestampPickerViewModel("2026-12-02 10:20:30.1234567 +05:30", true,
            new DateTime(2026, 1, 1), new DateTime(2026, 1, 2));
        Assert.Equal(new DateTime(2026, 12, 2), draft.SelectedDate);
        Assert.Equal(10, draft.Hour);
        Assert.Equal(20, draft.Minute);
        draft.SelectedDate = new DateTime(2024, 2, 29);
        Assert.True(draft.TryCreateBound(out string bound));
        Assert.Equal("2024/02/29 10:20", bound);
    }

    /// <summary>No-entry snapshots use a clearly described current-date draft without claiming a log range.</summary>
    [Fact]
    public void EmptyRangeHasExplicitFallbackGuidance()
    {
        DateTime before = DateTime.Today;
        var draft = new TimestampPickerViewModel("", false, null, null);
        Assert.InRange(draft.SelectedDate!.Value, before, DateTime.Today);
        Assert.Contains("No timestamped entries were recognized with the selected template", draft.RangeGuidance);
        Assert.Equal(0, draft.Hour);
        Assert.Equal(0, draft.Minute);
    }

    /// <summary>Incomplete or out-of-range draft components cannot produce a filter bound.</summary>
    /// <param name="hour">The draft hour.</param>
    /// <param name="minute">The draft minute.</param>
    /// <param name="hasDate">Whether a date is selected.</param>
    [Theory]
    [InlineData(-1, 0, true)]
    [InlineData(24, 0, true)]
    [InlineData(0, -1, true)]
    [InlineData(0, 60, true)]
    [InlineData(0, 0, false)]
    public void InvalidDraftCannotApply(int hour, int minute, bool hasDate)
    {
        var draft = new TimestampPickerViewModel("", false, null, null)
        {
            Hour = hour,
            Minute = minute,
            SelectedDate = hasDate ? new DateTime(2026, 1, 1) : null
        };
        Assert.False(draft.CanApply);
        Assert.False(draft.TryCreateBound(out string bound));
        Assert.Empty(bound);
    }

    /// <summary>Minute bounds include fractional entries through the minute's final tick and exclude adjacent minutes.</summary>
    /// <param name="separator">The invariant date separator.</param>
    [Theory]
    [InlineData("/")]
    [InlineData("-")]
    public void MinuteBoundsIncludeTheCompleteSelectedMinute(string separator)
    {
        var start = new DateTime(2026, 12, 2, 10, 20, 0);
        ImmutableArray<LogEntry> entries = [Entry(start.AddTicks(-1)), Entry(start), Entry(start.AddTicks(1)),
            Entry(start.AddMinutes(1).AddTicks(-1)), Entry(start.AddMinutes(1))];
        string bound = $"2026{separator}12{separator}02 10:20";
        Assert.True(LogFilter.TryCreate(Enum.GetValues<LogEventLevel>(), bound, bound, "", out LogFilter? filter, out string error), error);
        Assert.Equal(new[] { entries[1], entries[2], entries[3] }, filter!.Apply(entries));
        Assert.True(LogFilter.TryCreate(Enum.GetValues<LogEventLevel>(), "2026/12/02 10:20:00", "2026/12/02 10:20:00",
            "", out filter, out error), error);
        Assert.Same(entries[1], Assert.Single(filter!.Apply(entries)));
    }

    /// <summary>The last representable minute includes DateTime.MaxValue without overflowing.</summary>
    [Fact]
    public void ExtremeMinuteBoundsDoNotOverflow()
    {
        Assert.True(LogFilter.TryParseBound("9999/12/31 23:59", true, out DateTime? upper));
        Assert.Equal(DateTime.MaxValue, upper);
        Assert.True(LogFilter.TryParseBound("0001/01/01 00:00", false, out DateTime? lower));
        Assert.Equal(DateTime.MinValue, lower);
    }

    /// <summary>Invalid minute inputs and reversed intervals retain the normal validation contract.</summary>
    /// <param name="start">The lower bound.</param>
    /// <param name="end">The upper bound.</param>
    [Theory]
    [InlineData("2026/02/30 10:20", "")]
    [InlineData("2026/12/02 24:00", "")]
    [InlineData("2026/12/02 10:60", "")]
    [InlineData("2026/12/02 10:20.1", "")]
    [InlineData("2026/12/02 10:21", "2026/12/02 10:20")]
    public void InvalidMinuteBoundsAreRejected(string start, string end)
    {
        Assert.False(LogFilter.TryCreate(Enum.GetValues<LogEventLevel>(), start, end, "", out LogFilter? filter, out string error));
        Assert.Null(filter);
        Assert.NotEmpty(error);
    }

    /// <summary>Picker output and minute parsing remain invariant under a different current culture.</summary>
    [Fact]
    public void MinuteFormattingAndParsingAreCultureIndependent()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new("fr-FR");
            var draft = new TimestampPickerViewModel("2026/12/02 10:20", false, null, null);
            Assert.True(draft.TryCreateBound(out string bound));
            Assert.Equal("2026/12/02 10:20", bound);
            Assert.True(LogFilter.TryParseBound(bound, false, out DateTime? value));
            Assert.Equal(new DateTime(2026, 12, 2, 10, 20, 0), value);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>Range guidance uses all entries, not source order or visible filters, and draft creation cannot pause watching.</summary>
    [Fact]
    public async Task RangeAndDraftAreIndependentOfFilteringAndWatching()
    {
        string directory = Path.Combine(Path.GetTempPath(), "SerilogExplorer-picker-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var snapshot = FilterTestData.Snapshot();
            var store = new ViewerSettingsStore(Path.Combine(directory, "settings.json"));
            using var model = new LogViewModel((_, _) => Task.FromResult(snapshot), store, Mock.Of<ILogger>());
            await model.LoadAsync(new(snapshot.FilePath, CompiledLogTemplate.Compile(snapshot.Template)));
            DateTime earliest = model.Entries.Min(entry => entry.Timestamp);
            DateTime latest = model.Entries.Max(entry => entry.Timestamp);
            model.SearchText = "no matches";
            model.CycleSort(LogSortColumn.Timestamp);
            Assert.Empty(model.VisibleEntries);
            Assert.Equal(earliest, model.EarliestLogTimestamp);
            Assert.Equal(latest, model.LatestLogTimestamp);
            model.AutoRefreshEnabled = true;
            var draft = new TimestampPickerViewModel(model.StartText, false, model.EarliestLogTimestamp, model.LatestLogTimestamp);
            draft.Hour = 0;
            Assert.True(model.AutoRefreshEnabled);
            Assert.Empty(model.StartText);
            Assert.True(draft.TryCreateBound(out string bound));
            model.StartText = bound;
            Assert.False(model.AutoRefreshEnabled);
            model.AutoRefreshEnabled = true;
            Assert.Empty(model.StartText);
            Assert.All(model.Levels, level => Assert.True(level.IsSelected));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    private static LogEntry Entry(DateTime timestamp) => new(timestamp, LogEventLevel.Information, "", "entry", "entry", 1, 1);
}
