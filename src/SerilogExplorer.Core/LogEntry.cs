using Serilog.Events;

namespace SerilogExplorer.Core;

/// <summary>A file-ordered entry. Message includes all continuation text, without guessing exception boundaries.</summary>
public sealed record LogEntry(
    DateTime Timestamp,
    LogEventLevel Level,
    string SourceContext,
    string Message,
    string RawText,
    int StartLine,
    int EndLine);
