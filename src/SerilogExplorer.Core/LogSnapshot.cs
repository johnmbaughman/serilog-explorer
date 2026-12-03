namespace SerilogExplorer.Core;

/// <summary>Byte counts include any BOM; OriginalText is decoded text without the encoding preamble.</summary>
public sealed record LogSnapshot(string FilePath, long CapturedByteLength, long ReadByteLength, LogParseResult Content);

public sealed class LogFileLoadException(string filePath, Exception innerException)
    : IOException($"Could not load log snapshot '{filePath}': {innerException.Message}", innerException)
{
    public string FilePath { get; } = filePath;
}
