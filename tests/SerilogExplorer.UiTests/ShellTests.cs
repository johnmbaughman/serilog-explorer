using System.Diagnostics;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.UIA3;
using Xunit.Abstractions;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace SerilogExplorer.UiTests;

[Trait("Category", "UI")]
public sealed class ShellTests(ITestOutputHelper output) : IDisposable
{
    private readonly string applicationDirectory = Path.Combine(
        Path.GetTempPath(), "SerilogExplorer.UiTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void ShellDisplaysInitialStateAndClosesNormally()
    {
        RunScenario(nameof(ShellDisplaysInitialStateAndClosesNormally), malformedConfiguration: false);
    }

    [Fact]
    public void MalformedConfigurationShowsErrorAndExitsWithFailure()
    {
        RunScenario(nameof(MalformedConfigurationShowsErrorAndExitsWithFailure), malformedConfiguration: true);
    }

    private void RunScenario(string scenario, bool malformedConfiguration)
    {
        var sourceDirectory = Path.Combine(AppContext.BaseDirectory, "AppUnderTest");
        Assert.True(File.Exists(Path.Combine(sourceDirectory, "SerilogExplorer.exe")),
            "Build the UI test project before running it; AppUnderTest must contain the application.");

        foreach (var sourceFile in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(applicationDirectory, Path.GetRelativePath(sourceDirectory, sourceFile));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(sourceFile, destination);
        }

        if (malformedConfiguration)
        {
            File.WriteAllText(Path.Combine(applicationDirectory, "appsettings.json"), "{ invalid json");
        }

        var artifactDirectory = Path.Combine(AppContext.BaseDirectory, "artifacts", "ui-tests",
            scenario + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(artifactDirectory);
        output.WriteLine("UI artifacts: " + artifactDirectory);

        using var automation = new UIA3Automation();
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(applicationDirectory, "SerilogExplorer.exe"))
        {
            WorkingDirectory = applicationDirectory,
            UseShellExecute = false
        });
        Assert.NotNull(process);
        // FlaUI refreshes and disposes its Process object while finding a window.
        // Keep the original launch handle separate for exit status and cleanup.
        using var application = new Application(process.Id);
        Window? window = null;
        try
        {
            window = application.GetMainWindow(automation, TimeSpan.FromSeconds(15));
            Assert.NotNull(window);

            if (malformedConfiguration)
            {
                Assert.Equal("Startup failed", window.Title);
                Assert.Contains(window.FindAllDescendants(), element => element.Name.Contains("could not start", StringComparison.Ordinal));
                SaveDiagnostics(window, artifactDirectory);
                var dismissButton = window.FindFirstDescendant(cf => cf.ByControlType(ControlType.Button));
                Assert.NotNull(dismissButton);
                dismissButton.AsButton().Invoke();
            }
            else
            {
                Assert.Equal("Serilog Explorer", window.Title);
                Assert.Equal("Serilog Explorer", FindElement(window, "ApplicationHeading").Name);
                Assert.Equal("No log file loaded", FindElement(window, "ViewerStatus").Name);
                Assert.Contains("File loading and browsing", FindElement(window, "EmptyStateDescription").Name);
                SaveDiagnostics(window, artifactDirectory);
                window.Close();
            }

            Assert.True(process.WaitForExit(10000), "The application did not exit after closing its window.");
            Assert.Equal(malformedConfiguration ? 1 : 0, process.ExitCode);
            File.WriteAllText(Path.Combine(artifactDirectory, "result.txt"), $"Passed. Exit code: {process.ExitCode}");
        }
        catch (Exception exception)
        {
            File.WriteAllText(Path.Combine(artifactDirectory, "failure.txt"), exception.ToString());
            if (window is not null && !process.HasExited)
            {
                SaveDiagnostics(window, artifactDirectory);
            }

            throw;
        }
        finally
        {
            // Terminate only the process launched by this test if the scenario
            // failed before it could close normally. Other instances are untouched.
            if (!process.HasExited)
            {
                process.Kill();
                Assert.True(process.WaitForExit(5000), "The test application could not be cleaned up.");
            }
        }
    }

    private static AutomationElement FindElement(Window window, string automationId)
    {
        var result = Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByAutomationId(automationId)),
            timeout: TimeSpan.FromSeconds(5), throwOnTimeout: true);
        return Assert.IsAssignableFrom<AutomationElement>(result.Result);
    }

    private void SaveDiagnostics(Window window, string directory)
    {
        try
        {
            File.WriteAllLines(Path.Combine(directory, "automation.txt"),
                new AutomationElement[] { window }.Concat(window.FindAllDescendants())
                    .Select(element => $"{element.Properties.ControlType.ValueOrDefault} | id={element.Properties.AutomationId.ValueOrDefault} | name={element.Properties.Name.ValueOrDefault}"));
        }
        catch (Exception exception)
        {
            output.WriteLine("Automation diagnostics unavailable: " + exception.Message);
        }

        try
        {
            window.SetForeground();
            Wait.UntilResponsive(window, TimeSpan.FromSeconds(3));
            // Allow foreground activation and desktop composition to settle for
            // the screenshot; test assertions use bounded UI Automation retries.
            Wait.UntilInputIsProcessed(TimeSpan.FromMilliseconds(300));
            using var capture = Capture.Element(window);
            capture.ToFile(Path.Combine(directory, "window.png"));
        }
        catch (Exception exception)
        {
            output.WriteLine("Screenshot unavailable: " + exception.Message);
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(applicationDirectory))
        {
            Directory.Delete(applicationDirectory, recursive: true);
        }
    }
}
