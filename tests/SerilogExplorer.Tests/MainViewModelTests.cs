using System.IO;
using Moq;
using Serilog;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Tests window tab ownership, independent reads, duplicate decisions, and shutdown.</summary>
public sealed partial class MainViewModelTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SerilogExplorer-workspace-" + Guid.NewGuid().ToString("N"));
    private readonly ViewerSettingsStore _store;

    /// <summary>Creates isolated real settings for workspace operations.</summary>
    public MainViewModelTests()
    {
        Directory.CreateDirectory(_directory);
        _store = new(Path.Combine(_directory, "settings.json"));
    }

    /// <summary>New files create independent default-filtered tabs and closing the last tab keeps Open available.</summary>
    [Fact]
    public async Task OpensIndependentTabsAndClosesToEmptyWorkspace()
    {
        LogOpenRequest request = Request("first.log");
        using MainViewModel model = Create(_ => request);
        Assert.True(model.IsEmpty);
        Assert.False(model.RefreshCommand.CanExecute(null));
        await model.OpenCommand.ExecuteAsync(null);
        LogViewModel first = model.SelectedTab!;
        first.SearchText = "missing";
        first.StartText = "invalid";
        request = Request("second.log", 0);
        await model.OpenCommand.ExecuteAsync(null);
        LogViewModel second = model.SelectedTab!;
        Assert.Equal(2, model.Tabs.Count);
        Assert.NotSame(first, second);
        Assert.Empty(second.SearchText);
        Assert.Empty(second.FilterError);
        Assert.Equal(request.Template.Definition, second.Snapshot!.Template);
        model.PreviousTabCommand.Execute(null);
        Assert.Same(first, model.SelectedTab);
        Assert.Equal("missing", first.SearchText);
        Assert.NotEmpty(first.FilterError);
        model.NextTabCommand.Execute(null);
        Assert.Same(second, model.SelectedTab);
        model.NextTabCommand.Execute(null);
        Assert.Same(first, model.SelectedTab);
        model.CloseCommand.Execute(null);
        Assert.Same(second, model.SelectedTab);
        model.CloseCommand.Execute(null);
        Assert.True(model.IsEmpty);
        Assert.Null(model.SelectedTab);
        Assert.True(model.OpenCommand.CanExecute(null));
        Assert.False(model.CloseCommand.CanExecute(null));
    }

    /// <summary>Switch and Cancel never read; another tab uses the existing choice despite a different picker template.</summary>
    /// <param name="choice">The explicit duplicate action.</param>
    [Theory]
    [InlineData(DuplicateFileChoice.Switch)]
    [InlineData(DuplicateFileChoice.Cancel)]
    [InlineData(DuplicateFileChoice.OpenAnother)]
    public async Task DuplicateActionsRespectExistingTemplateAndState(DuplicateFileChoice choice)
    {
        LogOpenRequest request = Request("same.log");
        int reads = 0;
        LogViewModel? target = null;
        using MainViewModel model = Create(_ => request, tab => { target = tab; return choice; }, (r, _) =>
        {
            reads++;
            return Task.FromResult(Snapshot(r));
        });
        await model.OpenCommand.ExecuteAsync(null);
        LogViewModel original = model.SelectedTab!;
        original.SearchText = "missing";
        request = Request("other.log");
        await model.OpenCommand.ExecuteAsync(null);
        LogViewModel other = model.SelectedTab!;
        request = Request("SAME.log", 0) with { FilePath = Path.Combine(_directory, ".", "SAME.log") };
        await model.OpenCommand.ExecuteAsync(null);
        Assert.Same(original, target);
        Assert.Equal("missing", original.SearchText);
        if (choice == DuplicateFileChoice.OpenAnother)
        {
            Assert.Equal(3, reads);
            Assert.Equal(3, model.Tabs.Count);
            Assert.NotSame(original, model.SelectedTab);
            Assert.Equal(original.Snapshot!.Template, model.SelectedTab!.Snapshot!.Template);
            Assert.Empty(model.SelectedTab.SearchText);
            Assert.NotEqual(original.TabTitle, model.SelectedTab.TabTitle);
        }
        else
        {
            Assert.Equal(2, reads);
            Assert.Equal(2, model.Tabs.Count);
            Assert.Same(choice == DuplicateFileChoice.Switch ? original : other, model.SelectedTab);
        }
    }

    /// <summary>Several matching tabs target the active match, otherwise the first matching tab.</summary>
    [Fact]
    public async Task DuplicateTargetIsDeterministic()
    {
        LogOpenRequest request = Request("same.log");
        LogViewModel? target = null;
        using MainViewModel model = Create(_ => request, tab => { target = tab; return DuplicateFileChoice.OpenAnother; });
        await model.OpenCommand.ExecuteAsync(null);
        LogViewModel first = model.SelectedTab!;
        await model.OpenCommand.ExecuteAsync(null);
        LogViewModel second = model.SelectedTab!;
        await model.OpenCommand.ExecuteAsync(null);
        Assert.Same(second, target);
        request = Request("other.log");
        await model.OpenCommand.ExecuteAsync(null);
        request = Request("same.log");
        await model.OpenCommand.ExecuteAsync(null);
        Assert.Same(first, target);
    }

    /// <summary>Independent pending opens complete in either order; repeated pending paths cannot race into duplicates.</summary>
    [Fact]
    public async Task IndependentOpensAndPendingDuplicateGuard()
    {
        LogOpenRequest request = Request("first.log");
        var first = new TaskCompletionSource<LogSnapshot>();
        var second = new TaskCompletionSource<LogSnapshot>();
        int reads = 0;
        using MainViewModel model = Create(_ => request, load: (r, _) => { reads++; return reads == 1 ? first.Task : second.Task; });
        Task openFirst = model.OpenCommand.ExecuteAsync(null);
        await model.OpenCommand.ExecuteAsync(null);
        Assert.Contains("already being opened", model.ErrorMessage);
        Assert.Equal(1, reads);
        request = Request("second.log");
        Task openSecond = model.OpenCommand.ExecuteAsync(null);
        Assert.Equal(2, model.PendingOpenCount);
        second.SetResult(Snapshot(request));
        await openSecond;
        Assert.Equal("second.log", Path.GetFileName(model.SelectedTab!.CurrentFilePath));
        first.SetResult(Snapshot(Request("first.log")));
        await openFirst;
        Assert.Equal(2, model.Tabs.Count);
        Assert.Equal(0, model.PendingOpenCount);
    }

    /// <summary>Refreshing two tabs concurrently captures each original target and closing one cancels only its read.</summary>
    [Fact]
    public async Task RefreshTargetsRemainIndependentAndCloseSuppressesLateResults()
    {
        LogOpenRequest request = Request("first.log");
        bool refresh = false;
        var pending = new Dictionary<string, TaskCompletionSource<LogSnapshot>>();
        var tokens = new Dictionary<string, CancellationToken>();
        using MainViewModel model = Create(_ => request, load: (r, token) =>
        {
            if (!refresh) { return Task.FromResult(Snapshot(r)); }
            pending[r.FilePath] = new();
            tokens[r.FilePath] = token;
            return pending[r.FilePath].Task;
        });
        await model.OpenCommand.ExecuteAsync(null);
        LogViewModel first = model.SelectedTab!;
        request = Request("second.log");
        await model.OpenCommand.ExecuteAsync(null);
        LogViewModel second = model.SelectedTab!;
        refresh = true;
        model.SelectedTab = first;
        Task readFirst = model.RefreshCommand.ExecuteAsync(null);
        model.SelectedTab = second;
        Assert.True(model.RefreshCommand.CanExecute(null));
        Task readSecond = model.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(2, pending.Count);
        LogSnapshot before = first.Snapshot!;
        model.CloseTab(first);
        Assert.True(tokens[first.CurrentFilePath].IsCancellationRequested);
        Assert.False(tokens[second.CurrentFilePath].IsCancellationRequested);
        pending[first.CurrentFilePath].SetResult(Snapshot(Request("first.log")));
        await readFirst;
        Assert.Same(before, first.Snapshot);
        pending[second.CurrentFilePath].SetResult(Snapshot(request));
        await readSecond;
        Assert.Same(second, model.SelectedTab);
        Assert.False(second.IsBusy);
        Assert.True(model.RefreshCommand.CanExecute(null));
    }

    /// <summary>Shutdown cancels pending opens and prevents durable tabs or history from late results.</summary>
    [Fact]
    public async Task ShutdownCancelsPendingOpen()
    {
        var pending = new TaskCompletionSource<LogSnapshot>();
        CancellationToken token = default;
        var model = Create(_ => Request("first.log"), load: (_, cancellation) => { token = cancellation; return pending.Task; });
        Task operation = model.OpenCommand.ExecuteAsync(null);
        model.Dispose();
        model.Dispose();
        Assert.True(token.IsCancellationRequested);
        pending.SetResult(Snapshot(Request("first.log")));
        await operation;
        Assert.Empty(model.Tabs);
        Assert.Empty(_store.LoadOrCreate().History.Files);
        Assert.Equal(0, model.PendingOpenCount);
        Assert.False(model.OpenCommand.CanExecute(null));
    }

    /// <summary>Failed Open, canceled selection, and picker exceptions retain the active tab and its filters.</summary>
    [Fact]
    public async Task OpenFailuresAndCancelPreserveWorkspace()
    {
        LogOpenRequest? request = Request("first.log");
        bool pickerFails = false;
        bool readFails = false;
        using MainViewModel model = Create(_ => pickerFails ? throw new IOException("Picker failed") : request,
            load: (r, _) => readFails ? throw new IOException("Read failed") : Task.FromResult(Snapshot(r)));
        await model.OpenCommand.ExecuteAsync(null);
        LogViewModel original = model.SelectedTab!;
        original.SearchText = "missing";
        readFails = true;
        request = Request("missing.log");
        await model.OpenCommand.ExecuteAsync(null);
        Assert.Contains("Read failed", model.ErrorMessage);
        string error = model.ErrorMessage;
        request = null;
        await model.OpenCommand.ExecuteAsync(null);
        Assert.Equal(error, model.ErrorMessage);
        pickerFails = true;
        await model.OpenCommand.ExecuteAsync(null);
        Assert.Contains("Picker failed", model.ErrorMessage);
        Assert.Same(original, Assert.Single(model.Tabs));
        Assert.Same(original, model.SelectedTab);
        Assert.Equal("missing", original.SearchText);
        Assert.True(model.OpenCommand.CanExecute(null));
    }

    /// <summary>A duplicate resolves saved edits and renames; deletion fails without disturbing either existing tab.</summary>
    [Fact]
    public async Task DuplicateUsesCurrentCatalogAndPreservesTabsOnDeletedTemplate()
    {
        LogOpenRequest request = Request("first.log");
        using MainViewModel model = Create(_ => request, _ => DuplicateFileChoice.OpenAnother);
        await model.OpenCommand.ExecuteAsync(null);
        LogViewModel first = model.SelectedTab!;
        LogTemplate changed = request.Template.Definition with { Name = "Renamed", Template = "prefix " + request.Template.Definition.Template };
        _store.UpdateTemplate(request.Template.Definition, changed);
        await model.OpenCommand.ExecuteAsync(null);
        Assert.Equal(changed, model.SelectedTab!.Snapshot!.Template);
        Assert.Equal(request.Template.Definition, first.Snapshot!.Template);
        _store.DeleteTemplate(changed);
        await model.OpenCommand.ExecuteAsync(null);
        Assert.Equal(2, model.Tabs.Count);
        Assert.Contains("deleted", model.ErrorMessage);
    }

    /// <summary>Explicit temporary duplicates retain their provenance and never write unavailable settings.</summary>
    [Fact]
    public async Task TemporaryDuplicatesRemainTemporary()
    {
        LogOpenRequest request = Request("first.log") with { IsTemporary = true };
        File.WriteAllText(Path.Combine(_directory, "settings.json"), "{ invalid");
        using MainViewModel model = Create(_ => request, _ => DuplicateFileChoice.OpenAnother);
        await model.OpenCommand.ExecuteAsync(null);
        await model.OpenCommand.ExecuteAsync(null);
        Assert.Equal(2, model.Tabs.Count);
        Assert.All(model.Tabs, tab => Assert.True(tab.Snapshot!.UsesTemporaryTemplate));
        Assert.Equal("{ invalid", File.ReadAllText(Path.Combine(_directory, "settings.json")));
    }

    private MainViewModel Create(Func<LogSnapshot?, LogOpenRequest?> select,
        Func<LogViewModel, DuplicateFileChoice>? duplicate = null,
        Func<LogOpenRequest, CancellationToken, Task<LogSnapshot>>? load = null)
        => new(select, duplicate ?? (_ => DuplicateFileChoice.Cancel), load ?? ((r, _) => Task.FromResult(Snapshot(r))), _store, Mock.Of<ILogger>());

    private LogOpenRequest Request(string file, int template = 1)
        => new(Path.Combine(_directory, file), CompiledLogTemplate.Compile(ViewerSettings.Defaults.Templates[template]));

    private static LogSnapshot Snapshot(LogOpenRequest request)
    {
        string text = TemplatePreview.Render(request.Template);
        return new(request.FilePath, text.Length, text.Length, new LogParser(request.Template).Parse(text))
        {
            Template = request.Template.Definition,
            UsesTemporaryTemplate = request.IsTemporary
        };
    }

    /// <summary>Deletes settings created only by this fixture.</summary>
    public void Dispose() => Directory.Delete(_directory, true);
}
