using System.Collections.Immutable;
using System.Globalization;
using Serilog.Events;

namespace SerilogExplorer.Core;

/// <summary>A validated set of exact-level, inclusive-time, and literal-text predicates.</summary>
public sealed class LogFilter
{
    /// <summary>The wall-clock timestamp format accepted by the current filter inputs.</summary>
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

    /// <summary>Applies this filter without changing entries or their file order.</summary>
    /// <param name="entries">The immutable source entries to filter.</param>
    /// <returns>The entries matching every active predicate.</returns>
    public ImmutableArray<LogEntry> Apply(ImmutableArray<LogEntry> entries)
        => entries.Where(entry => _levels.Contains(entry.Level)
            && (!_start.HasValue || entry.Timestamp >= _start.Value)
            && (!_end.HasValue || entry.Timestamp <= _end.Value)
            && entry.RawText.Contains(_searchText, StringComparison.OrdinalIgnoreCase)).ToImmutableArray();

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
