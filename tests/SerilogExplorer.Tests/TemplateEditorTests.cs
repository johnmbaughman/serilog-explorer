using System.IO;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Exercises editor drafts, preview fidelity, targeted saves, and preservation on failures.</summary>
public sealed class TemplateEditorTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SerilogExplorer-editor-" + Guid.NewGuid().ToString("N"));
    private readonly string _path;
    private readonly ViewerSettingsStore _store;

    /// <summary>Creates an isolated catalog using the real settings transaction owner.</summary>
    public TemplateEditorTests()
    {
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "viewer-settings.json");
        _store = new(_path);
    }

    /// <summary>Checks inspection state, a new unsaved draft, cancellation, and a persisted trimmed name.</summary>
    [Fact]
    public void AddCancelAndSaveRespectExplicitDrafts()
    {
        var editor = new TemplateEditorViewModel(_store);
        Assert.True(editor.IsDraftReadOnly);
        Assert.False(editor.SaveCommand.CanExecute(null));
        Assert.False(editor.CancelCommand.CanExecute(null));
        Assert.NotEmpty(editor.SampleOutput);
        byte[] before = File.ReadAllBytes(_path);
        editor.AddCommand.Execute(null);
        Assert.True(editor.HasDraft);
        Assert.False(editor.SaveCommand.CanExecute(null));
        Assert.Contains("name", editor.ValidationMessage);
        editor.NameText = "  Custom  ";
        Assert.True(editor.SaveCommand.CanExecute(null));
        Assert.Equal(before, File.ReadAllBytes(_path));
        Assert.False(editor.CanChooseTemplate);
        Assert.False(editor.ReloadCommand.CanExecute(null));
        editor.AddCommand.Execute(null);
        editor.DeleteCommand.Execute(null);
        editor.ReloadCommand.Execute(null);
        Assert.Equal("  Custom  ", editor.NameText);
        Assert.Equal(before, File.ReadAllBytes(_path));
        editor.CancelCommand.Execute(null);
        Assert.False(editor.HasDraft);
        Assert.Equal(before, File.ReadAllBytes(_path));
        editor.AddCommand.Execute(null);
        editor.NameText = "  Custom  ";
        editor.SaveCommand.Execute(null);
        Assert.False(editor.HasDraft);
        Assert.Equal("Custom", editor.SelectedTemplate!.Name);
        Assert.Contains(_store.LoadOrCreate().Templates, t => t.Name == "Custom");
        Assert.Equal(3, new TemplateEditorViewModel(_store).Templates.Length);
    }

    /// <summary>Rejects invalid names and layouts without saving or leaving a stale valid sample.</summary>
    [Fact]
    public void InvalidDraftsCannotSaveAndRecoverAsTheyChange()
    {
        var editor = new TemplateEditorViewModel(_store);
        byte[] before = File.ReadAllBytes(_path);
        editor.AddCommand.Execute(null);
        editor.NameText = "sErIlOg DeFaUlT";
        Assert.Contains("already exists", editor.ValidationMessage);
        Assert.NotEmpty(editor.SampleOutput);
        editor.NameText = "Valid name";
        string valid = editor.TemplateText;
        editor.TemplateText = "{Unknown}";
        Assert.Contains("Unsupported", editor.ValidationMessage);
        Assert.Empty(editor.SampleOutput);
        Assert.False(editor.SaveCommand.CanExecute(null));
        editor.SaveCommand.Execute(null);
        Assert.Equal(before, File.ReadAllBytes(_path));
        editor.TemplateText = valid;
        Assert.Empty(editor.ValidationMessage);
        Assert.NotEmpty(editor.SampleOutput);
        Assert.True(editor.SaveCommand.CanExecute(null));
        editor.CancelCommand.Execute(null);
        Assert.Equal(before, File.ReadAllBytes(_path));
    }

    /// <summary>Clones remain unsaved, use the store's suffix rules, and retain exact template text.</summary>
    [Fact]
    public void CloneDraftCanBeCanceledOrSaved()
    {
        var editor = new TemplateEditorViewModel(_store);
        LogTemplate source = editor.SelectedTemplate!;
        byte[] before = File.ReadAllBytes(_path);
        editor.CloneCommand.Execute(null);
        Assert.Equal(source.Name + " (1)", editor.NameText);
        Assert.Equal(source.Template, editor.TemplateText);
        Assert.Equal(before, File.ReadAllBytes(_path));
        editor.CancelCommand.Execute(null);
        Assert.Equal(before, File.ReadAllBytes(_path));
        editor.CloneCommand.Execute(null);
        editor.SaveCommand.Execute(null);
        Assert.Equal(3, editor.Templates.Length);
        editor.CloneCommand.Execute(null);
        Assert.Equal(source.Name + " (2)", editor.NameText);
    }

    /// <summary>Canceling an edit restores the selected saved fields and sample without writing any draft changes.</summary>
    [Fact]
    public void CancelEditRestoresTheSavedDefinitionAndPreview()
    {
        var editor = new TemplateEditorViewModel(_store);
        LogTemplate original = editor.SelectedTemplate!;
        string sample = editor.SampleOutput;
        byte[] before = File.ReadAllBytes(_path);
        editor.EditCommand.Execute(null);
        editor.NameText = "Canceled rename";
        editor.TemplateText = "{Unknown}";
        Assert.True(editor.HasUnsavedChanges);
        editor.CancelCommand.Execute(null);
        Assert.False(editor.HasDraft);
        Assert.False(editor.HasUnsavedChanges);
        Assert.Equal(original.Name, editor.NameText);
        Assert.Equal(original.Template, editor.TemplateText);
        Assert.Equal(sample, editor.SampleOutput);
        Assert.Empty(editor.ValidationMessage);
        Assert.Equal(before, File.ReadAllBytes(_path));
    }

    /// <summary>Renames and deletes templates with their history associations while preserving loaded snapshots.</summary>
    [Fact]
    public async Task EditsMaintainHistoryWithoutChangingAnExistingSnapshot()
    {
        string logPath = Path.Combine(_directory, "sample.log");
        LogTemplate original = _store.LoadOrCreate().Templates[0];
        await File.WriteAllTextAsync(logPath, TemplatePreview.Render(CompiledLogTemplate.Compile(original)));
        LogSnapshot snapshot = await new LogSnapshotLoader().LoadAsync(logPath, CompiledLogTemplate.Compile(original));
        _store.RecordOpen(logPath, original.Name);
        var editor = new TemplateEditorViewModel(_store);
        editor.EditCommand.Execute(null);
        Assert.False(editor.HasUnsavedChanges);
        editor.NameText = "Renamed";
        editor.TemplateText = ViewerSettings.Defaults.Templates[1].Template;
        Assert.True(editor.HasUnsavedChanges);
        editor.SaveCommand.Execute(null);
        Assert.Equal("Renamed", Assert.Single(_store.LoadOrCreate().History.Files).TemplateName);
        Assert.Equal(original, snapshot.Template);
        Assert.Equal(123, Assert.Single(snapshot.Content.Entries).Timestamp.Millisecond);
        editor.DeleteCommand.Execute(null);
        Assert.Null(Assert.Single(_store.LoadOrCreate().History.Files).TemplateName);
        Assert.DoesNotContain(editor.Templates, t => t.Name == "Renamed");
        Assert.Equal(original, snapshot.Template);
    }

    /// <summary>Stale edits retain the draft and do not overwrite another instance's changes.</summary>
    [Fact]
    public void StaleEditsPreserveBothTheDraftAndNewerData()
    {
        var editor = new TemplateEditorViewModel(_store);
        LogTemplate original = editor.SelectedTemplate!;
        editor.EditCommand.Execute(null);
        editor.NameText = "My draft";
        _store.UpdateTemplate(original, original with { Name = "Other instance" });
        byte[] before = File.ReadAllBytes(_path);
        editor.SaveCommand.Execute(null);
        Assert.True(editor.HasDraft);
        Assert.Equal("My draft", editor.NameText);
        Assert.Contains("changed", editor.ErrorMessage);
        Assert.Equal(before, File.ReadAllBytes(_path));
        editor.CancelCommand.Execute(null);
        editor.ReloadCommand.Execute(null);
        Assert.Contains(editor.Templates, t => t.Name == "Other instance");
        Assert.Empty(editor.ErrorMessage);
    }

    /// <summary>Save rechecks clone-name availability against current data under the store lock.</summary>
    [Fact]
    public void ConcurrentCloneNameCollisionRetainsDraft()
    {
        var editor = new TemplateEditorViewModel(_store);
        editor.CloneCommand.Execute(null);
        _store.AddTemplate(new(editor.NameText, editor.TemplateText));
        byte[] before = File.ReadAllBytes(_path);
        editor.SaveCommand.Execute(null);
        Assert.True(editor.HasDraft);
        Assert.NotEmpty(editor.ErrorMessage);
        Assert.Equal(before, File.ReadAllBytes(_path));
        editor.NameText = "Available name";
        editor.SaveCommand.Execute(null);
        Assert.False(editor.HasDraft);
        Assert.Contains(editor.Templates, t => t.Name == "Available name");
    }

    /// <summary>Write and companion-lock failures retain the draft and support retry without data loss.</summary>
    /// <param name="lockDestination">Whether to lock the JSON rather than the companion lock file.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedSaveCanRetryWithTheSameDraft(bool lockDestination)
    {
        var editor = new TemplateEditorViewModel(_store);
        editor.AddCommand.Execute(null);
        editor.NameText = "Retry";
        byte[] before = File.ReadAllBytes(_path);
        using (var held = new FileStream(lockDestination ? _path : _path + ".lock", FileMode.Open,
            FileAccess.ReadWrite, lockDestination ? FileShare.Read : FileShare.None))
        {
            editor.SaveCommand.Execute(null);
            Assert.True(editor.HasDraft);
            Assert.Equal("Retry", editor.NameText);
            Assert.NotEmpty(editor.ErrorMessage);
        }
        Assert.Equal(before, File.ReadAllBytes(_path));
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
        editor.SaveCommand.Execute(null);
        Assert.False(editor.HasDraft);
        Assert.Empty(editor.ErrorMessage);
        Assert.Contains(editor.Templates, t => t.Name == "Retry");
    }

    /// <summary>Unavailable settings never reset the file; an explicit reload can recover after repair.</summary>
    [Fact]
    public void InvalidSettingsRemainIntactAndReloadCanRecover()
    {
        File.WriteAllText(_path, "{ invalid");
        var editor = new TemplateEditorViewModel(_store);
        Assert.False(editor.IsCatalogAvailable);
        Assert.False(editor.AddCommand.CanExecute(null));
        Assert.NotEmpty(editor.ErrorMessage);
        Assert.Equal("{ invalid", File.ReadAllText(_path));
        File.Delete(_path);
        _store.LoadOrCreate();
        editor.ReloadCommand.Execute(null);
        Assert.True(editor.IsCatalogAvailable);
        Assert.Equal(2, editor.Templates.Length);
        Assert.Empty(editor.ErrorMessage);
    }

    /// <summary>An intentionally empty catalog supports adding a new template without reseeding defaults.</summary>
    [Fact]
    public void EmptyCatalogSupportsANewDraft()
    {
        foreach (LogTemplate template in _store.LoadOrCreate().Templates)
        {
            _store.DeleteTemplate(template);
        }
        var editor = new TemplateEditorViewModel(_store);
        Assert.Empty(editor.Templates);
        Assert.Null(editor.SelectedTemplate);
        Assert.Empty(editor.SampleOutput);
        Assert.False(editor.EditCommand.CanExecute(null));
        Assert.True(editor.AddCommand.CanExecute(null));
        editor.AddCommand.Execute(null);
        editor.NameText = "Only template";
        editor.SaveCommand.Execute(null);
        Assert.Single(_store.LoadOrCreate().Templates);
    }

    /// <summary>Deletes files owned by this fixture.</summary>
    public void Dispose() => Directory.Delete(_directory, true);
}
