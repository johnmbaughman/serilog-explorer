using System.Text;

namespace SerilogExplorer.Core;

/// <summary>Reads a bounded, shared snapshot. Instances contain no current-file or UI state.</summary>
public sealed class LogSnapshotLoader
{
    private readonly Func<string, Stream> openRead;

    public LogSnapshotLoader() : this(path => new FileStream(path, new FileStreamOptions
    {
        Mode = FileMode.Open,
        Access = FileAccess.Read,
        Share = FileShare.ReadWrite | FileShare.Delete,
        Options = FileOptions.Asynchronous | FileOptions.SequentialScan
    }))
    {
    }

    // A stream-opening seam lets tests inject read failures and file mutations
    // deterministically without adding a general-purpose file-system abstraction.
    internal LogSnapshotLoader(Func<string, Stream> openRead)
    {
        this.openRead = openRead;
    }

    public Task<LogSnapshot> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        // Opening, decoding, and parsing must also stay off the caller's UI thread.
        return Task.Run(() => ReadAsync(fullPath, cancellationToken), cancellationToken);
    }

    private async Task<LogSnapshot> ReadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            await using var source = openRead(path);
            var capturedLength = source.Length;
            if (capturedLength > Array.MaxLength)
            {
                throw new IOException("The file is too large for an in-memory snapshot.");
            }

            var file = source as FileStream;
            var before = file is null ? null : FileStamp.FromHandle(file);
            var bytes = new byte[(int)capturedLength];
            var readLength = 0;
            while (readLength < bytes.Length)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var count = await source.ReadAsync(bytes.AsMemory(readLength, Math.Min(65536, bytes.Length - readLength)),
                    cancellationToken).ConfigureAwait(false);
                if (count == 0)
                {
                    break;
                }

                readLength += count;
            }

            var changed = readLength != capturedLength || source.Length != capturedLength;
            if (file is not null)
            {
                var after = FileStamp.FromHandle(file);
                changed |= before != after || !PathMatchesHandle(path, after, source.Length);
            }

            cancellationToken.ThrowIfCancellationRequested();
            var text = Decode(bytes.AsSpan(0, readLength));
            var parsed = new LogParser().Parse(text, cancellationToken);
            if (changed)
            {
                parsed = parsed with
                {
                    Diagnostics = parsed.Diagnostics.Add(new(LogDiagnosticKind.FileChangedDuringRead,
                        "The file changed, was truncated, or its path was removed or replaced during reading. Retained text is a best-effort snapshot."))
                };
            }

            return new(path, capturedLength, readLength, parsed);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            throw new LogFileLoadException(path, exception);
        }
    }

    private static string Decode(ReadOnlySpan<byte> bytes)
    {
        Encoding encoding = new UTF8Encoding(false, true);
        var preambleLength = 0;
        if (bytes.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
        {
            preambleLength = 3;
        }
        else if (bytes.StartsWith(new byte[] { 0xFF, 0xFE, 0, 0 }))
        {
            encoding = new UTF32Encoding(false, false, true);
            preambleLength = 4;
        }
        else if (bytes.StartsWith(new byte[] { 0, 0, 0xFE, 0xFF }))
        {
            encoding = new UTF32Encoding(true, false, true);
            preambleLength = 4;
        }
        else if (bytes.StartsWith(new byte[] { 0xFF, 0xFE }))
        {
            encoding = new UnicodeEncoding(false, false, true);
            preambleLength = 2;
        }
        else if (bytes.StartsWith(new byte[] { 0xFE, 0xFF }))
        {
            encoding = new UnicodeEncoding(true, false, true);
            preambleLength = 2;
        }

        return encoding.GetString(bytes[preambleLength..]);
    }

    private static bool PathMatchesHandle(string path, FileStamp stamp, long length)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists && info.Length == length && info.CreationTimeUtc == stamp.Created
                && info.LastWriteTimeUtc == stamp.Written;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private sealed record FileStamp(DateTime Created, DateTime Written)
    {
        public static FileStamp FromHandle(FileStream file) => new(
            File.GetCreationTimeUtc(file.SafeFileHandle), File.GetLastWriteTimeUtc(file.SafeFileHandle));
    }
}
