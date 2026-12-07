using System.IO;
using System.Text.Json;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

public sealed class ViewerSettingsStoreTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "SerilogExplorer-settings-" + Guid.NewGuid().ToString("N"));
    private readonly string path;
    private readonly ViewerSettingsStore store;

    public ViewerSettingsStoreTests()
    {
        Directory.CreateDirectory(directory);
        path = Path.Combine(directory, "viewer-settings.json");
        store = new(path);
    }

    [Fact]
    public void MissingFileSeedsDefaultsAndHasExactContract()
    {
        var settings = store.LoadOrCreate();
        Assert.Equal<LogTemplate>(ViewerSettings.Defaults.Templates, settings.Templates);
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal(["templates", "history"], json.RootElement.EnumerateObject().Select(item => item.Name));
        Assert.Equal(["name", "template"], json.RootElement.GetProperty("templates")[0].EnumerateObject().Select(item => item.Name));
        Assert.Equal<LogTemplate>(settings.Templates, new ViewerSettingsStore(path).LoadOrCreate().Templates);
        Assert.True(File.Exists(path + ".lock"));
    }

    [Fact]
    public void EmptyCatalogRemainsEmpty()
    {
        foreach (var template in store.LoadOrCreate().Templates)
        {
            store.DeleteTemplate(template);
        }
        Assert.Empty(new ViewerSettingsStore(path).LoadOrCreate().Templates);
    }

    [Fact]
    public void CatalogChangesMaintainHistoryAndPreserveText()
    {
        store.LoadOrCreate();
        var added = new LogTemplate("Example", "  {Message} \r\n");
        store.AddTemplate(added with { Name = " Example " });
        store.RecordOpen(Path.Combine(directory, "missing.log"), "example");
        var changed = added with { Name = "Renamed", Template = "{Timestamp} {Message}" };
        var updated = store.UpdateTemplate(added, changed);
        Assert.Equal("Renamed", Assert.Single(updated.History.Files).TemplateName);
        Assert.Contains(changed, new ViewerSettingsStore(path).LoadOrCreate().Templates);
        var deleted = store.DeleteTemplate(changed);
        Assert.Null(Assert.Single(deleted.History.Files).TemplateName);
        Assert.Single(deleted.History.Folders);
    }

    [Fact]
    public void ClonesUseLowestAvailableSuffixAndRemainUnsaved()
    {
        store.AddTemplate(new("Example", "{Message}"));
        store.AddTemplate(new("EXAMPLE (1)", "{Level}"));
        store.AddTemplate(new("Example (3)", "{Exception}"));
        var clone = store.CreateClone("example (3)");
        Assert.Equal(new LogTemplate("Example (2)", "{Exception}"), clone);
        Assert.DoesNotContain(clone, store.LoadOrCreate().Templates);
        store.AddTemplate(clone);
        Assert.Equal("Example (4)", store.CreateClone("Example (2)").Name);
        Assert.Throws<InvalidOperationException>(() => store.CreateClone("missing"));
    }

    [Theory]
    [InlineData("serilog DEFAULT", "{Message}")]
    [InlineData(" ", "{Message}")]
    [InlineData("New", " ")]
    public void InvalidCatalogChangesPreserveFile(string name, string template)
    {
        store.LoadOrCreate();
        var original = File.ReadAllBytes(path);
        Assert.Throws<InvalidDataException>(() => store.AddTemplate(new(name, template)));
        Assert.Equal(original, File.ReadAllBytes(path));
    }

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
        File.WriteAllText(path, json);
        Assert.Throws<InvalidDataException>(() => store.LoadOrCreate());
        Assert.Equal(json, File.ReadAllText(path));
    }

    [Fact]
    public void HistoryIsNormalizedDeduplicatedBoundedAndPersisted()
    {
        for (var index = 0; index < 25; index++)
        {
            store.RecordOpen(Path.Combine(directory, index.ToString(), "app.log"), "Serilog default");
        }
        var latest = Path.Combine(directory, "24", "app.log");
        var settings = store.RecordOpen(Path.Combine(directory, "24", "..", "24", "APP.log"), "SERILOG DEFAULT");
        Assert.Equal(20, settings.History.Files.Length);
        Assert.Equal(20, settings.History.Folders.Length);
        Assert.Equal(latest, settings.History.Files[0].Path, ignoreCase: true);
        Assert.Equal("Serilog default", settings.History.Files[0].TemplateName);
        Assert.Equal<RecentLogFile>(settings.History.Files, new ViewerSettingsStore(path).LoadOrCreate().History.Files);
        var before = File.ReadAllBytes(path);
        Assert.Throws<InvalidOperationException>(() => store.RecordOpen(latest, "deleted"));
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void IndependentStoresPreserveChangesAndRejectStaleEdits()
    {
        var original = store.LoadOrCreate().Templates[0];
        var other = new ViewerSettingsStore(path);
        other.RecordOpen(Path.Combine(directory, "app.log"), original.Name);
        var updated = store.UpdateTemplate(original, original with { Name = "Renamed" });
        Assert.Single(updated.History.Files);
        var before = File.ReadAllBytes(path);
        Assert.Throws<IOException>(() => other.UpdateTemplate(original, original with { Template = "different" }));
        Assert.Throws<IOException>(() => other.DeleteTemplate(original));
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    [Fact]
    public void InvalidHistoryReferencesAndDuplicatePathsAreRejected()
    {
        store.RecordOpen(Path.Combine(directory, "app.log"), "Serilog default");
        var json = File.ReadAllText(path);
        var node = System.Text.Json.Nodes.JsonNode.Parse(json)!;
        node["history"]!["files"]![0]!["templateName"] = "Deleted";
        File.WriteAllText(path, node.ToJsonString());
        Assert.Throws<InvalidDataException>(() => store.LoadOrCreate());
        node = System.Text.Json.Nodes.JsonNode.Parse(json)!;
        var files = node["history"]!["files"]!.AsArray();
        files.Add(files[0]!.DeepClone());
        File.WriteAllText(path, node.ToJsonString());
        Assert.Throws<InvalidDataException>(() => store.LoadOrCreate());
    }

    [Fact]
    public void LockContentionFailsWithoutChangesAndCanRetry()
    {
        store.LoadOrCreate();
        var before = File.ReadAllBytes(path);
        using (var held = new FileStream(path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Throws<IOException>(() => store.AddTemplate(new("New", "{Message}")));
        }
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Contains(new LogTemplate("New", "{Message}"), store.AddTemplate(new("New", "{Message}")).Templates);
    }

    [Fact]
    public void LockedDestinationPreservesFileAndCleansTemporaryFiles()
    {
        store.LoadOrCreate();
        var before = File.ReadAllBytes(path);
        using (var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Throws<IOException>(() => store.AddTemplate(new("New", "{Message}")));
        }
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        store.AddTemplate(new("New", "{Message}"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedAtomicCommitPreservesOriginalAndReleasesLock(bool existing)
    {
        if (existing)
        {
            store.LoadOrCreate();
        }
        var before = existing ? File.ReadAllBytes(path) : null;
        var failing = new ViewerSettingsStore(path, (_, _, _) => throw new IOException("Simulated commit failure"));
        Assert.Throws<IOException>(() => failing.AddTemplate(new("New", "{Message}")));
        Assert.Equal(before, File.Exists(path) ? File.ReadAllBytes(path) : null);
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        store.AddTemplate(new("New", "{Message}"));
    }

    public void Dispose() => Directory.Delete(directory, true);
}
