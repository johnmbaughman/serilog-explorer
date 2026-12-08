using System.IO;
using Moq;
using Serilog;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Tests real selected-template reads, Refresh resolution, history transactions, and snapshot preservation.</summary>
public sealed class TemplateLoadWorkflowTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SerilogExplorer-workflow-" + Guid.NewGuid().ToString("N"));
    private readonly string _settingsPath;
    private readonly ViewerSettingsStore _store;
    private readonly LogSnapshotLoader _loader = new();

    /// <summary>Creates real temporary logs and settings for each workflow scenario.</summary>
    public TemplateLoadWorkflowTests()
    {
        Directory.CreateDirectory(_directory);
        _settingsPath = Path.Combine(_directory, "settings.json");
        _store = new(_settingsPath);
    }

    /// <summary>Both actual Serilog formats open with the chosen definition, record successful history, and survive restart.</summary>
    /// <param name="index">The seeded template to render and read.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task BothFormatsOpenAndRememberTheirDefinitions(int index)
    {
        LogOpenRequest request = WriteLog(index);
        using var model = Create(_ => request);
        await model.OpenCommand.ExecuteAsync(null);
        Assert.Single(model.Entries);
        Assert.Equal(request.Template.Definition, model.Snapshot!.Template);
        Assert.Empty(model.HistoryWarning);
        ViewerSettings settings = new ViewerSettingsStore(_settingsPath).LoadOrCreate();
        Assert.Equal(request.FilePath, Assert.Single(settings.History.Files).Path);
        Assert.Equal(request.Template.Definition.Name, settings.History.Files[0].TemplateName);
        Assert.Equal(_directory, Assert.Single(settings.History.Folders));
        var restarted = new OpenLogViewModel(new ViewerSettingsStore(_settingsPath));
        restarted.SelectedRecentFile = restarted.RecentFiles[0];
        Assert.Equal(request.Template.Definition, restarted.SelectedTemplate);
    }

    /// <summary>Editing and renaming definitions affect only the next Refresh and maintain history associations.</summary>
    [Fact]
    public async Task RefreshUsesEditedAndRenamedDefinitionsWithoutChangingThePriorSnapshot()
    {
        LogOpenRequest request = WriteLog(0);
        using var model = Create(_ => request);
        await model.OpenCommand.ExecuteAsync(null);
        LogSnapshot original = model.Snapshot!;
        LogTemplate changed = original.Template with { Name = "Renamed", Template = "changed " + original.Template.Template };
        _store.UpdateTemplate(original.Template, changed);
        Assert.Same(original, model.Snapshot);
        Assert.Equal(request.Template.Definition, original.Template);
        await File.WriteAllTextAsync(request.FilePath, TemplatePreview.Render(CompiledLogTemplate.Compile(changed)));
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.Empty(model.ErrorMessage);
        Assert.Equal(changed, model.Snapshot!.Template);
        Assert.Single(model.Entries);
        Assert.Contains("Renamed", model.CurrentTemplateName);
        Assert.StartsWith("changed ", model.Entries[0].RawText);
    }

    /// <summary>Deleted associations require explicit reselection even after a same-name definition is added again.</summary>
    [Fact]
    public async Task DeletedAssociationPreservesSnapshotUntilAnotherExplicitOpen()
    {
        LogOpenRequest request = WriteLog(0);
        using var model = Create(_ => request);
        await model.OpenCommand.ExecuteAsync(null);
        LogSnapshot previous = model.Snapshot!;
        LogEntry? selection = model.SelectedEntry;
        _store.DeleteTemplate(previous.Template);
        _store.AddTemplate(previous.Template);
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.Same(previous, model.Snapshot);
        Assert.Same(selection, model.SelectedEntry);
        Assert.Contains("Use Open", model.ErrorMessage);
        Assert.Null(Assert.Single(_store.LoadOrCreate().History.Files).TemplateName);
        await model.OpenCommand.ExecuteAsync(null);
        Assert.Empty(model.ErrorMessage);
        Assert.Equal(previous.Template.Name, Assert.Single(_store.LoadOrCreate().History.Files).TemplateName);
    }

    /// <summary>A failed read and canceled selection preserve identity, filters, selection, and saved history.</summary>
    [Fact]
    public async Task MissingFilesAndCancelNeverChangeThePreviousViewOrHistory()
    {
        LogOpenRequest request = WriteLog(1);
        LogOpenRequest? next = request;
        using var model = Create(_ => next);
        await model.OpenCommand.ExecuteAsync(null);
        model.SearchText = "Processing";
        LogSnapshot original = model.Snapshot!;
        LogEntry? selected = model.SelectedEntry;
        byte[] before = File.ReadAllBytes(_settingsPath);
        next = request with { FilePath = Path.Combine(_directory, "missing.log") };
        await model.OpenCommand.ExecuteAsync(null);
        Assert.Same(original, model.Snapshot);
        Assert.Same(selected, model.SelectedEntry);
        Assert.Equal("Processing", model.SearchText);
        Assert.Equal(before, File.ReadAllBytes(_settingsPath));
        string error = model.ErrorMessage;
        next = null;
        await model.OpenCommand.ExecuteAsync(null);
        Assert.Equal(error, model.ErrorMessage);
        Assert.Same(original, model.Snapshot);
        Assert.Equal(before, File.ReadAllBytes(_settingsPath));
    }

    /// <summary>A readable wrong-format file remains open with its original text, warnings, and explicitly chosen association.</summary>
    [Fact]
    public async Task WrongFormatDoesNotGuessAndStillRecordsTheSuccessfulRead()
    {
        LogOpenRequest source = WriteLog(0);
        LogOpenRequest wrong = source with { Template = CompiledLogTemplate.Compile(ViewerSettings.Defaults.Templates[1]) };
        using var model = Create(_ => wrong);
        await model.OpenCommand.ExecuteAsync(null);
        Assert.Empty(model.Entries);
        Assert.NotEmpty(model.UnrecognizedText);
        Assert.NotEmpty(model.Diagnostics);
        Assert.Empty(model.ErrorMessage);
        Assert.Equal(wrong.Template.Definition.Name, Assert.Single(_store.LoadOrCreate().History.Files).TemplateName);
        Assert.Equal(File.ReadAllText(source.FilePath), model.Snapshot!.Content.OriginalText);
    }

    /// <summary>History write failures warn without turning a successful read into a failed load; Refresh can recover.</summary>
    [Fact]
    public async Task HistoryFailureRetainsTheSuccessfulSnapshotAndCanRecover()
    {
        LogOpenRequest request = WriteLog(0);
        _store.LoadOrCreate();
        using var model = Create(_ => request);
        using (var held = new FileStream(_settingsPath + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await model.OpenCommand.ExecuteAsync(null);
            Assert.Single(model.Entries);
            Assert.Empty(model.ErrorMessage);
            Assert.Contains("could not be saved", model.HistoryWarning);
        }
        Assert.Empty(_store.LoadOrCreate().History.Files);
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.Empty(model.HistoryWarning);
        Assert.Single(_store.LoadOrCreate().History.Files);
    }

    /// <summary>A failed history update cannot make Refresh revert to the file's older template association.</summary>
    [Fact]
    public async Task FailedHistoryWriteDoesNotRestoreAnOlderTemplateOnRefresh()
    {
        LogOpenRequest request = WriteLog(0);
        _store.RecordOpen(request.FilePath, "Serilog Explorer");
        using var model = Create(_ => request);
        using (var held = new FileStream(_settingsPath + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await model.OpenCommand.ExecuteAsync(null);
        }
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.Single(model.Entries);
        Assert.Equal(request.Template.Definition, model.Snapshot!.Template);
        Assert.Equal("Serilog default", Assert.Single(_store.LoadOrCreate().History.Files).TemplateName);
    }

    /// <summary>Another viewer's different association for the same path cannot replace this view's still-valid named definition.</summary>
    [Fact]
    public async Task RefreshKeepsItsNamedDefinitionWhenAnotherInstanceChangesRecentHistory()
    {
        LogOpenRequest request = WriteLog(0);
        using var model = Create(_ => request);
        await model.OpenCommand.ExecuteAsync(null);
        _store.RecordOpen(request.FilePath, "Serilog Explorer");
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.Single(model.Entries);
        Assert.Equal(request.Template.Definition, model.Snapshot!.Template);
        Assert.Empty(model.ErrorMessage);
        Assert.Equal(request.Template.Definition.Name, Assert.Single(_store.LoadOrCreate().History.Files).TemplateName);
    }

    /// <summary>Invalid saved settings prevent Refresh while preserving the loaded snapshot, selection, and file identity.</summary>
    [Fact]
    public async Task InvalidSettingsNeverReplaceTheRefreshDefinition()
    {
        LogOpenRequest request = WriteLog(0);
        using var model = Create(_ => request);
        await model.OpenCommand.ExecuteAsync(null);
        LogSnapshot before = model.Snapshot!;
        File.WriteAllText(_settingsPath, "{ invalid");
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.Same(before, model.Snapshot);
        Assert.Equal(request.FilePath, model.CurrentFilePath);
        Assert.NotEmpty(model.ErrorMessage);
        Assert.Equal("{ invalid", File.ReadAllText(_settingsPath));
    }

    /// <summary>Temporary built-ins require explicit selection, preserve invalid settings, and cannot silently become a Refresh format.</summary>
    [Fact]
    public async Task TemporarySelectionIsVisibleAndDoesNotPersistHistory()
    {
        LogOpenRequest source = WriteLog(0);
        File.WriteAllText(_settingsPath, "{ invalid");
        var selection = new OpenLogViewModel(_store) { PathText = source.FilePath };
        Assert.False(selection.CanOpen);
        selection.SelectedTemplate = selection.Templates[0];
        Assert.True(selection.TryCreateRequest(out LogOpenRequest? request));
        using var model = Create(_ => request);
        await model.OpenCommand.ExecuteAsync(null);
        LogSnapshot before = model.Snapshot!;
        Assert.True(before.UsesTemporaryTemplate);
        Assert.Contains("temporary built-in", model.CurrentTemplateName);
        Assert.Contains("history was not saved", model.HistoryWarning);
        Assert.Equal("{ invalid", File.ReadAllText(_settingsPath));
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.Same(before, model.Snapshot);
        Assert.Contains("Use Open", model.ErrorMessage);
    }

    /// <summary>The request loader checks cancellation and rejects a null request without opening a file.</summary>
    [Fact]
    public async Task RequestLoaderPreservesCancellationAndArgumentValidation()
    {
        LogOpenRequest request = WriteLog(0);
        await Assert.ThrowsAsync<ArgumentNullException>(() => _loader.LoadAsync((LogOpenRequest)null!));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _loader.LoadAsync(request, canceled.Token));
    }

    private MainViewModel Create(Func<LogSnapshot?, LogOpenRequest?> selector)
        => new(selector, _loader.LoadAsync, _store, Mock.Of<ILogger>());

    /// <summary>Optional captured header values are exposed as rendered detail text after a selected-template load.</summary>
    [Fact]
    public async Task OptionalHeaderFieldsRemainInspectableInDetails()
    {
        var definition = new LogTemplate("Core fields", "{Timestamp:yyyy/MM/dd HH:mm:ss} | {Level} | {TraceId} | {SpanId} | {Properties:j} | {Message:lj}{NewLine}{Exception}");
        _store.AddTemplate(definition);
        CompiledLogTemplate compiled = CompiledLogTemplate.Compile(definition);
        string path = Path.Combine(_directory, "fields.log");
        await File.WriteAllTextAsync(path, TemplatePreview.Render(compiled));
        using var model = Create(_ => new(path, compiled));
        await model.OpenCommand.ExecuteAsync(null);
        Assert.Contains("TraceId: 0123456789abcdef0123456789abcdef", model.SelectedEntryFields);
        Assert.Contains("SpanId: 0123456789abcdef", model.SelectedEntryFields);
        Assert.Contains("Sample customer", model.SelectedEntryFields);
        Assert.Contains("Properties:", model.SelectedEntryFields);
        model.SelectedEntry = null;
        Assert.Empty(model.SelectedEntryFields);
    }

    private LogOpenRequest WriteLog(int index)
    {
        CompiledLogTemplate template = CompiledLogTemplate.Compile(ViewerSettings.Defaults.Templates[index]);
        string path = Path.Combine(_directory, "sample.log");
        File.WriteAllText(path, TemplatePreview.Render(template));
        return new(path, template);
    }

    /// <summary>Removes temporary logs and settings created by this fixture.</summary>
    public void Dispose() => Directory.Delete(_directory, true);
}
