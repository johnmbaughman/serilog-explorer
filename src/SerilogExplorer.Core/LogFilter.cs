using System.Collections.Immutable;
using System.Globalization;
using Serilog.Events;

namespace SerilogExplorer.Core;

/// <summary>A validated set of exact-level, inclusive-time, and literal-text predicates.</summary>
public sealed class LogFilter
{
    public const string TimestampFormat = "yyyy/MM/dd HH:mm:ss";
    private readonly ImmutableHashSet<LogEventLevel> levels;
    private readonly DateTime? start;
    private readonly DateTime? end;
    private readonly string searchText;

    private LogFilter(ImmutableHashSet<LogEventLevel> levels, DateTime? start, DateTime? end, string searchText)
    {
        this.levels = levels;
        this.start = start;
        this.end = end;
        this.searchText = searchText;
    }

    public static bool TryCreate(IEnumerable<LogEventLevel> levels, string startText, string endText,
        string searchText, out LogFilter? filter, out string error)
    {
        ArgumentNullException.ThrowIfNull(levels);
        ArgumentNullException.ThrowIfNull(searchText);
        filter = null;
        if (!TryParseBound(startText, out var start))
        {
            error = $"From must use {TimestampFormat}, or be blank.";
            return false;
        }

        if (!TryParseBound(endText, out var end))
        {
            error = $"To must use {TimestampFormat}, or be blank.";
            return false;
        }

        if (start.HasValue && end.HasValue && start.Value > end.Value)
        {
            error = "From must be earlier than or equal to To.";
            return false;
        }

        filter = new(levels.ToImmutableHashSet(), start, end, searchText);
        error = "";
        return true;
    }

    public ImmutableArray<LogEntry> Apply(ImmutableArray<LogEntry> entries)
        => entries.Where(entry => levels.Contains(entry.Level)
            && (!start.HasValue || entry.Timestamp >= start.Value)
            && (!end.HasValue || entry.Timestamp <= end.Value)
            && entry.RawText.Contains(searchText, StringComparison.OrdinalIgnoreCase)).ToImmutableArray();

    private static bool TryParseBound(string text, out DateTime? timestamp)
    {
        timestamp = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (!DateTime.TryParseExact(text.Trim(), TimestampFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var parsed))
        {
            return false;
        }

        timestamp = parsed;
        return true;
    }
}
