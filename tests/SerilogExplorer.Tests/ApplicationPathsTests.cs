using System.IO;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Tests lossless, retryable migration without modifying existing settings or installation seeds.</summary>
public sealed class ApplicationPathsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "SerilogExplorer-paths-" + Guid.NewGuid().ToString("N"));
    private string Installation => Path.Combine(_root, "install");
    private string LocalData => Path.Combine(_root, "local");
    private string UserDirectory => Path.Combine(LocalData, "SerilogExplorer");

    /// <summary>Creates an isolated installation seed for each migration test.</summary>
    public ApplicationPathsTests()
    {
        Directory.CreateDirectory(Installation);
        File.WriteAllText(Path.Combine(Installation, "appsettings.json"), "{\"Reading\":{\"colorScheme\":\"Mine\"}}");
    }

    /// <summary>Migration copies exact bytes once and leaves old/new copies independently intact.</summary>
    [Fact]
    public void CopiesLegacyFilesOnceWithoutChangingOriginals()
    {
        byte[] legacy = [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes("{ intentionally invalid legacy data }\r\n")];
        string oldViewer = Path.Combine(Installation, "viewer-settings.json");
        File.WriteAllBytes(oldViewer, legacy);
        ApplicationPaths paths = ApplicationPaths.Prepare(Installation, LocalData);
        Assert.Equal(UserDirectory, paths.DirectoryPath);
        Assert.Equal(Path.Combine(UserDirectory, "logs"), paths.LogDirectory);
        Assert.Equal(legacy, File.ReadAllBytes(paths.ViewerSettingsPath));
        Assert.Equal(legacy, File.ReadAllBytes(oldViewer));
        Assert.Equal(File.ReadAllBytes(Path.Combine(Installation, "appsettings.json")), File.ReadAllBytes(paths.ConfigurationPath));
        File.WriteAllText(paths.ViewerSettingsPath, "user edit");
        File.WriteAllText(paths.ConfigurationPath, "user colors");
        ApplicationPaths.Prepare(Installation, LocalData);
        Assert.Equal("user edit", File.ReadAllText(paths.ViewerSettingsPath));
        Assert.Equal("user colors", File.ReadAllText(paths.ConfigurationPath));
        Assert.Equal(legacy, File.ReadAllBytes(oldViewer));
        Assert.Empty(Directory.GetFiles(UserDirectory, "*.tmp"));
    }

    /// <summary>Existing user files win even when invalid and no installation seed remains.</summary>
    [Fact]
    public void ExistingDestinationAlwaysTakesPriority()
    {
        Directory.CreateDirectory(UserDirectory);
        File.WriteAllText(Path.Combine(UserDirectory, "appsettings.json"), "invalid user configuration");
        File.WriteAllText(Path.Combine(UserDirectory, "viewer-settings.json"), "invalid user catalog");
        Directory.CreateDirectory(Path.Combine(Installation, "viewer-settings.json"));
        File.Delete(Path.Combine(Installation, "appsettings.json"));
        ApplicationPaths paths = ApplicationPaths.Prepare(Installation, LocalData);
        Assert.Equal("invalid user configuration", File.ReadAllText(paths.ConfigurationPath));
        Assert.Equal("invalid user catalog", File.ReadAllText(paths.ViewerSettingsPath));
    }

    /// <summary>A missing legacy catalog is initialized only by the ordinary store at its new location.</summary>
    [Fact]
    public void MissingLegacyCatalogUsesNewStoreLocation()
    {
        ApplicationPaths paths = ApplicationPaths.Prepare(Installation, LocalData);
        Assert.False(File.Exists(paths.ViewerSettingsPath));
        ViewerSettings settings = new ViewerSettingsStore(paths.ViewerSettingsPath).LoadOrCreate();
        Assert.Equal(2, settings.Templates.Length);
        Assert.True(File.Exists(paths.ViewerSettingsPath + ".lock"));
        Assert.False(File.Exists(Path.Combine(Installation, "viewer-settings.json")));
    }

    /// <summary>An unreadable legacy catalog leaves no replacement or temporary copy; a retry recovers.</summary>
    [Fact]
    public void LockedLegacyFileDoesNotCreateReplacementAndRetrySucceeds()
    {
        string source = Path.Combine(Installation, "viewer-settings.json");
        File.WriteAllText(source, "legacy");
        using (var held = new FileStream(source, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Throws<IOException>(() => ApplicationPaths.Prepare(Installation, LocalData));
        }
        Assert.False(File.Exists(Path.Combine(UserDirectory, "viewer-settings.json")));
        Assert.Empty(Directory.GetFiles(UserDirectory, "*.tmp"));
        File.WriteAllText(Path.Combine(UserDirectory, "appsettings.json"), "already migrated then edited");
        ApplicationPaths paths = ApplicationPaths.Prepare(Installation, LocalData);
        Assert.Equal("legacy", File.ReadAllText(paths.ViewerSettingsPath));
        Assert.Equal("already migrated then edited", File.ReadAllText(paths.ConfigurationPath));
    }

    /// <summary>A blocked destination never creates a partial file or deletes the source.</summary>
    [Fact]
    public void PublicationFailureKeepsOriginalAndCleansTemporaryFile()
    {
        Directory.CreateDirectory(Path.Combine(UserDirectory, "appsettings.json"));
        Assert.Throws<IOException>(() => ApplicationPaths.Prepare(Installation, LocalData));
        Assert.True(File.Exists(Path.Combine(Installation, "appsettings.json")));
        Assert.Empty(Directory.GetFiles(UserDirectory, "*.tmp"));
        Assert.False(File.Exists(Path.Combine(UserDirectory, "appsettings.json")));
    }

    /// <summary>Concurrent initializers publish complete files and leave no migration debris.</summary>
    [Fact]
    public async Task ConcurrentStartsPublishCompleteCopies()
    {
        string content = new('x', 100_000);
        File.WriteAllText(Path.Combine(Installation, "viewer-settings.json"), content);
        ApplicationPaths[] results = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => Task.Run(() => ApplicationPaths.Prepare(Installation, LocalData))));
        Assert.All(results, paths => Assert.Equal(content, File.ReadAllText(paths.ViewerSettingsPath)));
        Assert.Empty(Directory.GetFiles(UserDirectory, "*.tmp"));
    }

    /// <summary>A missing required seed is explicit and leaves no partial configuration or catalog.</summary>
    [Fact]
    public void MissingConfigurationSeedFailsWithoutReplacement()
    {
        File.Delete(Path.Combine(Installation, "appsettings.json"));
        Assert.Throws<FileNotFoundException>(() => ApplicationPaths.Prepare(Installation, LocalData));
        Assert.Empty(Directory.GetFiles(UserDirectory));
    }

    /// <summary>A legacy path that is a directory fails explicitly instead of seeding over an apparent missing file.</summary>
    [Fact]
    public void InvalidLegacySourceDoesNotSeedNewCatalog()
    {
        Directory.CreateDirectory(Path.Combine(Installation, "viewer-settings.json"));
        Exception? error = Record.Exception(() => ApplicationPaths.Prepare(Installation, LocalData));
        Assert.True(error is IOException or UnauthorizedAccessException, error?.ToString());
        Assert.False(File.Exists(Path.Combine(UserDirectory, "viewer-settings.json")));
        Assert.Empty(Directory.GetFiles(UserDirectory, "*.tmp"));
    }

    /// <summary>A single-file deployment seeds user configuration from its owned embedded stream only once.</summary>
    [Fact]
    public void EmbeddedSeedIsUsedOnlyWhenBothConfigurationFilesAreMissing()
    {
        File.Delete(Path.Combine(Installation, "appsettings.json"));
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes("{\"Reading\":{\"colorScheme\":\"Embedded\"}}");
        var seed = new MemoryStream(bytes);
        ApplicationPaths paths = ApplicationPaths.Prepare(Installation, LocalData, () => seed);
        Assert.Equal(bytes, File.ReadAllBytes(paths.ConfigurationPath));
        Assert.False(seed.CanRead);
        Assert.False(File.Exists(Path.Combine(Installation, "appsettings.json")));
        File.WriteAllText(paths.ConfigurationPath, "preserved user edit");
        ApplicationPaths.Prepare(Installation, LocalData, () => throw new InvalidOperationException("Existing user settings must win."));
        Assert.Equal("preserved user edit", File.ReadAllText(paths.ConfigurationPath));
    }

    /// <summary>Existing legacy configuration is preferred and never bypassed by an embedded fallback after a read failure.</summary>
    [Fact]
    public void LegacyConfigurationWinsAndLockedLegacyDoesNotUseFallback()
    {
        string source = Path.Combine(Installation, "appsettings.json");
        using (var held = new FileStream(source, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Throws<IOException>(() => ApplicationPaths.Prepare(Installation, LocalData,
                () => throw new InvalidOperationException("An unreadable legacy file must not be replaced with defaults.")));
        }
        ApplicationPaths paths = ApplicationPaths.Prepare(Installation, LocalData,
            () => throw new InvalidOperationException("The legacy file takes priority."));
        Assert.Equal(File.ReadAllBytes(source), File.ReadAllBytes(paths.ConfigurationPath));
    }

    /// <summary>A partial embedded-resource read never publishes incomplete configuration, and a later retry succeeds.</summary>
    [Fact]
    public void FailedEmbeddedReadCleansTemporaryFileAndAllowsRetry()
    {
        File.Delete(Path.Combine(Installation, "appsettings.json"));
        Assert.Throws<IOException>(() => ApplicationPaths.Prepare(Installation, LocalData, () => new BrokenSeedStream()));
        Assert.False(File.Exists(Path.Combine(UserDirectory, "appsettings.json")));
        Assert.Empty(Directory.GetFiles(UserDirectory, "*.tmp"));
        ApplicationPaths paths = ApplicationPaths.Prepare(Installation, LocalData,
            () => new MemoryStream(System.Text.Encoding.UTF8.GetBytes("complete seed")));
        Assert.Equal("complete seed", File.ReadAllText(paths.ConfigurationPath));
    }

    /// <summary>Concurrent single-file launches publish a complete embedded seed without overwriting a winner.</summary>
    [Fact]
    public async Task ConcurrentEmbeddedSeedsKeepOneCompleteConfiguration()
    {
        File.Delete(Path.Combine(Installation, "appsettings.json"));
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(new string('x', 100_000));
        ApplicationPaths[] results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
            ApplicationPaths.Prepare(Installation, LocalData, () => new MemoryStream(bytes)))));
        Assert.All(results, paths => Assert.Equal(bytes, File.ReadAllBytes(paths.ConfigurationPath)));
        Assert.Empty(Directory.GetFiles(UserDirectory, "*.tmp"));
    }

    private sealed class BrokenSeedStream : MemoryStream
    {
        /// <inheritdoc />
        public override void CopyTo(Stream destination, int bufferSize)
        {
            destination.Write([1, 2, 3]);
            throw new IOException("The fixture seed failed after a partial read.");
        }
    }

    /// <summary>Removes only this fixture's temporary installation and user profile.</summary>
    public void Dispose() => Directory.Delete(_root, true);
}
