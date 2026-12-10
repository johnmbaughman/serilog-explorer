using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Proves tab ownership at shared-catalog, failed-read, and shutdown boundaries.</summary>
public sealed partial class MainViewModelTests
{
    /// <summary>Shared edits apply only to the refreshed tab; deletion preserves each tab's last successful snapshot.</summary>
    [Fact]
    public async Task SharedCatalogChangesApplyIndependentlyOnNextRead()
    {
        LogOpenRequest request = Request("first.log", 0);
        using MainViewModel model = Create(_ => request);
        await model.OpenCommand.ExecuteAsync(null);
        LogViewModel first = model.SelectedTab!;
        request = Request("second.log", 0);
        await model.OpenCommand.ExecuteAsync(null);
        LogViewModel second = model.SelectedTab!;
        LogSnapshot originalSecond = second.Snapshot!;
        LogTemplate changed = request.Template.Definition with { Name = "Renamed shared", Template = "edited " + request.Template.Definition.Template };
        _store.UpdateTemplate(request.Template.Definition, changed);
        model.SelectedTab = first;
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(changed, first.Snapshot!.Template);
        Assert.Same(originalSecond, second.Snapshot);
        _store.DeleteTemplate(changed);
        model.SelectedTab = second;
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.Same(originalSecond, second.Snapshot);
        Assert.Contains("deleted", second.ErrorMessage);
        Assert.Empty(first.ErrorMessage);
        Assert.Equal(changed, first.Snapshot.Template);
    }

    /// <summary>A failed background refresh never replaces the newly selected tab or its operation feedback.</summary>
    [Fact]
    public async Task BackgroundRefreshFailureStaysWithItsOriginalTab()
    {
        LogOpenRequest request = Request("first.log");
        bool fail = false;
        var pending = new TaskCompletionSource<LogSnapshot>();
        using MainViewModel model = Create(_ => request, load: (r, _) => fail ? pending.Task : Task.FromResult(Snapshot(r)));
        await model.OpenCommand.ExecuteAsync(null);
        LogViewModel first = model.SelectedTab!;
        request = Request("second.log");
        await model.OpenCommand.ExecuteAsync(null);
        LogViewModel second = model.SelectedTab!;
        fail = true;
        model.SelectedTab = first;
        Task refresh = model.RefreshCommand.ExecuteAsync(null);
        model.SelectedTab = second;
        LogSnapshot before = second.Snapshot!;
        pending.SetException(new System.IO.IOException("Background read failed"));
        await refresh;
        Assert.Contains("Background read failed", first.ErrorMessage);
        Assert.Empty(second.ErrorMessage);
        Assert.Empty(model.ErrorMessage);
        Assert.Same(before, second.Snapshot);
        Assert.Same(second, model.SelectedTab);
        Assert.True(model.RefreshCommand.CanExecute(null));
    }

    /// <summary>Shutdown cancels loaded-tab refreshes and pending opens together, suppressing all late publication.</summary>
    [Fact]
    public async Task ShutdownCancelsAllOwnedReadLifetimes()
    {
        LogOpenRequest request = Request("first.log");
        bool pendingReads = false;
        var reads = new List<TaskCompletionSource<LogSnapshot>>();
        var tokens = new List<CancellationToken>();
        var model = Create(_ => request, load: (r, token) =>
        {
            if (!pendingReads)
            {
                return Task.FromResult(Snapshot(r));
            }
            var read = new TaskCompletionSource<LogSnapshot>();
            reads.Add(read);
            tokens.Add(token);
            return read.Task;
        });
        await model.OpenCommand.ExecuteAsync(null);
        LogSnapshot original = model.SelectedTab!.Snapshot!;
        pendingReads = true;
        Task refresh = model.RefreshCommand.ExecuteAsync(null);
        request = Request("new.log");
        Task open = model.OpenCommand.ExecuteAsync(null);
        model.Dispose();
        Assert.Equal(2, tokens.Count);
        Assert.All(tokens, token => Assert.True(token.IsCancellationRequested));
        reads[0].SetResult(Snapshot(Request("first.log")));
        reads[1].SetResult(Snapshot(request));
        await Task.WhenAll(refresh, open);
        Assert.Same(original, Assert.Single(model.Tabs).Snapshot);
        Assert.Equal(0, model.PendingOpenCount);
        Assert.Empty(model.ErrorMessage);
        Assert.Single(_store.LoadOrCreate().History.Files);
    }
}
