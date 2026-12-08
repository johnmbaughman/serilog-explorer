using System.IO;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Tests explicit Open choices, recent associations, latest-definition resolution, and settings recovery.</summary>
public sealed class OpenLogSelectionTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SerilogExplorer-open-" + Guid.NewGuid().ToString("N"));
    private readonly ViewerSettingsStore _store;
    private readonly string _settingsPath;

    /// <summary>Creates an isolated real settings file for each selection scenario.</summary>
    public OpenLogSelectionTests()
    {
        Directory.CreateDirectory(_directory);
        _settingsPath = Path.Combine(_directory, "settings.json");
        _store = new(_settingsPath);
    }

    /// <summary>Selection validation requires a path and a catalog member and never records an unopened file.</summary>
    [Fact]
    public void CreatingARequestRequiresExplicitValidFieldsWithoutWritingHistory()
    {
        var model = new OpenLogViewModel(_store);
        Assert.Equal("Serilog Explorer", model.SelectedTemplate!.Name);
        Assert.False(model.CanOpen);
        byte[] before = File.ReadAllBytes(_settingsPath);
        model.PathText = Path.Combine(_directory, "missing.log");
        model.SelectedTemplate = null;
        Assert.False(model.TryCreateRequest(out _));
        model.SelectedTemplate = new("Not in catalog", ViewerSettings.Defaults.Templates[0].Template);
        Assert.False(model.CanOpen);
        model.SelectedTemplate = model.Templates[0];
        Assert.True(model.TryCreateRequest(out LogOpenRequest? request));
        Assert.Equal(model.PathText, request!.FilePath);
        Assert.Equal(model.Templates[0], request.Template.Definition);
        Assert.False(request.IsTemporary);
        Assert.Equal(before, File.ReadAllBytes(_settingsPath));
    }

    /// <summary>Malformed paths are rejected before any file operation or history change.</summary>
    /// <param name="path">The blank, directory-root, or invalid path input.</param>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("C:\\")]
    [InlineData("bad\0path.log")]
    public void InvalidPathsCannotBecomeRequests(string path)
    {
        var model = new OpenLogViewModel(_store) { PathText = path };
        Assert.False(model.CanOpen);
        Assert.False(model.TryCreateRequest(out _));
        Assert.Empty(_store.LoadOrCreate().History.Files);
    }

    /// <summary>Recent-file choices restore saved associations and folders initialize Browse without changing history.</summary>
    [Fact]
    public void RecentChoicesRestoreAssociationsAndPersistAcrossInstances()
    {
        string path = Path.Combine(_directory, "old-missing.log");
        _store.RecordOpen(path, "Serilog default");
        var model = new OpenLogViewModel(new ViewerSettingsStore(_settingsPath));
        byte[] before = File.ReadAllBytes(_settingsPath);
        model.SelectedRecentFile = Assert.Single(model.RecentFiles);
        Assert.Equal(path, model.PathText);
        Assert.Equal("Serilog default", model.SelectedTemplate!.Name);
        model.SelectedRecentFolder = Assert.Single(model.RecentFolders);
        Assert.Equal(_directory, model.BrowseDirectory);
        Assert.True(model.TryCreateRequest(out _));
        model.PathText = Path.Combine(_directory, "another.log");
        Assert.Null(model.SelectedRecentFile);
        Assert.Equal(before, File.ReadAllBytes(_settingsPath));
        Assert.Single(new OpenLogViewModel(_store).RecentFiles);
    }

    /// <summary>Deleted associations remain visible but require a new explicit selection even when other templates exist.</summary>
    [Fact]
    public void DeletedAssociationNeverUsesAnUnrelatedDefault()
    {
        LogTemplate removed = _store.LoadOrCreate().Templates[0];
        _store.RecordOpen(Path.Combine(_directory, "old.log"), removed.Name);
        _store.DeleteTemplate(removed);
        var model = new OpenLogViewModel(_store);
        model.SelectedRecentFile = Assert.Single(model.RecentFiles);
        Assert.Null(model.SelectedTemplate);
        Assert.False(model.CanOpen);
        Assert.False(model.TryCreateRequest(out _));
        model.SelectedTemplate = Assert.Single(model.Templates);
        Assert.True(model.TryCreateRequest(out _));
        Assert.Null(Assert.Single(_store.LoadOrCreate().History.Files).TemplateName);
    }

    /// <summary>Acceptance rereads current definitions rather than using a stale selector copy.</summary>
    [Fact]
    public void AcceptanceResolvesTheCurrentDefinitionAndRejectsDeletion()
    {
        var model = new OpenLogViewModel(_store) { PathText = Path.Combine(_directory, "log.txt") };
        LogTemplate original = model.SelectedTemplate!;
        LogTemplate edited = original with { Template = "edited " + original.Template };
        _store.UpdateTemplate(original, edited);
        Assert.True(model.TryCreateRequest(out LogOpenRequest? request));
        Assert.Equal(edited, request!.Template.Definition);
        _store.DeleteTemplate(edited);
        Assert.False(model.TryCreateRequest(out _));
        Assert.Contains("no longer exists", model.ErrorMessage);
        Assert.Equal(Path.Combine(_directory, "log.txt"), model.PathText);
    }

    /// <summary>Empty catalogs stay empty and become usable after the editor saves a new template and choices reload.</summary>
    [Fact]
    public void EmptyCatalogRequiresCreationAndReloadsEditorChanges()
    {
        foreach (LogTemplate template in _store.LoadOrCreate().Templates)
        {
            _store.DeleteTemplate(template);
        }
        var model = new OpenLogViewModel(_store) { PathText = Path.Combine(_directory, "log.txt") };
        Assert.False(model.UsesTemporaryTemplates);
        Assert.Empty(model.Templates);
        Assert.False(model.CanOpen);
        var editor = new TemplateEditorViewModel(_store);
        editor.AddCommand.Execute(null);
        editor.NameText = "Created in editor";
        editor.SaveCommand.Execute(null);
        model.ReloadCommand.Execute(null);
        Assert.Equal("Created in editor", Assert.Single(model.Templates).Name);
        Assert.Null(model.SelectedTemplate);
        model.SelectedTemplate = model.Templates[0];
        Assert.True(model.TryCreateRequest(out _));
    }

    /// <summary>Corrupt settings remain untouched while explicitly chosen temporary built-ins permit viewing.</summary>
    [Fact]
    public void UnavailableSettingsOfferExplicitTemporaryChoicesWithoutReset()
    {
        File.WriteAllText(_settingsPath, "{ invalid");
        var model = new OpenLogViewModel(_store) { PathText = Path.Combine(_directory, "sample.log") };
        Assert.True(model.UsesTemporaryTemplates);
        Assert.Null(model.SelectedTemplate);
        Assert.False(model.CanOpen);
        Assert.Contains("temporary", model.SettingsWarning);
        Assert.Empty(model.RecentFiles);
        model.SelectedTemplate = model.Templates[0];
        Assert.True(model.TryCreateRequest(out LogOpenRequest? request));
        Assert.True(request!.IsTemporary);
        Assert.Equal("{ invalid", File.ReadAllText(_settingsPath));
        File.Delete(_settingsPath);
        _store.LoadOrCreate();
        model.ReloadCommand.Execute(null);
        Assert.False(model.UsesTemporaryTemplates);
        Assert.Empty(model.SettingsWarning);
        Assert.True(model.TryCreateRequest(out request));
        Assert.False(request!.IsTemporary);
    }

    /// <summary>A temporary lock failure never substitutes a built-in for an already selected saved definition.</summary>
    [Fact]
    public void AcceptanceFailureKeepsTheSavedChoiceAndCanRetry()
    {
        var model = new OpenLogViewModel(_store) { PathText = Path.Combine(_directory, "sample.log") };
        LogTemplate selected = model.SelectedTemplate!;
        using (var held = new FileStream(_settingsPath + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.False(model.TryCreateRequest(out _));
            Assert.False(model.UsesTemporaryTemplates);
            Assert.Equal(selected, model.SelectedTemplate);
            Assert.NotEmpty(model.ErrorMessage);
        }
        Assert.True(model.TryCreateRequest(out _));
        Assert.Empty(model.ErrorMessage);
    }

    /// <summary>Reload keeps an explicit different choice and never restores older history after that chosen name is renamed.</summary>
    /// <param name="rename">Whether the selected definition is renamed rather than edited under its existing name.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReloadPreservesExplicitChoiceInsteadOfRestoringOlderHistory(bool rename)
    {
        string path = Path.Combine(_directory, "existing.log");
        _store.RecordOpen(path, "Serilog Explorer");
        var model = new OpenLogViewModel(_store) { PathText = path };
        LogTemplate chosen = model.Templates[0];
        model.SelectedTemplate = chosen;
        LogTemplate edited = chosen with { Name = rename ? "Renamed explicit choice" : chosen.Name, Template = "edited " + chosen.Template };
        _store.UpdateTemplate(chosen, edited);
        model.ReloadCommand.Execute(null);
        if (rename)
        {
            Assert.Null(model.SelectedTemplate);
            Assert.False(model.CanOpen);
        }
        else
        {
            Assert.Equal(edited, model.SelectedTemplate);
            Assert.True(model.CanOpen);
        }
        Assert.Equal("Serilog Explorer", Assert.Single(_store.LoadOrCreate().History.Files).TemplateName);
    }

    /// <summary>The current snapshot's valid template initializes new choices even when older history names another format.</summary>
    [Fact]
    public void CurrentSnapshotChoiceTakesPrecedenceOverAnOlderSavedAssociation()
    {
        string path = Path.Combine(_directory, "current.log");
        _store.RecordOpen(path, "Serilog Explorer");
        LogTemplate currentDefinition = _store.LoadOrCreate().Templates[0];
        var current = new LogSnapshot(path, 0, 0, new LogParser().Parse("")) { Template = currentDefinition };
        var model = new OpenLogViewModel(_store, current);
        Assert.Equal(currentDefinition, model.SelectedTemplate);
        model.PathText = Path.Combine(_directory, "another.log");
        Assert.Equal(currentDefinition, model.SelectedTemplate);
        Assert.Equal("Serilog Explorer", Assert.Single(_store.LoadOrCreate().History.Files).TemplateName);
    }

    /// <summary>Removes the settings files owned by this fixture.</summary>
    public void Dispose() => Directory.Delete(_directory, true);
}
