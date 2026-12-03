using System.Collections.Immutable;
using System.Globalization;
using Serilog.Events;

namespace SerilogExplorer.Core;

/// <summary>Parses only the application's configured plain-text Serilog template.</summary>
public sealed class LogParser
{
    public LogParseResult Parse(string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        cancellationToken.ThrowIfCancellationRequested();
        var entries = ImmutableArray.CreateBuilder<LogEntry>();
        var diagnostics = ImmutableArray.CreateBuilder<LogDiagnostic>();
        Header? current = null;
        var entryStart = 0;
        var entryStartLine = 0;
        var messageStart = 0;
        var prefixLength = text.Length;
        var prefixEndLine = 0;
        var position = 0;
        var lineNumber = 1;

        while (position < text.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var remaining = text.AsSpan(position);
            var lineLength = remaining.IndexOfAny('\r', '\n');
            if (lineLength < 0)
            {
                lineLength = remaining.Length;
            }

            var line = remaining[..lineLength];
            if (TryReadHeader(line, out var header))
            {
                if (current is { } previous)
                {
                    AddEntry(previous, position, lineNumber - 1);
                }
                else
                {
                    prefixLength = position;
                    prefixEndLine = lineNumber - 1;
                }

                current = header;
                entryStart = position;
                entryStartLine = lineNumber;
                messageStart = position + header.MessageOffset;
            }
            else if (line.Length > 1 && line[0] == '[' && char.IsAsciiDigit(line[1]))
            {
                diagnostics.Add(new(LogDiagnosticKind.MalformedHeader,
                    "Header-like line does not match the supported timestamp, level, or separators; text was retained.",
                    lineNumber, lineNumber));
            }

            position += lineLength;
            if (position < text.Length)
            {
                var newline = text[position++];
                if (newline == '\r' && position < text.Length && text[position] == '\n')
                {
                    position++;
                }
            }

            lineNumber++;
        }

        if (current is { } last)
        {
            AddEntry(last, text.Length, lineNumber - 1);
        }
        else
        {
            prefixEndLine = lineNumber - 1;
        }

        if (prefixLength > 0)
        {
            diagnostics.Insert(0, new(LogDiagnosticKind.UnrecognizedContent,
                "Content before the first recognized entry was retained.", 1, prefixEndLine));
        }

        return new(text, text[..prefixLength], entries.ToImmutable(), diagnostics.ToImmutable());

        void AddEntry(Header header, int end, int endLine)
        {
            entries.Add(new(header.Timestamp, header.Level, header.SourceContext,
                text[messageStart..end], text[entryStart..end], entryStartLine, endLine));
        }
    }

    private static bool TryReadHeader(ReadOnlySpan<char> line, out Header header)
    {
        header = default;
        if (line.Length < 25 || line[0] != '[' || line[20] != ' '
            || !DateTime.TryParseExact(line.Slice(1, 19), "yyyy/MM/dd HH:mm:ss",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var timestamp))
        {
            return false;
        }

        var levelEnd = line[21..].IndexOf("] : ");
        if (levelEnd < 0)
        {
            return false;
        }

        levelEnd += 21;
        LogEventLevel? level = line[21..levelEnd] switch
        {
            "Verbose" => LogEventLevel.Verbose,
            "Debug" => LogEventLevel.Debug,
            "Information" => LogEventLevel.Information,
            "Warning" => LogEventLevel.Warning,
            "Error" => LogEventLevel.Error,
            "Fatal" => LogEventLevel.Fatal,
            _ => null
        };
        if (level is null)
        {
            return false;
        }

        var sourceStart = levelEnd + 4;
        var sourceLength = line[sourceStart..].IndexOf(" : ");
        if (sourceLength < 0)
        {
            return false;
        }

        header = new(timestamp, level.Value, line.Slice(sourceStart, sourceLength).ToString(),
            sourceStart + sourceLength + 3);
        return true;
    }

    private readonly record struct Header(DateTime Timestamp, LogEventLevel Level, string SourceContext, int MessageOffset);
}
