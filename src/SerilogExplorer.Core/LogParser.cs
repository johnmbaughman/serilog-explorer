using System.Collections.Immutable;

namespace SerilogExplorer.Core;

/// <summary>Parses validated Serilog layouts while preserving original source content.</summary>
public sealed class LogParser
{
    private readonly CompiledLogTemplate _template;

    /// <summary>Creates a reader for the original Serilog Explorer layout.</summary>
    public LogParser() : this(CompiledLogTemplate.Compile(ViewerSettings.Defaults.Templates[1]))
    {
    }

    /// <summary>Creates a parser for an explicitly validated template.</summary>
    /// <param name="template">The compiled layout used for every entry in this parse.</param>
    public LogParser(CompiledLogTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        _template = template;
    }

    /// <summary>Parses the configured plain-text layout while preserving raw text, continuation lines, and unrecognized content.</summary>
    /// <param name="text">The complete decoded input to parse.</param>
    /// <param name="cancellationToken">A token checked during line scanning.</param>
    /// <returns>Entries in file order and diagnostics with one-based source locations.</returns>
    /// <exception cref="ArgumentNullException">The input text is null.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public LogParseResult Parse(string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        cancellationToken.ThrowIfCancellationRequested();
        ImmutableArray<LogEntry>.Builder entries = ImmutableArray.CreateBuilder<LogEntry>();
        ImmutableArray<LogDiagnostic>.Builder diagnostics = ImmutableArray.CreateBuilder<LogDiagnostic>();
        TemplateHeader? current = null;
        int entryStart = 0;
        int entryStartLine = 0;
        int messageStart = 0;
        int prefixLength = text.Length;
        int prefixEndLine = 0;
        int position = 0;
        int lineNumber = 1;

        while (position < text.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReadOnlySpan<char> remaining = text.AsSpan(position);
            int lineLength = remaining.IndexOfAny('\r', '\n');
            if (lineLength < 0)
            {
                lineLength = remaining.Length;
            }

            string line = remaining[..lineLength].ToString();
            if (_template.TryReadHeader(line, out var header))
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
            else if (_template.LooksLikeHeader(line))
            {
                diagnostics.Add(new(LogDiagnosticKind.MalformedHeader,
                    "Header-like line does not match the supported timestamp, level, or separators; text was retained.",
                    lineNumber, lineNumber));
            }

            position += lineLength;
            if (position < text.Length)
            {
                char newline = text[position++];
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

        void AddEntry(TemplateHeader header, int end, int endLine)
        {
            entries.Add(new(header.Timestamp, header.Level, header.Fields.GetValueOrDefault("SourceContext", ""),
                text[messageStart..end], text[entryStart..end], entryStartLine, endLine)
            {
                TimestampText = header.TimestampText,
                TimestampOffset = header.Offset,
                RenderedFields = header.Fields
            });
        }
    }
}
