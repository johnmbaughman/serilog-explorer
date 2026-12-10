namespace SerilogExplorer.Core;

/// <summary>Byte counts include any BOM; OriginalText is decoded text without the encoding preamble.</summary>
/// <param name="FilePath">The path identifying the file that was read.</param>
/// <param name="CapturedByteLength">The byte length captured when the file was opened, including any BOM.</param>
/// <param name="ReadByteLength">The number of bytes actually read, including any BOM.</param>
/// <param name="Content">The decoded text and parsing result; decoded text excludes the BOM.</param>
public sealed record LogSnapshot(string FilePath, long CapturedByteLength, long ReadByteLength, LogParseResult Content)
{
    /// <summary>Gets the exact definition used to read this snapshot, retained independently of later catalog edits.</summary>
    public LogTemplate Template { get; init; } = ViewerSettings.Defaults.Templates[1];

    /// <summary>Gets whether an explicit temporary built-in selection was used, without a saved catalog association.</summary>
    public bool UsesTemporaryTemplate { get; init; }

    /// <summary>Gets the metadata captured before reading, so changes during a read trigger another automatic check.</summary>
    internal LogFileStamp? FileStamp { get; init; }
}

/// <summary>Reports a snapshot-read failure while retaining its file path and underlying cause.</summary>
/// <param name="filePath">The path of the log whose snapshot could not be loaded.</param>
/// <param name="innerException">The original read, decode, or parse failure.</param>
public sealed class LogFileLoadException(string filePath, Exception innerException)
    : IOException($"Could not load log snapshot '{filePath}': {innerException.Message}", innerException)
{
    /// <summary>Gets the path of the log whose snapshot could not be loaded.</summary>
    public string FilePath { get; } = filePath;
}
