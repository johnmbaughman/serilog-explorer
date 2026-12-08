using System.Collections.Immutable;

namespace SerilogExplorer.Core;

/// <summary>A supported insertion variant and its guidance for the template editor.</summary>
/// <param name="Token">The exact Serilog placeholder to insert.</param>
/// <param name="Description">The supported format and position of this component.</param>
public sealed record TemplateComponent(string Token, string Description)
{
    /// <summary>Gets the supported insertion variants; literal separators remain ordinary editable text.</summary>
    public static ImmutableArray<TemplateComponent> Supported { get; } =
    [
        new("{Timestamp:yyyy/MM/dd HH:mm:ss}", "Timestamp first: wall-clock date and time, without an offset."),
        new("{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz}", "Timestamp first: milliseconds and explicit offset, such as +05:30."),
        new("{Level}", "Full severity name, such as Information; before Message."),
        new("{Level:u3}", "Three-letter severity: VRB, DBG, INF, WRN, ERR, FTL; before Message."),
        new("{Message:lj}", "Required message, after the other header fields. Includes multiline text."),
        new("{NewLine}", "Line ending after Message. Every entry requires a line ending."),
        new("{Exception}", "Optional exception after Message and a line ending."),
        new("{SourceContext}", "Optional source name before Message, bounded by literal separators."),
        new("{Properties}", "Optional rendered properties before Message, bounded by literal separators."),
        new("{Properties:j}", "Optional JSON-rendered properties before Message, bounded by literal separators."),
        new("{TraceId}", "Optional 32-character trace identifier before Message; empty when absent."),
        new("{SpanId}", "Optional 16-character span identifier before Message; empty when absent.")
    ];
}
