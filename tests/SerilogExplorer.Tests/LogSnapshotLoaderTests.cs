using System.IO;
using System.Text;
using Moq;
using Serilog;
using Serilog.Events;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Tests bounded shared file reads, encodings, cancellation, and read failures.</summary>
public sealed class LogSnapshotLoaderTests : IDisposable
{
    private const string EntryText = "[2026/12/02 01:02:03 Information] : Example.Source : 日本語 🐛\r\n\r\n";
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SerilogExplorer.LoaderTests", Guid.NewGuid().ToString("N"));

    /// <summary>Verifies: loads unicode with recognized boms and releases unmodified file.</summary>
    /// <param name="format">The encoding and byte-order-mark variant to write and load.</param>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Theory]
    [InlineData("utf8")]
    [InlineData("utf8-bom")]
    [InlineData("utf16-le")]
    [InlineData("utf16-be")]
    [InlineData("utf32-le")]
    [InlineData("utf32-be")]
    public async Task LoadsUnicodeWithRecognizedBomsAndReleasesUnmodifiedFile(string format)
    {
        Encoding encoding = format switch
        {
            "utf8" => new UTF8Encoding(false, true),
            "utf8-bom" => new UTF8Encoding(true, true),
            "utf16-le" => new UnicodeEncoding(false, true, true),
            "utf16-be" => new UnicodeEncoding(true, true, true),
            "utf32-le" => new UTF32Encoding(false, true, true),
            _ => new UTF32Encoding(true, true, true)
        };
        byte[] bytes = encoding.GetPreamble().Concat(encoding.GetBytes(EntryText)).ToArray();
        string path = WriteFile(bytes);

        LogSnapshot snapshot = await new LogSnapshotLoader().LoadAsync(path);

        Assert.Equal(Path.GetFullPath(path), snapshot.FilePath);
        Assert.Equal(bytes.Length, snapshot.CapturedByteLength);
        Assert.Equal(bytes.Length, snapshot.ReadByteLength);
        Assert.Equal(EntryText, snapshot.Content.OriginalText);
        Assert.Equal(EntryText, Assert.Single(snapshot.Content.Entries).RawText);
        Assert.Empty(snapshot.Content.Diagnostics);
        Assert.Equal(bytes, File.ReadAllBytes(path));
        AssertReleased(path);
    }

    /// <summary>Verifies: empty and unrecognized files are valid results.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task EmptyAndUnrecognizedFilesAreValidResults()
    {
        string path = WriteFile([]);
        LogSnapshot empty = await new LogSnapshotLoader().LoadAsync(path);
        Assert.Equal(0, empty.ReadByteLength);
        Assert.Empty(empty.Content.Entries);
        Assert.Empty(empty.Content.Diagnostics);

        File.WriteAllText(path, "unrecognized text");
        LogSnapshot unrecognized = await new LogSnapshotLoader().LoadAsync(path);
        Assert.Empty(unrecognized.Content.Entries);
        Assert.Equal("unrecognized text", unrecognized.Content.UnrecognizedText);
        Assert.Equal(LogDiagnosticKind.UnrecognizedContent, Assert.Single(unrecognized.Content.Diagnostics).Kind);
    }

    /// <summary>Verifies: invalid or incomplete encoding fails without replacing content and can be retried.</summary>
    /// <param name="bytes">The invalid or incomplete encoded byte sequence to reject.</param>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Theory]
    [InlineData(new byte[] { 0xC3, 0x28 })]
    [InlineData(new byte[] { 0xF0, 0x9F, 0x90 })]
    [InlineData(new byte[] { 0xFF, 0xFE, 0x00 })]
    [InlineData(new byte[] { 0xFF, 0xFE, 0, 0, 0xFF })]
    public async Task InvalidOrIncompleteEncodingFailsWithoutReplacingContentAndCanBeRetried(byte[] bytes)
    {
        string path = WriteFile(bytes);
        var loader = new LogSnapshotLoader();

        LogFileLoadException error = await Assert.ThrowsAsync<LogFileLoadException>(() => loader.LoadAsync(path));

        Assert.Equal(path, error.FilePath);
        Assert.Contains(path, error.Message);
        Assert.IsType<DecoderFallbackException>(error.InnerException);
        Assert.Equal(bytes, File.ReadAllBytes(path));
        AssertReleased(path);

        File.WriteAllText(path, EntryText, new UTF8Encoding(false));
        Assert.Equal(EntryText, (await loader.LoadAsync(path)).Content.OriginalText);
    }

    /// <summary>Verifies: missing file and sharing violation report path and allow retry.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task MissingFileAndSharingViolationReportPathAndAllowRetry()
    {
        Directory.CreateDirectory(_directory);
        string path = Path.Combine(_directory, "input.log");
        var loader = new LogSnapshotLoader();
        LogFileLoadException missing = await Assert.ThrowsAsync<LogFileLoadException>(() => loader.LoadAsync(path));
        Assert.IsType<FileNotFoundException>(missing.InnerException);
        Assert.Equal(path, missing.FilePath);

        File.WriteAllText(path, EntryText);
        using (var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            LogFileLoadException locked = await Assert.ThrowsAsync<LogFileLoadException>(() => loader.LoadAsync(path));
            Assert.IsAssignableFrom<IOException>(locked.InnerException);
            Assert.Equal(path, locked.FilePath);
        }

        Assert.Equal(EntryText, (await loader.LoadAsync(path)).Content.OriginalText);
        AssertReleased(path);
    }

    /// <summary>Verifies: access denied is deterministic and does not poison retry.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task AccessDeniedIsDeterministicAndDoesNotPoisonRetry()
    {
        var open = new Mock<Func<string, Stream>>();
        open.SetupSequence(callback => callback(It.IsAny<string>()))
            .Throws(new UnauthorizedAccessException("Access denied for test"))
            .Returns(() => new MemoryStream(Encoding.UTF8.GetBytes(EntryText)));
        var loader = new LogSnapshotLoader(open.Object);
        string path = Path.GetFullPath("denied.log");

        LogFileLoadException error = await Assert.ThrowsAsync<LogFileLoadException>(() => loader.LoadAsync(path));
        Assert.IsType<UnauthorizedAccessException>(error.InnerException);
        Assert.Contains("Access denied", error.Message);
        Assert.Equal(path, error.FilePath);
        Assert.Equal(EntryText, (await loader.LoadAsync(path)).Content.OriginalText);
    }

    /// <summary>Verifies: read failure disposes acquired stream and can be retried.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task ReadFailureDisposesAcquiredStreamAndCanBeRetried()
    {
        var failed = new FailingReadStream(Encoding.UTF8.GetBytes(EntryText));
        int attempts = 0;
        var loader = new LogSnapshotLoader(_ => attempts++ == 0
            ? failed : new MemoryStream(Encoding.UTF8.GetBytes(EntryText)));

        LogFileLoadException error = await Assert.ThrowsAsync<LogFileLoadException>(() => loader.LoadAsync("input.log"));

        Assert.IsType<IOException>(error.InnerException);
        Assert.Contains("Injected read failure", error.Message);
        Assert.False(failed.CanRead);
        Assert.Equal(EntryText, (await loader.LoadAsync("input.log")).Content.OriginalText);
    }

    /// <summary>Verifies: shared active serilog file matches configured formatter including exception.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task SharedActiveSerilogFileMatchesConfiguredFormatterIncludingException()
    {
        Directory.CreateDirectory(_directory);
        using Serilog.Core.Logger logger = ApplicationLogging.Create(Path.Combine(AppContext.BaseDirectory, "appsettings.json"), _directory);
        ILogger source = logger.ForContext("SourceContext", "Example.Component");
        source.Warning("Message with {Property} and : separators", "value");
        source.Error(new InvalidOperationException("Failure details"), "Multiline message\n continuation");
        string path = Assert.Single(Directory.GetFiles(_directory, "*.log"));
        byte[] original = ReadSharedBytes(path);

        LogSnapshot snapshot = await new LogSnapshotLoader().LoadAsync(path);

        Assert.Equal(2, snapshot.Content.Entries.Length);
        Assert.Equal(LogEventLevel.Warning, snapshot.Content.Entries[0].Level);
        Assert.Equal(LogEventLevel.Error, snapshot.Content.Entries[1].Level);
        Assert.All(snapshot.Content.Entries, entry => Assert.Equal("Example.Component", entry.SourceContext));
        Assert.Contains("Message with value and : separators", snapshot.Content.Entries[0].Message);
        Assert.Contains("Multiline message\n continuation", snapshot.Content.Entries[1].Message);
        Assert.Contains("System.InvalidOperationException: Failure details", snapshot.Content.Entries[1].Message);
        Assert.Empty(snapshot.Content.UnrecognizedText);
        Assert.Equal(original, ReadSharedBytes(path));
        source.Information("An event after the snapshot");
        Assert.Equal(3, (await new LogSnapshotLoader().LoadAsync(path)).Content.Entries.Length);
        Assert.Equal(2, snapshot.Content.Entries.Length);
        logger.Dispose();
        AssertReleased(path);
    }

    /// <summary>Verifies: repeated appends cannot extend few megabyte snapshot boundary.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task RepeatedAppendsCannotExtendFewMegabyteSnapshotBoundary()
    {
        string text = EntryText + new string('x', 2 * 1024 * 1024);
        string path = WriteFile(Encoding.UTF8.GetBytes(text));
        long captured = new FileInfo(path).Length;
        int readCount = 0;
        var loader = new LogSnapshotLoader(p => new MutatingFileStream(p, () =>
        {
            File.AppendAllText(path, "appended after boundary\n");
            readCount++;
        }, everyRead: true));

        LogSnapshot snapshot = await loader.LoadAsync(path);

        Assert.Equal(captured, snapshot.CapturedByteLength);
        Assert.Equal(captured, snapshot.ReadByteLength);
        Assert.Equal(text, snapshot.Content.OriginalText);
        Assert.InRange(readCount, 2, (int)(captured / 65536) + 1);
        Assert.Contains(snapshot.Content.Diagnostics, warning => warning.Kind == LogDiagnosticKind.FileChangedDuringRead);
        Assert.True(new FileInfo(path).Length > captured);
        AssertReleased(path);
    }

    /// <summary>Verifies: truncation retains available text and reports warning.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task TruncationRetainsAvailableTextAndReportsWarning()
    {
        const string suffix = "tail removed during snapshot";
        string path = WriteFile(Encoding.UTF8.GetBytes(EntryText + suffix));
        int retainedLength = Encoding.UTF8.GetByteCount(EntryText);
        var loader = new LogSnapshotLoader(p => new MutatingFileStream(p, () =>
        {
            using var writer = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            writer.SetLength(retainedLength);
        }));

        LogSnapshot snapshot = await loader.LoadAsync(path);

        Assert.True(snapshot.ReadByteLength < snapshot.CapturedByteLength);
        Assert.Equal(retainedLength, snapshot.ReadByteLength);
        Assert.Equal(EntryText, snapshot.Content.OriginalText);
        Assert.Contains(snapshot.Content.Diagnostics, warning => warning.Kind == LogDiagnosticKind.FileChangedDuringRead);
        AssertReleased(path);
    }

    /// <summary>Verifies: replacement or removal retains opened file and reports warning.</summary>
    /// <param name="replace">Whether to replace the opened file instead of removing its path.</param>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReplacementOrRemovalRetainsOpenedFileAndReportsWarning(bool replace)
    {
        string path = WriteFile(Encoding.UTF8.GetBytes(EntryText));
        var loader = new LogSnapshotLoader(p => new MutatingFileStream(p, () =>
        {
            File.Move(path, path + ".old");
            if (replace)
            {
                File.WriteAllText(path, "replacement with different content");
            }
        }));

        LogSnapshot snapshot = await loader.LoadAsync(path);

        Assert.Equal(EntryText, snapshot.Content.OriginalText);
        Assert.Contains(snapshot.Content.Diagnostics, warning => warning.Kind == LogDiagnosticKind.FileChangedDuringRead);
        AssertReleased(path + ".old");
        if (replace)
        {
            Assert.Equal("replacement with different content", File.ReadAllText(path));
        }
    }

    /// <summary>Verifies: same length rewrite with changed metadata produces warning.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task SameLengthRewriteWithChangedMetadataProducesWarning()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(EntryText);
        string path = WriteFile(bytes);
        DateTime written = File.GetLastWriteTimeUtc(path);
        var loader = new LogSnapshotLoader(p => new MutatingFileStream(p, () =>
        {
            File.WriteAllBytes(path, bytes);
            File.SetLastWriteTimeUtc(path, written.AddMinutes(2));
        }));

        LogSnapshot snapshot = await loader.LoadAsync(path);

        Assert.Equal(EntryText, snapshot.Content.OriginalText);
        Assert.Contains(snapshot.Content.Diagnostics, warning => warning.Kind == LogDiagnosticKind.FileChangedDuringRead);
        AssertReleased(path);
    }

    /// <summary>Verifies: boundary ending inside unicode character fails rather than silently dropping bytes.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task BoundaryEndingInsideUnicodeCharacterFailsRatherThanSilentlyDroppingBytes()
    {
        string path = WriteFile([0xF0, 0x9F, 0x90]);
        var loader = new LogSnapshotLoader(p => new MutatingFileStream(p, () =>
        {
            using var writer = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            writer.WriteByte(0x9B);
        }));

        LogFileLoadException error = await Assert.ThrowsAsync<LogFileLoadException>(() => loader.LoadAsync(path));

        Assert.IsType<DecoderFallbackException>(error.InnerException);
        Assert.Equal(new byte[] { 0xF0, 0x9F, 0x90, 0x9B }, File.ReadAllBytes(path));
        AssertReleased(path);
        Assert.Equal("🐛", (await new LogSnapshotLoader().LoadAsync(path)).Content.OriginalText);
    }

    /// <summary>Verifies: cancellation during read disposes file and allows retry.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task CancellationDuringReadDisposesFileAndAllowsRetry()
    {
        string path = WriteFile(Encoding.UTF8.GetBytes(EntryText));
        using var cancellation = new CancellationTokenSource();
        var loader = new LogSnapshotLoader(p => new MutatingFileStream(p, cancellation.Cancel));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loader.LoadAsync(path, cancellation.Token));

        AssertReleased(path);
        Assert.Equal(EntryText, (await new LogSnapshotLoader().LoadAsync(path)).Content.OriginalText);
    }

    /// <summary>Verifies: pre canceled load does not open file and invalid arguments are rejected.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task PreCanceledLoadDoesNotOpenFileAndInvalidArgumentsAreRejected()
    {
        bool opened = false;
        var loader = new LogSnapshotLoader(_ =>
        {
            opened = true;
            return new MemoryStream();
        });
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loader.LoadAsync("input.log", cancellation.Token));
        Assert.False(opened);
        await Assert.ThrowsAsync<ArgumentNullException>(() => loader.LoadAsync((string)null!));
        await Assert.ThrowsAsync<ArgumentException>(() => loader.LoadAsync(" "));
    }

    /// <summary>Verifies: oversized snapshot fails before reading and disposes source.</summary>
    /// <returns>A task that completes after the scenario assertions and cleanup.</returns>
    [Fact]
    public async Task OversizedSnapshotFailsBeforeReadingAndDisposesSource()
    {
        var source = new OversizedStream();
        var loader = new LogSnapshotLoader(_ => source);

        LogFileLoadException error = await Assert.ThrowsAsync<LogFileLoadException>(() => loader.LoadAsync("large.log"));

        Assert.Contains("too large", error.Message);
        Assert.False(source.CanRead);
    }

    private static byte[] ReadSharedBytes(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private string WriteFile(byte[] bytes)
    {
        Directory.CreateDirectory(_directory);
        string path = Path.Combine(_directory, "input.log");
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static void AssertReleased(string path)
    {
        using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    /// <summary>Deletes temporary files created by this fixture.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private sealed class MutatingFileStream(string path, Action beforeRead, bool everyRead = false)
        : FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.Asynchronous)
    {
        private bool _acted;

        /// <inheritdoc />
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (!_acted || everyRead)
            {
                _acted = true;
                beforeRead();
            }

            return base.ReadAsync(buffer, cancellationToken);
        }
    }

    private sealed class FailingReadStream(byte[] bytes) : MemoryStream(bytes)
    {
        private bool _readOnce;

        /// <inheritdoc />
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_readOnce)
            {
                throw new IOException("Injected read failure");
            }

            _readOnce = true;
            return base.ReadAsync(buffer[..Math.Min(8, buffer.Length)], cancellationToken);
        }
    }

    private sealed class OversizedStream : MemoryStream
    {
        /// <inheritdoc />
        public override long Length => (long)Array.MaxLength + 1;

        /// <inheritdoc />
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("An oversized file must not be read.");
    }
}
