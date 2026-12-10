using System.IO;
using Moq;
using Serilog;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Exercises automatic change checks against real shared files without waiting for a scheduler.</summary>
public sealed partial class AutoRefreshTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SerilogExplorer-auto-" + Guid.NewGuid().ToString("N"));
    private readonly string _path;
    private readonly ViewerSettingsStore _store;
    private readonly LogSnapshotLoader _loader = new();

    /// <summary>Creates an isolated log and catalog for each scenario.</summary>
    public AutoRefreshTests()
    {
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "active.log");
        _store = new(Path.Combine(_directory, "settings.json"));
        File.WriteAllText(_path, Entry("first") + Entry("second"));
    }

    /// <summary>Checks are initially off; unchanged files retain snapshot identity without reparsing or history writes.</summary>
    [Fact]
    public async Task InitiallyDisabledAndUnchangedChecksDoNotRead()
    {
        int reads = 0;
        using var model = new LogViewModel((request, token) => { reads++; return _loader.LoadAsync(request, token); }, _store, Mock.Of<ILogger>());
        await model.LoadAsync(Request());
        LogSnapshot original = model.Snapshot!;
        Assert.False(model.AutoRefreshEnabled);
        Assert.False(model.FollowNewest);
        File.AppendAllText(_path, Entry("third"));
        await model.CheckForUpdatesAsync();
        Assert.Equal(1, reads);
        Assert.Same(original, model.Snapshot);
        model.AutoRefreshEnabled = true;
        await model.CheckForUpdatesAsync();
        Assert.Equal(2, reads);
        LogSnapshot current = model.Snapshot!;
        byte[] settings = File.ReadAllBytes(Path.Combine(_directory, "settings.json"));
        await model.CheckForUpdatesAsync();
        Assert.Equal(2, reads);
        Assert.Same(current, model.Snapshot);
        Assert.Equal(settings, File.ReadAllBytes(Path.Combine(_directory, "settings.json")));
    }

    /// <summary>Appending preserves selected entries, including continuation growth in the last entry.</summary>
    /// <param name="continuation">Whether to extend the selected final entry instead of adding a new header.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AppendsPreserveSelectionAndHistory(bool continuation)
    {
        using LogViewModel model = await Open();
        model.SelectedEntry = model.Entries[1];
        string raw = model.SelectedEntry!.RawText;
        byte[] settings = File.ReadAllBytes(Path.Combine(_directory, "settings.json"));
        await File.AppendAllTextAsync(_path, continuation ? "continuation details\n" : Entry("third"));
        await model.CheckForUpdatesAsync();
        Assert.Equal(continuation ? 2 : 3, model.Entries.Length);
        Assert.Equal(continuation ? 2 : 3, model.VisibleEntries.Length);
        Assert.StartsWith(raw, model.SelectedEntry!.RawText);
        Assert.Empty(model.SearchText);
        Assert.Equal(settings, File.ReadAllBytes(Path.Combine(_directory, "settings.json")));
        Assert.Empty(model.AutoRefreshWarning);
    }

    /// <summary>Filtering pauses following; resuming clears the filter and follows the newest unfiltered entry.</summary>
    [Fact]
    public async Task FilteringPausesFollowingAndResumeClearsFilters()
    {
        using LogViewModel model = await Open();
        model.FollowNewest = true;
        Assert.Contains("second", model.SelectedEntry!.Message);
        model.SearchText = "second";
        Assert.False(model.AutoRefreshEnabled);
        File.AppendAllText(_path, Entry("second newest") + Entry("unmatched"));
        await model.CheckForUpdatesAsync();
        Assert.Equal(2, model.Entries.Length);
        model.AutoRefreshEnabled = true;
        Assert.Empty(model.SearchText);
        await model.CheckForUpdatesAsync();
        Assert.Contains("unmatched", model.SelectedEntry!.Message);
        Assert.Equal(4, model.VisibleEntries.Length);
        model.SearchText = "nothing matches";
        Assert.False(model.AutoRefreshEnabled);
        Assert.Null(model.SelectedEntry);
    }

    /// <summary>Ordinary same-size rewrites, truncation, and replacement replace content with a complete fresh parse.</summary>
    /// <param name="mutation">The source mutation to apply.</param>
    [Theory]
    [InlineData("same-size")]
    [InlineData("truncate")]
    [InlineData("replace")]
    public async Task ChangedFilesAreReparsedFromTheirBeginning(string mutation)
    {
        using LogViewModel model = await Open();
        LogSnapshot original = model.Snapshot!;
        model.SelectedEntry = model.Entries[1];
        string text = mutation == "same-size" ? original.Content.OriginalText.Replace("second", "change", StringComparison.Ordinal)
            : mutation == "truncate" ? "" : Entry("replacement");
        if (mutation == "replace")
        {
            File.Move(_path, _path + ".old");
        }
        File.WriteAllText(_path, text);
        File.SetLastWriteTimeUtc(_path, original.FileStamp!.Written.AddSeconds(2));
        await model.CheckForUpdatesAsync();
        Assert.NotSame(original, model.Snapshot);
        Assert.Equal(text, model.Snapshot!.Content.OriginalText);
        Assert.Equal(mutation == "truncate" ? 0 : mutation == "replace" ? 1 : 2, model.Entries.Length);
        Assert.Empty(model.AutoRefreshWarning);
    }

    /// <summary>Missing, invalidly encoded, and exclusively locked files retain snapshots and recover on a later check.</summary>
    /// <param name="failure">The failure to introduce between successful reads.</param>
    [Theory]
    [InlineData("missing")]
    [InlineData("encoding")]
    [InlineData("locked")]
    public async Task FailuresRetainSnapshotAndRecover(string failure)
    {
        using LogViewModel model = await Open();
        LogSnapshot original = model.Snapshot!;
        FileStream? held = null;
        try
        {
            if (failure == "missing") { File.Delete(_path); }
            else if (failure == "encoding") { File.WriteAllBytes(_path, [0xC3, 0x28]); }
            else
            {
                File.AppendAllText(_path, Entry("locked update"));
                held = new(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }
            await model.CheckForUpdatesAsync();
            Assert.Same(original, model.Snapshot);
            Assert.NotEmpty(model.AutoRefreshWarning);
            Assert.Empty(model.ErrorMessage);
            string warning = model.AutoRefreshWarning;
            await model.CheckForUpdatesAsync();
            Assert.Equal(warning, model.AutoRefreshWarning);
        }
        finally
        {
            held?.Dispose();
        }
        File.WriteAllText(_path, Entry("recovered"));
        await model.CheckForUpdatesAsync();
        Assert.Contains("recovered", Assert.Single(model.Entries).Message);
        Assert.Empty(model.AutoRefreshWarning);
    }

    /// <summary>Automatic reads keep the loaded definition even when saved settings are renamed, deleted, or unreadable.</summary>
    /// <param name="mutation">The catalog change applied while watching.</param>
    [Theory]
    [InlineData("rename")]
    [InlineData("delete")]
    [InlineData("corrupt")]
    public async Task AutomaticReadsFreezeTheLoadedDefinition(string mutation)
    {
        using LogViewModel model = await Open();
        LogTemplate original = model.Snapshot!.Template;
        if (mutation == "rename") { _store.UpdateTemplate(original, original with { Name = "Renamed", Template = "edited " + original.Template }); }
        else if (mutation == "delete") { _store.DeleteTemplate(original); }
        else { File.WriteAllText(Path.Combine(_directory, "settings.json"), "{ invalid"); }
        byte[] settings = File.ReadAllBytes(Path.Combine(_directory, "settings.json"));
        File.AppendAllText(_path, Entry("automatic"));
        await model.CheckForUpdatesAsync();
        Assert.Equal(original, model.Snapshot!.Template);
        Assert.Equal(3, model.Entries.Length);
        Assert.Equal(settings, File.ReadAllBytes(Path.Combine(_directory, "settings.json")));
        await model.RefreshCommand.ExecuteAsync(null);
        if (mutation == "rename") { Assert.Equal("Renamed", model.Snapshot!.Template.Name); }
        else { Assert.NotEmpty(model.ErrorMessage); }
    }

    /// <summary>Disabling or closing during a read cancels only that automatic operation and suppresses ignored-token late results.</summary>
    /// <param name="stop">Whether to disable, dispose, or disable and re-enable before the late result arrives.</param>
    [Theory]
    [InlineData("disable")]
    [InlineData("dispose")]
    [InlineData("restart")]
    public async Task StoppingSuppressesLateResults(string stop)
    {
        var pending = new TaskCompletionSource<LogSnapshot>();
        var started = new TaskCompletionSource();
        int reads = 0;
        CancellationToken token = default;
        using var model = new LogViewModel((request, cancellation) =>
        {
            if (++reads == 1) { return _loader.LoadAsync(request, cancellation); }
            token = cancellation;
            started.SetResult();
            return pending.Task;
        }, _store, Mock.Of<ILogger>());
        await model.LoadAsync(Request());
        LogSnapshot original = model.Snapshot!;
        model.AutoRefreshEnabled = true;
        File.AppendAllText(_path, Entry("new"));
        Task automatic = model.CheckForUpdatesAsync();
        await started.Task;
        await model.CheckForUpdatesAsync();
        Assert.False(await model.LoadAsync(Request()));
        Assert.Equal(2, reads);
        if (stop == "dispose") { model.Dispose(); }
        else { model.AutoRefreshEnabled = false; }
        Assert.True(token.IsCancellationRequested);
        if (stop == "restart") { model.AutoRefreshEnabled = true; }
        pending.SetResult(await _loader.LoadAsync(Request()));
        await automatic;
        Assert.Same(original, model.Snapshot);
        Assert.Empty(model.AutoRefreshWarning);
        Assert.False(model.IsBusy);
        Assert.False(model.IsAutoRefreshing);
    }

    /// <summary>An automatic check skips a pending manual read instead of overlapping it or replacing its definition.</summary>
    [Fact]
    public async Task PendingManualRefreshExcludesAutomaticReads()
    {
        int reads = 0;
        var pending = new TaskCompletionSource<LogSnapshot>();
        using var model = new LogViewModel((request, token) => ++reads == 1 ? _loader.LoadAsync(request, token) : pending.Task,
            _store, Mock.Of<ILogger>());
        await model.LoadAsync(Request());
        model.AutoRefreshEnabled = true;
        File.AppendAllText(_path, Entry("new content"));
        Task manual = model.RefreshCommand.ExecuteAsync(null);
        await model.CheckForUpdatesAsync();
        Assert.Equal(2, reads);
        Assert.False(model.IsAutoRefreshing);
        pending.SetResult(await _loader.LoadAsync(Request()));
        await manual;
        Assert.Equal(3, model.Entries.Length);
        Assert.Empty(model.AutoRefreshWarning);
    }

    /// <summary>Explicit temporary choices remain temporary during automatic reads and never touch unavailable settings.</summary>
    [Fact]
    public async Task TemporaryAutomaticReadsDoNotWriteSettings()
    {
        File.WriteAllText(Path.Combine(_directory, "settings.json"), "{ invalid");
        using var model = new LogViewModel(_loader.LoadAsync, _store, Mock.Of<ILogger>());
        await model.LoadAsync(Request() with { IsTemporary = true });
        model.AutoRefreshEnabled = true;
        File.AppendAllText(_path, Entry("temporary automatic"));
        await model.CheckForUpdatesAsync();
        Assert.True(model.Snapshot!.UsesTemporaryTemplate);
        Assert.Equal(3, model.Entries.Length);
        Assert.Equal("{ invalid", File.ReadAllText(Path.Combine(_directory, "settings.json")));
    }

    private async Task<LogViewModel> Open()
    {
        var model = new LogViewModel(_loader.LoadAsync, _store, Mock.Of<ILogger>());
        await model.LoadAsync(Request());
        model.AutoRefreshEnabled = true;
        return model;
    }

    private LogOpenRequest Request() => new(_path, CompiledLogTemplate.Compile(ViewerSettings.Defaults.Templates[1]));
    private static string Entry(string message) => $"[2026/12/02 01:02:03 Information] : Example.Source : {message}\n";

    /// <summary>Removes only temporary logs/settings owned by this fixture.</summary>
    public void Dispose() => Directory.Delete(_directory, true);
}
