using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public void InitialStateIdentifiesApplicationAndDoesNotClaimAFileIsLoaded()
    {
        var viewModel = new MainViewModel();

        Assert.Equal("Serilog Explorer", viewModel.Title);
        Assert.Equal("No log file loaded", viewModel.Status);
    }
}
