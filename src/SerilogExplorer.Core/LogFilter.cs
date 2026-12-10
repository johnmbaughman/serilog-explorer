using System.Collections.Immutable;
using System.Globalization;
using Serilog.Events;

namespace SerilogExplorer.Core;

/// <summary>A validated set of exact-level, inclusive-time, and literal-text predicates.</summary>
public sealed class LogFilter
{
    /// <summary>The original wall-clock timestamp format, also used when no rendered representation is supplied.</summary>
    public const string TimestampFormat = "yyyy/MM/dd HH:mm:ss";
    private readonly ImmutableHashSet<LogEventLevel> _levels;
    private readonly DateTime? _start;
    private readonly DateTime? _end;
    private readonly string _searchText;

    private LogFilter(ImmutableHashSet<LogEventLevel> levels, DateTime? start, DateTime? end, string searchText)
    {
        _levels = levels;
        _start = start;
        _end = end;
        _searchText = searchText;
    }

    /// <summary>Validates filter controls and captures their exact-level, inclusive-time, and literal-text predicates.</summary>
    /// <param name="levels">The severities to include; an empty sequence matches no entries.</param>
    /// <param name="startText">The inclusive lower bound, or blank for no lower bound.</param>
    /// <param name="endText">The inclusive upper bound, or blank for no upper bound.</param>
    /// <param name="searchText">A case-insensitive literal substring of the complete raw entry; whitespace is significant.</param>
    /// <param name="filter">The validated filter on success, or null on failure.</param>
    /// <param name="error">An explanation on failure, or an empty string on success.</param>
    /// <returns>True when the time bounds are valid and ordered.</returns>
    public static bool TryCreate(IEnumerable<LogEventLevel> levels, string startText, string endText,
        string searchText, out LogFilter? filter, out string error)
    {
        ArgumentNullException.ThrowIfNull(levels);
        ArgumentNullException.ThrowIfNull(searchText);
        filter = null;
        if (!TryParseBound(startText, false, out var start))
        {
            error = "From must use yyyy/MM/dd HH:mm or yyyy-MM-dd HH:mm, optionally with seconds, fraction and offset, or be blank.";
            return false;
        }

        if (!TryParseBound(endText, true, out var end))
        {
            error = "To must use yyyy/MM/dd HH:mm or yyyy-MM-dd HH:mm, optionally with seconds, fraction and offset, or be blank.";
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

    /// <summary>Applies this filter without changing entries or their file order.</summary>
    /// <param name="entries">The immutable source entries to filter.</param>
    /// <returns>The entries matching every active predicate.</returns>
    public ImmutableArray<LogEntry> Apply(ImmutableArray<LogEntry> entries)
        => entries.Where(entry => _levels.Contains(entry.Level)
            && (!_start.HasValue || entry.Timestamp >= _start.Value)
            && (!_end.HasValue || entry.Timestamp <= _end.Value)
            && entry.RawText.Contains(_searchText, StringComparison.OrdinalIgnoreCase)).ToImmutableArray();

    private static bool TryParseTimestamp(string text, out DateTime timestamp)
    {
        foreach (string date in new[] { "yyyy/MM/dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss" })
        {
            for (int precision = 0; precision <= 7; precision++)
            {
                string format = date + (precision == 0 ? "" : "." + new string('f', precision));
                if (DateTime.TryParseExact(text, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out timestamp))
                {
                    return true;
                }
                if (DateTimeOffset.TryParseExact(text, format + " zzz", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var withOffset))
                {
                    timestamp = withOffset.DateTime;
                    return true;
                }
            }
        }
        timestamp = default;
        return false;
    }

    /// <summary>Parses an optional bound; minute-only upper bounds include the entire selected minute.</summary>
    /// <param name="text">The invariant wall-clock bound, or blank.</param>
    /// <param name="isUpperBound">Whether a minute-only value includes the end of that minute.</param>
    /// <param name="timestamp">The inclusive parsed value, or null for an unrestricted bound.</param>
    /// <returns>Whether the supplied bound is valid.</returns>
    internal static bool TryParseBound(string text, bool isUpperBound, out DateTime? timestamp)
    {
        timestamp = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        string trimmed = text.Trim();
        if (DateTime.TryParseExact(trimmed, ["yyyy/MM/dd HH:mm", "yyyy-MM-dd HH:mm"],
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var minute))
        {
            timestamp = isUpperBound ? minute.AddTicks(TimeSpan.TicksPerMinute - 1) : minute;
            return true;
        }
        if (!TryParseTimestamp(trimmed, out var parsed))
        {
            return false;
        }

        timestamp = parsed;
        return true;
    }
}
