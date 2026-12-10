namespace SerilogExplorer.Core;

/// <summary>Identifies the single ordering key used by one file tab.</summary>
public enum LogSortColumn
{
    /// <summary>Retains the original source-file order.</summary>
    Source,
    /// <summary>Compares parsed wall-clock timestamps without timezone conversion.</summary>
    Timestamp,
    /// <summary>Compares Serilog severity from Verbose through Fatal.</summary>
    Level,
    /// <summary>Compares complete message text with ordinal case-insensitive rules.</summary>
    Message
}
