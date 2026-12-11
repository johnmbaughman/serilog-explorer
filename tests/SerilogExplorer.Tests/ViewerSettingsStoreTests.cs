using System.IO;
using System.Text.Json;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Tests template catalog persistence, history associations, and atomic-save failures.</summary>
public sealed class ViewerSettingsStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SerilogExplorer-settings-" + Guid.NewGuid().ToString("N"));
    private readonly string _path;
    private readonly ViewerSettingsStore _store;

    /// <summary>Creates an isolated settings file and store in a temporary directory.</summary>
    public ViewerSettingsStoreTests()
    {
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "viewer-settings.json");
        _store = new(_path);
    }

    /// <summary>Verifies: missing file seeds defaults and has exact contract.</summary>
    [Fact]
    public void MissingFileSeedsDefaultsAndHasExactContract()
    {
        ViewerSettings settings = _store.LoadOrCreate();
        Assert.Equal<LogTemplate>(ViewerSettings.Defaults.Templates, settings.Templates);
        using JsonDocument json = JsonDocument.Parse(File.ReadAllText(_path));
        Assert.Equal(["appearance", "history", "templates"], json.RootElement.EnumerateObject().Select(item => item.Name).Order(StringComparer.Ordinal));
        Assert.Equal("Light", json.RootElement.GetProperty("appearance").GetString());
        Assert.Equal(["name", "template"], json.RootElement.GetProperty("templates")[0].EnumerateObject().Select(item => item.Name));
        Assert.Equal<LogTemplate>(settings.Templates, new ViewerSettingsStore(_path).LoadOrCreate().Templates);
        Assert.True(File.Exists(_path + ".lock"));
    }

    /// <summary>Verifies: empty catalog remains empty.</summary>
    [Fact]
    public void EmptyCatalogRemainsEmpty()
    {
        foreach (LogTemplate template in _store.LoadOrCreate().Templates)
        {
            _store.DeleteTemplate(template);
        }
        Assert.Empty(new ViewerSettingsStore(_path).LoadOrCreate().Templates);
    }

    /// <summary>Verifies: catalog changes maintain history and preserve text.</summary>
    [Fact]
    public void CatalogChangesMaintainHistoryAndPreserveText()
    {
        _store.LoadOrCreate();
        var added = new LogTemplate("Example", "  " + ViewerSettings.Defaults.Templates[1].Template + " \r\n");
        _store.AddTemplate(added with { Name = " Example " });
        _store.RecordOpen(Path.Combine(_directory, "missing.log"), "example");
        LogTemplate changed = added with { Name = "Renamed", Template = ViewerSettings.Defaults.Templates[0].Template };
        ViewerSettings updated = _store.UpdateTemplate(added, changed);
        Assert.Equal("Renamed", Assert.Single(updated.History.Files).TemplateName);
        Assert.Contains(changed, new ViewerSettingsStore(_path).LoadOrCreate().Templates);
        ViewerSettings deleted = _store.DeleteTemplate(changed);
        Assert.Null(Assert.Single(deleted.History.Files).TemplateName);
        Assert.Single(deleted.History.Folders);
    }

    /// <summary>Verifies: clones use lowest available suffix and remain unsaved.</summary>
    [Fact]
    public void ClonesUseLowestAvailableSuffixAndRemainUnsaved()
    {
        _store.AddTemplate(new("Example", ViewerSettings.Defaults.Templates[0].Template));
        _store.AddTemplate(new("EXAMPLE (1)", ViewerSettings.Defaults.Templates[0].Template));
        _store.AddTemplate(new("Example (3)", ViewerSettings.Defaults.Templates[1].Template));
        LogTemplate clone = _store.CreateClone("example (3)");
        Assert.Equal(new LogTemplate("Example (2)", ViewerSettings.Defaults.Templates[1].Template), clone);
        Assert.DoesNotContain(clone, _store.LoadOrCreate().Templates);
        _store.AddTemplate(clone);
        Assert.Equal("Example (4)", _store.CreateClone("Example (2)").Name);
        Assert.Throws<InvalidOperationException>(() => _store.CreateClone("missing"));
    }

    /// <summary>Verifies: invalid catalog changes preserve file.</summary>
    /// <param name="name">The invalid or duplicate template name to attempt to save.</param>
    /// <param name="template">The output template text to attempt to save.</param>
    [Theory]
    [InlineData("serilog DEFAULT", "{Message}")]
    [InlineData(" ", "{Message}")]
    [InlineData("New", " ")]
    public void InvalidCatalogChangesPreserveFile(string name, string template)
    {
        _store.LoadOrCreate();
        byte[] original = File.ReadAllBytes(_path);
        Assert.Throws<InvalidDataException>(() => _store.AddTemplate(new(name, template)));
        Assert.Equal(original, File.ReadAllBytes(_path));
    }

    /// <summary>Verifies: invalid documents are never reset.</summary>
    /// <param name="json">The malformed or inconsistent settings document that must be preserved.</param>
    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"templates\":[],\"history\":null}")]
    [InlineData("{\"templates\":[],\"history\":{\"files\":[],\"folders\":[]},\"extra\":true}")]
    [InlineData("{\"templates\":[],\"templates\":[],\"history\":{\"files\":[],\"folders\":[]}}")]
    [InlineData("{\"templates\":[null],\"history\":{\"files\":[],\"folders\":[]}}")]
    [InlineData("{\"templates\":[{\"name\":\"x\"}],\"history\":{\"files\":[],\"folders\":[]}}")]
    [InlineData("{\"templates\":[],\"history\":{\"files\":[{\"path\":\"relative.log\",\"templateName\":null}],\"folders\":[]}}")]
    public void InvalidDocumentsAreNeverReset(string json)
    {
        File.WriteAllText(_path, json);
        Assert.Throws<InvalidDataException>(() => _store.LoadOrCreate());
        Assert.Equal(json, File.ReadAllText(_path));
    }

    /// <summary>Verifies: history is normalized deduplicated bounded and persisted.</summary>
    [Fact]
    public void HistoryIsNormalizedDeduplicatedBoundedAndPersisted()
    {
        for (int index = 0; index < 25; index++)
        {
            _store.RecordOpen(Path.Combine(_directory, index.ToString(), "app.log"), "Serilog default");
        }
        string latest = Path.Combine(_directory, "24", "app.log");
        ViewerSettings settings = _store.RecordOpen(Path.Combine(_directory, "24", "..", "24", "APP.log"), "SERILOG DEFAULT");
        Assert.Equal(20, settings.History.Files.Length);
        Assert.Equal(20, settings.History.Folders.Length);
        Assert.Equal(latest, settings.History.Files[0].Path, ignoreCase: true);
        Assert.Equal("Serilog default", settings.History.Files[0].TemplateName);
        Assert.Equal<RecentLogFile>(settings.History.Files, new ViewerSettingsStore(_path).LoadOrCreate().History.Files);
        byte[] before = File.ReadAllBytes(_path);
        Assert.Throws<InvalidOperationException>(() => _store.RecordOpen(latest, "deleted"));
        Assert.Equal(before, File.ReadAllBytes(_path));
    }

    /// <summary>Verifies: independent stores preserve changes and reject stale edits.</summary>
    [Fact]
    public void IndependentStoresPreserveChangesAndRejectStaleEdits()
    {
        LogTemplate original = _store.LoadOrCreate().Templates[0];
        var other = new ViewerSettingsStore(_path);
        other.RecordOpen(Path.Combine(_directory, "app.log"), original.Name);
        ViewerSettings updated = _store.UpdateTemplate(original, original with { Name = "Renamed" });
        Assert.Single(updated.History.Files);
        byte[] before = File.ReadAllBytes(_path);
        Assert.Throws<IOException>(() => other.UpdateTemplate(original, original with { Template = "different" }));
        Assert.Throws<IOException>(() => other.DeleteTemplate(original));
        Assert.Equal(before, File.ReadAllBytes(_path));
    }

    /// <summary>Verifies: invalid history references and duplicate paths are rejected.</summary>
    [Fact]
    public void InvalidHistoryReferencesAndDuplicatePathsAreRejected()
    {
        _store.RecordOpen(Path.Combine(_directory, "app.log"), "Serilog default");
        string json = File.ReadAllText(_path);
        System.Text.Json.Nodes.JsonNode node = System.Text.Json.Nodes.JsonNode.Parse(json)!;
        node["history"]!["files"]![0]!["templateName"] = "Deleted";
        File.WriteAllText(_path, node.ToJsonString());
        Assert.Throws<InvalidDataException>(() => _store.LoadOrCreate());
        node = System.Text.Json.Nodes.JsonNode.Parse(json)!;
        System.Text.Json.Nodes.JsonArray files = node["history"]!["files"]!.AsArray();
        files.Add(files[0]!.DeepClone());
        File.WriteAllText(_path, node.ToJsonString());
        Assert.Throws<InvalidDataException>(() => _store.LoadOrCreate());
    }

    /// <summary>Verifies: lock contention fails without changes and can retry.</summary>
    [Fact]
    public void LockContentionFailsWithoutChangesAndCanRetry()
    {
        _store.LoadOrCreate();
        byte[] before = File.ReadAllBytes(_path);
        using (var held = new FileStream(_path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Throws<IOException>(() => _store.AddTemplate(new("New", ViewerSettings.Defaults.Templates[0].Template)));
        }
        Assert.Equal(before, File.ReadAllBytes(_path));
        Assert.Contains(new LogTemplate("New", ViewerSettings.Defaults.Templates[0].Template), _store.AddTemplate(new("New", ViewerSettings.Defaults.Templates[0].Template)).Templates);
    }

    /// <summary>Verifies: locked destination preserves file and cleans temporary files.</summary>
    [Fact]
    public void LockedDestinationPreservesFileAndCleansTemporaryFiles()
    {
        _store.LoadOrCreate();
        byte[] before = File.ReadAllBytes(_path);
        using (var held = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Throws<IOException>(() => _store.AddTemplate(new("New", ViewerSettings.Defaults.Templates[0].Template)));
        }
        Assert.Equal(before, File.ReadAllBytes(_path));
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
        _store.AddTemplate(new("New", ViewerSettings.Defaults.Templates[0].Template));
    }

    /// <summary>Verifies: failed atomic commit preserves original and releases lock.</summary>
    /// <param name="existing">Whether a valid settings file exists before the simulated commit failure.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedAtomicCommitPreservesOriginalAndReleasesLock(bool existing)
    {
        if (existing)
        {
            _store.LoadOrCreate();
        }
        byte[]? before = existing ? File.ReadAllBytes(_path) : null;
        var failing = new ViewerSettingsStore(_path, (_, _, _) => throw new IOException("Simulated commit failure"));
        Assert.Throws<IOException>(() => failing.AddTemplate(new("New", ViewerSettings.Defaults.Templates[0].Template)));
        Assert.Equal(before, File.Exists(_path) ? File.ReadAllBytes(_path) : null);
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
        _store.AddTemplate(new("New", ViewerSettings.Defaults.Templates[0].Template));
    }

    /// <summary>Deletes temporary files created by this fixture.</summary>
    public void Dispose() => Directory.Delete(_directory, true);
}
