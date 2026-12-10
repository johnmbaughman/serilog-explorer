namespace SerilogExplorer.Core;

/// <summary>Identifies ordinary changes to a shared file without retaining a handle between reads.</summary>
/// <param name="Length">The observed byte length.</param>
/// <param name="Created">The creation timestamp in UTC.</param>
/// <param name="Written">The last-write timestamp in UTC.</param>
internal sealed record LogFileStamp(long Length, DateTime Created, DateTime Written)
{
    /// <summary>Reads a fresh path observation; missing and inaccessible paths fail explicitly.</summary>
    /// <param name="path">The file path to inspect.</param>
    /// <returns>The observed byte length and timestamps.</returns>
    internal static LogFileStamp FromPath(string path)
    {
        var file = new FileInfo(path);
        file.Refresh();
        if (!file.Exists)
        {
            throw new FileNotFoundException("The watched file is unavailable.", path);
        }
        return new(file.Length, file.CreationTimeUtc, file.LastWriteTimeUtc);
    }
}
