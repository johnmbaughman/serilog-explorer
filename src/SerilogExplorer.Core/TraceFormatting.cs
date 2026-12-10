using System.Collections.Immutable;

namespace SerilogExplorer.Core;

/// <summary>Describes a source-preserving piece of a formatted message.</summary>
/// <param name="Text">The original substring, including any whitespace.</param>
/// <param name="Role">An optional semantic color; null uses the ordinary foreground.</param>
/// <param name="Bold">Whether the recognizable heading or application frame is emphasized.</param>
public sealed record TraceSegment(string Text, ReadingColorRole? Role = null, bool Bold = false);

/// <summary>Recognizes common .NET trace text for presentation without changing log entries.</summary>
public static class TraceFormatting
{
    /// <summary>Classifies source substrings in their original order, retaining every character and line ending.</summary>
    /// <param name="message">The complete original message, or null for an empty selection.</param>
    /// <returns>Segments whose concatenated text equals the input; unfamiliar text has no semantic role.</returns>
    public static ImmutableArray<TraceSegment> Format(string? message)
    {
        if (string.IsNullOrEmpty(message))
        {
            return [];
        }
        ImmutableArray<TraceSegment>.Builder segments = ImmutableArray.CreateBuilder<TraceSegment>();
        int start = 0;
        while (start < message.Length)
        {
            int end = start;
            while (end < message.Length && message[end] is not ('\r' or '\n'))
            {
                end++;
            }
            FormatLine(message[start..end], segments);
            int next = end;
            if (next < message.Length && message[next++] == '\r' && next < message.Length && message[next] == '\n')
            {
                next++;
            }
            if (next > end)
            {
                segments.Add(new(message[end..next]));
            }
            start = next;
        }
        return segments.ToImmutable();
    }

    private static void FormatLine(string line, ImmutableArray<TraceSegment>.Builder segments)
    {
        string trimmed = line.TrimStart();
        if (trimmed.StartsWith("at ", StringComparison.Ordinal))
        {
            int opening = trimmed.IndexOf('(');
            int closing = trimmed.LastIndexOf(')');
            if (opening > 3 && closing > opening)
            {
                string method = trimmed[3..opening];
                bool framework = method.StartsWith("System.", StringComparison.Ordinal)
                    || method.StartsWith("Microsoft.", StringComparison.Ordinal);
                ReadingColorRole role = framework ? ReadingColorRole.FrameworkFrame : ReadingColorRole.ApplicationFrame;
                int location = line.LastIndexOf(" in ", StringComparison.Ordinal);
                int lineNumber = line.LastIndexOf(":line ", StringComparison.Ordinal);
                bool hasLocation = location > line.LastIndexOf(')') && lineNumber > location + 4
                    && int.TryParse(line[(lineNumber + 6)..], out int number) && number > 0;
                segments.Add(new(hasLocation ? line[..location] : line, role, !framework));
                if (hasLocation)
                {
                    segments.Add(new(line[location..], ReadingColorRole.SourceLocation));
                }
                return;
            }
        }
        bool boundary = trimmed is "--- End of inner exception stack trace ---"
            or "--- End of stack trace from previous location ---";
        string heading = trimmed.StartsWith("---> ", StringComparison.Ordinal) ? trimmed[5..] : trimmed;
        int colon = heading.IndexOf(':');
        string type = colon < 0 ? heading : heading[..colon];
        bool exception = type.EndsWith("Exception", StringComparison.Ordinal)
            && type.All(character => char.IsLetterOrDigit(character) || character is '.' or '+' or '_' or '`');
        segments.Add(new(line, boundary || exception ? ReadingColorRole.Exception : null, exception));
    }
}
