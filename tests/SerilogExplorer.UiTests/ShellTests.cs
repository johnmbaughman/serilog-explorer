using System.Diagnostics;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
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

    [Fact]
    public void ViewerOpensInspectsRefreshesAndRecoversFromLoadFailures()
    {
        RunScenario(nameof(ViewerOpensInspectsRefreshesAndRecoversFromLoadFailures), false, (application, automation, window) =>
        {
            var path = Path.Combine(applicationDirectory, "viewer.log");
            var text = "legacy preamble\n"
                + "[2026/12/02 01:02:03 Error] : Example.Source : First message\n continuation\n"
                + "System.InvalidOperationException: Failure details\n   at Example.Method()\n\n[2026/broken]\n"
                + Entry("Second message");
            File.WriteAllText(path, text);

            OpenFile(application, automation, window, path);
            WaitForStatus(window, "Entries: 2 | Warnings: 2");
            Assert.Equal(path, FindElement(window, "CurrentFilePath").Name);
            Assert.Contains("Failure details", FindElement(window, "EntryMessage").AsTextBox().Text);
            FindElement(window, "RawEntryTab").AsTabItem().Select();
            Assert.Contains("[2026/12/02 01:02:03 Error]", FindElement(window, "RawEntryText").AsTextBox().Text);
            Assert.Contains("[2026/broken]", FindElement(window, "RawEntryText").AsTextBox().Text);
            FindElement(window, "UnrecognizedTab").AsTabItem().Select();
            Assert.Contains("legacy preamble", FindElement(window, "UnrecognizedText").AsTextBox().Text);
            FindElement(window, "WarningsTab").AsTabItem().Select();
            Assert.Contains(FindElement(window, "WarningsList").FindAllDescendants(),
                element => element.Properties.Name.ValueOrDefault == "MalformedHeader");
            FindElement(window, "EntryDetailsTab").AsTabItem().Select();
            FindElement(window, "EntriesGrid").AsGrid().Rows[1].Select();
            Retry.WhileFalse(() => FindElement(window, "EntryMessage").AsTextBox().Text.Contains("Second message"),
                timeout: TimeSpan.FromSeconds(5), throwOnTimeout: true);

            OpenFile(application, automation, window, path: null);
            WaitForStatus(window, "Entries: 2 | Warnings: 2");
            Assert.Contains("Second message", FindElement(window, "EntryMessage").AsTextBox().Text);
            File.AppendAllText(path, Entry("Third message"));
            FindElement(window, "RefreshLogFile").AsButton().Invoke();
            WaitForStatus(window, "Entries: 3 | Warnings: 2");

            File.Delete(path);
            FindElement(window, "RefreshLogFile").AsButton().Invoke();
            WaitForError(window);
            WaitForStatus(window, "Entries: 3 | Warnings: 2");
            Assert.Equal(path, FindElement(window, "CurrentFilePath").Name);
            Assert.Contains("First message", FindElement(window, "EntryMessage").AsTextBox().Text);

            var invalid = Path.Combine(applicationDirectory, "invalid.log");
            File.WriteAllBytes(invalid, [0xC3, 0x28]);
            OpenFile(application, automation, window, invalid);
            WaitForError(window);
            Assert.Equal(path, FindElement(window, "CurrentFilePath").Name);
            Assert.Contains("invalid.log", FindElement(window, "LoadError").Name);

            File.WriteAllText(path, Entry("Recovered after failure"));
            FindElement(window, "RefreshLogFile").AsButton().Invoke();
            WaitForStatus(window, "Entries: 1 | Warnings: 0");
            Assert.Null(window.FindFirstDescendant(cf => cf.ByAutomationId("LoadError")));
            Assert.Contains("Recovered after failure", FindElement(window, "EntryMessage").AsTextBox().Text);
        });
    }

    [Fact]
    public void EmptyAndUnrecognizedFilesRemainInspectable()
    {
        RunScenario(nameof(EmptyAndUnrecognizedFilesRemainInspectable), false, (application, automation, window) =>
        {
            var path = Path.Combine(applicationDirectory, "empty.log");
            File.WriteAllText(path, "");
            OpenFile(application, automation, window, path);
            WaitForStatus(window, "Entries: 0 | Warnings: 0");
            Assert.Equal("This file is empty.", FindElement(window, "EmptyStateDescription").Name);

            File.WriteAllText(path, "Unsupported but retained text");
            FindElement(window, "RefreshLogFile").AsButton().Invoke();
            WaitForStatus(window, "Entries: 0 | Warnings: 1");
            Assert.Contains("No supported entries", FindElement(window, "EmptyStateDescription").Name);
            FindElement(window, "UnrecognizedTab").AsTabItem().Select();
            Assert.Equal("Unsupported but retained text", FindElement(window, "UnrecognizedText").AsTextBox().Text);
        });
    }

    [Fact]
    public void FewMegabyteFileUsesVirtualizedGridAndRemainsInteractive()
    {
        RunScenario(nameof(FewMegabyteFileUsesVirtualizedGridAndRemainsInteractive), false, (application, automation, window) =>
        {
            const int count = 3000;
            var path = Path.Combine(applicationDirectory, "large.log");
            File.WriteAllText(path, string.Concat(Enumerable.Range(0, count).Select(index => Entry($"Entry {index} " + new string('x', 700)))));
            OpenFile(application, automation, window, path);
            WaitForStatus(window, $"Entries: {count:N0} | Warnings: 0");
            var grid = FindElement(window, "EntriesGrid");
            Assert.Equal(count, grid.Patterns.Grid.Pattern.RowCount.Value);
            Assert.InRange(grid.FindAllChildren(cf => cf.ByControlType(ControlType.DataItem)).Length, 1, 100);
            OpenFile(application, automation, window, path: null);
            WaitForStatus(window, $"Entries: {count:N0} | Warnings: 0");
        });
    }

    private static string Entry(string message)
        => $"[2026/12/02 01:02:03 Information] : Example.Source : {message} \n\n";

    [Fact]
    public void ViewerCanReadAndRefreshItsOwnActiveDiagnosticLog()
    {
        RunScenario(nameof(ViewerCanReadAndRefreshItsOwnActiveDiagnosticLog), false, (application, automation, window) =>
        {
            var logs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SerilogExplorer", "logs");
            var path = Directory.GetFiles(logs, "SerilogExplorer-*.log").OrderByDescending(File.GetLastWriteTimeUtc).First();
            OpenFile(application, automation, window, path);
            Retry.WhileFalse(() => FindElement(window, "CurrentFilePath").Name == path
                && !FindElement(window, "ViewerStatus").Name.StartsWith("Loading", StringComparison.Ordinal),
                timeout: TimeSpan.FromSeconds(15), throwOnTimeout: true);
            var grid = FindElement(window, "EntriesGrid");
            var count = grid.Patterns.Grid.Pattern.RowCount.Value;
            Assert.True(count > 0);
            FindElement(window, "RawEntryTab").AsTabItem().Select();
            Assert.Contains("SerilogExplorer.App", FindElement(window, "RawEntryText").AsTextBox().Text);

            FindElement(window, "RefreshLogFile").AsButton().Invoke();
            Retry.WhileFalse(() => grid.Patterns.Grid.Pattern.RowCount.Value > count
                && !FindElement(window, "ViewerStatus").Name.StartsWith("Loading", StringComparison.Ordinal),
                timeout: TimeSpan.FromSeconds(15), throwOnTimeout: true);
            Assert.Equal(path, FindElement(window, "CurrentFilePath").Name);
        });
    }

    private static void OpenFile(Application application, UIA3Automation automation, Window window, string? path)
    {
        FindElement(window, "OpenLogFile").AsButton().Invoke();
        // Native dialog creation can transiently time out in the UIA provider.
        // Retry the lookup; never treat a provider failure as a closed dialog.
        var dialog = Retry.WhileNull(FindDialog,
            timeout: TimeSpan.FromSeconds(30), ignoreException: true, throwOnTimeout: true).Result!;
        if (path is null)
        {
            dialog.Patterns.Window.Pattern.Close();
            WaitForDialogClose();
            return;
        }

        var filename = FindElement(dialog, "1148");
        var edit = filename.ControlType == ControlType.Edit ? filename
            : filename.FindFirstDescendant(cf => cf.ByControlType(ControlType.Edit));
        Assert.NotNull(edit);
        edit.AsTextBox().Text = path;
        Retry.WhileFalse(() => edit.AsTextBox().Text == path, timeout: TimeSpan.FromSeconds(10), throwOnTimeout: true);
        edit.Focus();
        Retry.WhileFalse(() => edit.Properties.HasKeyboardFocus.ValueOrDefault,
            timeout: TimeSpan.FromSeconds(5), throwOnTimeout: true);
        Keyboard.Type(VirtualKeyShort.RETURN);
        WaitForDialogClose();

        void WaitForDialogClose()
            => Retry.WhileTrue(() => FindDialog() is not null, timeout: TimeSpan.FromSeconds(30),
                ignoreException: true, throwOnTimeout: true);

        Window? FindDialog() => window.FindFirstChild(cf => cf.ByControlType(ControlType.Window)
            .And(cf.ByName("Open log file")))?.AsWindow()
            ?? application.GetAllTopLevelWindows(automation).FirstOrDefault(candidate => candidate.Title == "Open log file");
    }

    private static void WaitForStatus(Window window, string expected)
        => Retry.WhileFalse(() => FindElement(window, "ViewerStatus").Name == expected,
            timeout: TimeSpan.FromSeconds(15), throwOnTimeout: true);

    private static void WaitForError(Window window)
        => Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByAutomationId("LoadError")),
            timeout: TimeSpan.FromSeconds(10), throwOnTimeout: true);

    private void RunScenario(string scenario, bool malformedConfiguration,
        Action<Application, UIA3Automation, Window>? exercise = null)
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
                Assert.Contains("Open a log file", FindElement(window, "EmptyStateDescription").Name);
                Assert.True(FindElement(window, "OpenLogFile").IsEnabled);
                Assert.False(FindElement(window, "RefreshLogFile").IsEnabled);
                exercise?.Invoke(application, automation, window);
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
