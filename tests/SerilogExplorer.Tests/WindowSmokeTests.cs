using System.Runtime.ExceptionServices;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

public sealed class WindowSmokeTests
{
    [Fact]
    public void WindowLoadsThemeAndBindsViewModelAndRejectsMissingViewModel()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var app = new App();
            try
            {
                app.InitializeComponent();
                Assert.Throws<ArgumentNullException>(() => new MainWindow(null!));

                var viewModel = new MainViewModel();
                var window = new MainWindow(viewModel);
                try
                {
                    window.Show();
                    Assert.Same(viewModel, window.DataContext);
                    Assert.Equal(viewModel.Title, window.Title);
                    Assert.NotNull(window.Style);
                    Assert.NotNull(window.FindResource("MaterialDesignWindow"));
                }
                finally
                {
                    window.Close();
                }
            }
            catch (Exception exception)
            {
                failure = exception;
            }
            finally
            {
                app.Shutdown();
            }
        }) { IsBackground = true };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "WPF window smoke test timed out.");
        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
