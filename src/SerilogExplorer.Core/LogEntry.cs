using System.Collections.Immutable;
using System.Globalization;
using Serilog.Events;

namespace SerilogExplorer.Core;

/// <summary>A file-ordered entry. Message includes all continuation text, without guessing exception boundaries.</summary>
/// <param name="Timestamp">The timestamp as written, without timezone conversion.</param>
/// <param name="Level">The parsed Serilog severity.</param>
/// <param name="SourceContext">The rendered source context, which may be empty.</param>
/// <param name="Message">The message and all continuation text, without inferred exception boundaries.</param>
/// <param name="RawText">The complete original entry text, including its line endings.</param>
/// <param name="StartLine">The one-based first source line.</param>
/// <param name="EndLine">The one-based inclusive last source line.</param>
public sealed record LogEntry(
    DateTime Timestamp,
    LogEventLevel Level,
    string SourceContext,
    string Message,
    string RawText,
    int StartLine,
    int EndLine)
{
    /// <summary>Gets the exact timestamp representation rendered in the source header.</summary>
    public string TimestampText { get; init; } = Timestamp.ToString(LogFilter.TimestampFormat, CultureInfo.InvariantCulture);

    /// <summary>Gets the explicitly rendered UTC offset, or null when the layout has no offset.</summary>
    public TimeSpan? TimestampOffset { get; init; }

    /// <summary>Gets optional core header values as rendered text, without reconstructing property types.</summary>
    public ImmutableDictionary<string, string> RenderedFields { get; init; } = ImmutableDictionary<string, string>.Empty;
}
