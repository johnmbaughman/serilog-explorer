using System.Collections.Immutable;

namespace SerilogExplorer.Core;

/// <summary>Identifies a parsing or snapshot-read warning.</summary>
public enum LogDiagnosticKind
{
    /// <summary>Content before a recognizable entry was retained as unrecognized text.</summary>
    UnrecognizedContent,
    /// <summary>A header-like line could not be parsed and was retained in the source content.</summary>
    MalformedHeader,
    /// <summary>A file change was detected while taking the bounded snapshot.</summary>
    FileChangedDuringRead
}

/// <summary>Line numbers are one-based and inclusive; file-level warnings have no line range.</summary>
/// <param name="Kind">The warning category.</param>
/// <param name="Message">The human-readable explanation.</param>
/// <param name="StartLine">The one-based first affected line, or null for a file-level warning.</param>
/// <param name="EndLine">The one-based inclusive last affected line, or null for a file-level warning.</param>
public sealed record LogDiagnostic(LogDiagnosticKind Kind, string Message, int? StartLine = null, int? EndLine = null);

/// <summary>The immutable parsed view and preserved source content.</summary>
/// <param name="OriginalText">The complete decoded input, without changes to whitespace or line endings.</param>
/// <param name="UnrecognizedText">The source prefix before the first recognized entry, or all text if none were recognized.</param>
/// <param name="Entries">Recognized entries in their original file order.</param>
/// <param name="Diagnostics">Warnings produced while parsing or reading the snapshot.</param>
public sealed record LogParseResult(
    string OriginalText,
    string UnrecognizedText,
    ImmutableArray<LogEntry> Entries,
    ImmutableArray<LogDiagnostic> Diagnostics);
