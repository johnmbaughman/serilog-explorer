using System.Text;
using System.Text.RegularExpressions;

namespace SerilogExplorer.Core;

/// <summary>Reads a bounded, shared snapshot. Instances contain no current-file or UI state.</summary>
public sealed class LogSnapshotLoader
{
    private readonly Func<string, Stream> _openRead;

    /// <summary>Creates a loader that opens read-only files with read/write/delete sharing.</summary>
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
    /// <summary>Creates a loader with an injected stream opener for deterministic read-failure and mutation tests.</summary>
    /// <param name="openRead">Opens the readable, seekable stream owned and disposed by each load.</param>
    internal LogSnapshotLoader(Func<string, Stream> openRead)
    {
        _openRead = openRead;
    }

    /// <summary>Loads a selected path/definition pair and records whether the choice was explicitly temporary.</summary>
    /// <param name="request">The immutable file and template selection.</param>
    /// <param name="cancellationToken">Cancels opening, reading, decoding, and parsing.</param>
    /// <returns>The snapshot with the exact definition and selection provenance used.</returns>
    public async Task<LogSnapshot> LoadAsync(LogOpenRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        LogSnapshot snapshot = await LoadAsync(request.FilePath, request.Template, cancellationToken).ConfigureAwait(false);
        return snapshot with { UsesTemporaryTemplate = request.IsTemporary };
    }

    /// <summary>Reads and parses a snapshot off the caller's UI thread, bounded by the initially captured file length.</summary>
    /// <param name="path">The log path to resolve and open; shared writers may continue writing.</param>
    /// <param name="cancellationToken">A token that cancels opening, reading, or parsing.</param>
    /// <returns>The decoded snapshot, including warnings for detected file changes.</returns>
    /// <exception cref="LogFileLoadException">Opening, reading, decoding, or parsing failed.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public Task<LogSnapshot> LoadAsync(string path, CancellationToken cancellationToken = default)
        => LoadAsync(path, CompiledLogTemplate.Compile(ViewerSettings.Defaults.Templates[1]), cancellationToken);

    /// <summary>Reads a shared snapshot with an explicitly validated template, without changing any current-view state.</summary>
    /// <param name="path">The source path to open.</param>
    /// <param name="template">The validated definition to record and use for this snapshot.</param>
    /// <param name="cancellationToken">Cancels reading and parsing.</param>
    /// <returns>The decoded and parsed snapshot with the definition actually used.</returns>
    public Task<LogSnapshot> LoadAsync(string path, CompiledLogTemplate template, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(template);
        string fullPath = Path.GetFullPath(path);
        // Opening, decoding, and parsing must also stay off the caller's UI thread.
        return Task.Run(() => ReadAsync(fullPath, template, cancellationToken), cancellationToken);
    }

    private async Task<LogSnapshot> ReadAsync(string path, CompiledLogTemplate template, CancellationToken cancellationToken)
    {
        try
        {
            await using Stream source = _openRead(path);
            long capturedLength = source.Length;
            if (capturedLength > Array.MaxLength)
            {
                throw new IOException("The file is too large for an in-memory snapshot.");
            }

            FileStream? file = source as FileStream;
            FileStamp? before = file is null ? null : FileStamp.FromHandle(file);
            var bytes = new byte[(int)capturedLength];
            int readLength = 0;
            while (readLength < bytes.Length)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int count = await source.ReadAsync(bytes.AsMemory(readLength, Math.Min(65536, bytes.Length - readLength)),
                    cancellationToken).ConfigureAwait(false);
                if (count == 0)
                {
                    break;
                }

                readLength += count;
            }

            bool changed = readLength != capturedLength || source.Length != capturedLength;
            if (file is not null)
            {
                FileStamp after = FileStamp.FromHandle(file);
                changed |= before != after || !PathMatchesHandle(path, after, source.Length);
            }

            cancellationToken.ThrowIfCancellationRequested();
            string text = Decode(bytes.AsSpan(0, readLength));
            LogParseResult parsed = new LogParser(template).Parse(text, cancellationToken);
            if (changed)
            {
                parsed = parsed with
                {
                    Diagnostics = parsed.Diagnostics.Add(new(LogDiagnosticKind.FileChangedDuringRead,
                        "The file changed, was truncated, or its path was removed or replaced during reading. Retained text is a best-effort snapshot."))
                };
            }

            return new(path, capturedLength, readLength, parsed)
            {
                Template = template.Definition,
                FileStamp = before is null ? null : new(capturedLength, before.Created, before.Written)
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DecoderFallbackException or RegexMatchTimeoutException)
        {
            throw new LogFileLoadException(path, exception);
        }
    }

    private static string Decode(ReadOnlySpan<byte> bytes)
    {
        Encoding encoding = new UTF8Encoding(false, true);
        int preambleLength = 0;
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
        /// <summary>Captures creation and last-write times from the opened handle rather than a potentially replaced path.</summary>
        /// <param name="file">The open file stream whose metadata is sampled.</param>
        /// <returns>The handle's creation and last-write timestamps in UTC.</returns>
        public static FileStamp FromHandle(FileStream file) => new(
            File.GetCreationTimeUtc(file.SafeFileHandle), File.GetLastWriteTimeUtc(file.SafeFileHandle));
    }
}
