using System.Collections.Immutable;

namespace SerilogExplorer.Core;

public enum LogDiagnosticKind
{
    UnrecognizedContent,
    MalformedHeader,
    FileChangedDuringRead
}

/// <summary>Line numbers are one-based and inclusive; file-level warnings have no line range.</summary>
public sealed record LogDiagnostic(LogDiagnosticKind Kind, string Message, int? StartLine = null, int? EndLine = null);

public sealed record LogParseResult(
    string OriginalText,
    string UnrecognizedText,
    ImmutableArray<LogEntry> Entries,
    ImmutableArray<LogDiagnostic> Diagnostics);
