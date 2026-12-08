using System.Diagnostics;
using System.Text.Json;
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

/// <summary>Tests real-process WPF workflows through FlaUI on an interactive desktop.</summary>
/// <param name="output">Receives per-scenario artifact paths and diagnostic messages.</param>
[Trait("Category", "UI")]
public sealed partial class ShellTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _applicationDirectory = Path.Combine(
        Path.GetTempPath(), "SerilogExplorer.UiTests", Guid.NewGuid().ToString("N"));

    /// <summary>Verifies: shell displays initial state and closes normally.</summary>
    [Fact]
    public void ShellDisplaysInitialStateAndClosesNormally()
    {
        RunScenario(nameof(ShellDisplaysInitialStateAndClosesNormally), false, (_, _, _) =>
        {
            using JsonDocument settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(_applicationDirectory, "viewer-settings.json")));
            Assert.Equal(2, settings.RootElement.GetProperty("templates").GetArrayLength());
            Assert.Empty(settings.RootElement.GetProperty("history").GetProperty("files").EnumerateArray());
        });
    }

    /// <summary>Verifies: corrupt viewer settings warn and keep viewer usable.</summary>
    [Fact]
    public void CorruptViewerSettingsWarnAndKeepViewerUsable()
    {
        RunScenario(nameof(CorruptViewerSettingsWarnAndKeepViewerUsable), false, (application, automation, window) =>
        {
            Assert.Equal("{ invalid settings", File.ReadAllText(Path.Combine(_applicationDirectory, "viewer-settings.json")));
            string logPath = Path.Combine(_applicationDirectory, "recovery.log");
            File.WriteAllText(logPath, Entry("Settings failure did not disable viewing"));
            OpenFile(application, automation, window, logPath);
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
        }, malformedSettings: true);
    }

    /// <summary>Verifies: malformed configuration shows error and exits with failure.</summary>
    [Fact]
    public void MalformedConfigurationShowsErrorAndExitsWithFailure()
    {
        RunScenario(nameof(MalformedConfigurationShowsErrorAndExitsWithFailure), malformedConfiguration: true);
    }

    /// <summary>Verifies: viewer opens inspects refreshes and recovers from load failures.</summary>
    [Fact]
    public void ViewerOpensInspectsRefreshesAndRecoversFromLoadFailures()
    {
        RunScenario(nameof(ViewerOpensInspectsRefreshesAndRecoversFromLoadFailures), false, (application, automation, window) =>
        {
            string path = Path.Combine(_applicationDirectory, "viewer.log");
            string text = "legacy preamble\n"
                + "[2026/12/02 01:02:03 Error] : Example.Source : First message\n continuation\n"
                + "System.InvalidOperationException: Failure details\n   at Example.Method()\n\n[2026/broken]\n"
                + Entry("Second message");
            File.WriteAllText(path, text);

            OpenFile(application, automation, window, path);
            WaitForStatus(window, "Entries: 2 / 2 | Warnings: 2");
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
            WaitForStatus(window, "Entries: 2 / 2 | Warnings: 2");
            Assert.Contains("Second message", FindElement(window, "EntryMessage").AsTextBox().Text);
            File.AppendAllText(path, Entry("Third message"));
            FindElement(window, "RefreshLogFile").AsButton().Invoke();
            WaitForStatus(window, "Entries: 3 / 3 | Warnings: 2");

            File.Delete(path);
            FindElement(window, "RefreshLogFile").AsButton().Invoke();
            WaitForError(window);
            WaitForStatus(window, "Entries: 3 / 3 | Warnings: 2");
            Assert.Equal(path, FindElement(window, "CurrentFilePath").Name);
            Assert.Contains("First message", FindElement(window, "EntryMessage").AsTextBox().Text);

            string invalid = Path.Combine(_applicationDirectory, "invalid.log");
            File.WriteAllBytes(invalid, [0xC3, 0x28]);
            OpenFile(application, automation, window, invalid);
            WaitForError(window);
            Assert.Equal(path, FindElement(window, "CurrentFilePath").Name);
            Assert.Contains("invalid.log", FindElement(window, "LoadError").Name);

            File.WriteAllText(path, Entry("Recovered after failure"));
            FindElement(window, "RefreshLogFile").AsButton().Invoke();
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            Assert.Null(window.FindFirstDescendant(cf => cf.ByAutomationId("LoadError")));
            Assert.Contains("Recovered after failure", FindElement(window, "EntryMessage").AsTextBox().Text);
        });
    }

    /// <summary>Verifies: empty and unrecognized files remain inspectable.</summary>
    [Fact]
    public void EmptyAndUnrecognizedFilesRemainInspectable()
    {
        RunScenario(nameof(EmptyAndUnrecognizedFilesRemainInspectable), false, (application, automation, window) =>
        {
            string path = Path.Combine(_applicationDirectory, "empty.log");
            File.WriteAllText(path, "");
            OpenFile(application, automation, window, path);
            WaitForStatus(window, "Entries: 0 / 0 | Warnings: 0");
            Assert.Equal("This file is empty.", FindElement(window, "EmptyStateDescription").Name);

            File.WriteAllText(path, "Unsupported but retained text");
            FindElement(window, "RefreshLogFile").AsButton().Invoke();
            WaitForStatus(window, "Entries: 0 / 0 | Warnings: 1");
            Assert.Contains("No supported entries", FindElement(window, "EmptyStateDescription").Name);
            FindElement(window, "UnrecognizedTab").AsTabItem().Select();
            Assert.Equal("Unsupported but retained text", FindElement(window, "UnrecognizedText").AsTextBox().Text);
        });
    }

    /// <summary>Verifies: few megabyte file uses virtualized grid and remains interactive.</summary>
    [Fact]
    public void FewMegabyteFileUsesVirtualizedGridAndRemainsInteractive()
    {
        RunScenario(nameof(FewMegabyteFileUsesVirtualizedGridAndRemainsInteractive), false, (application, automation, window) =>
        {
            const int count = 3000;
            string path = Path.Combine(_applicationDirectory, "large.log");
            File.WriteAllText(path, string.Concat(Enumerable.Range(0, count).Select(index => Entry($"Entry {index} " + new string('x', 700)))));
            OpenFile(application, automation, window, path);
            WaitForStatus(window, $"Entries: {count:N0} / {count:N0} | Warnings: 0");
            AutomationElement grid = FindElement(window, "EntriesGrid");
            Assert.Equal(count, grid.Patterns.Grid.Pattern.RowCount.Value);
            Assert.InRange(grid.FindAllChildren(cf => cf.ByControlType(ControlType.DataItem)).Length, 1, 100);
            FindElement(window, "SearchText").AsTextBox().Text = "Entry 2999 ";
            WaitForStatus(window, $"Entries: 1 / {count:N0} | Warnings: 0");
            Assert.Equal(1, grid.Patterns.Grid.Pattern.RowCount.Value);
            FindElement(window, "ClearFilters").AsButton().Invoke();
            WaitForStatus(window, $"Entries: {count:N0} / {count:N0} | Warnings: 0");
            GridCell firstCell = grid.AsGrid().Rows[0].Cells[0];
            firstCell.Focus();
            Retry.WhileFalse(() => firstCell.Properties.HasKeyboardFocus.ValueOrDefault,
                timeout: TimeSpan.FromSeconds(5), throwOnTimeout: true);
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.HOME);
            Retry.WhileFalse(() => FindElement(window, "EntryMessage").AsTextBox().Text.StartsWith("Entry 0 ", StringComparison.Ordinal),
                timeout: TimeSpan.FromSeconds(10), throwOnTimeout: true);
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.END);
            Retry.WhileFalse(() => FindElement(window, "EntryMessage").AsTextBox().Text.StartsWith("Entry 2999 ", StringComparison.Ordinal),
                timeout: TimeSpan.FromSeconds(10), throwOnTimeout: true);
            Assert.InRange(grid.FindAllChildren(cf => cf.ByControlType(ControlType.DataItem)).Length, 1, 100);
            OpenFile(application, automation, window, path: null);
            WaitForStatus(window, $"Entries: {count:N0} / {count:N0} | Warnings: 0");
        });
    }

    private static string Entry(string message)
        => $"[2026/12/02 01:02:03 Information] : Example.Source : {message} \n\n";

    private const string FilterFixture = "legacy prefix\n"
        + "[2026/12/02 10:00:03 Error] : Service.API : error alpha\nSystem.Exception: NEEDLE\n   at Demo.Method()\n\n"
        + "[2026/12/02 10:00:02 Information] : Service.API : info alpha [.*]\n\n"
        + "[2026/12/02 10:00:01 Warning] : Worker.Beta : beta\n\n"
        + "[2026/12/02 10:00:02 Debug] : Worker : alpha debug\n\n";

    /// <summary>Verifies: filters combine preserve selection and keep warnings inspectable.</summary>
    [Fact]
    public void FiltersCombinePreserveSelectionAndKeepWarningsInspectable()
    {
        RunScenario(nameof(FiltersCombinePreserveSelectionAndKeepWarningsInspectable), false, (application, automation, window) =>
        {
            string path = Path.Combine(_applicationDirectory, "filters.log");
            File.WriteAllText(path, FilterFixture);
            OpenFile(application, automation, window, path);
            WaitForStatus(window, "Entries: 4 / 4 | Warnings: 1");
            FindElement(window, "EntriesGrid").AsGrid().Rows[1].Select();
            FindElement(window, "SearchText").AsTextBox().Text = "service.api";
            WaitForStatus(window, "Entries: 2 / 4 | Warnings: 1");
            Assert.Contains("info alpha", FindElement(window, "EntryMessage").AsTextBox().Text);

            foreach (string? level in new[] { "Verbose", "Debug", "Warning", "Fatal" })
            {
                FindElement(window, "Level" + level).AsCheckBox().IsChecked = false;
            }

            FindElement(window, "StartTime").AsTextBox().Text = "2026/12/02 10:00:02";
            FindElement(window, "EndTime").AsTextBox().Text = "2026/12/02 10:00:03";
            FindElement(window, "SearchText").AsTextBox().Text = "NEEDLE";
            WaitForStatus(window, "Entries: 1 / 4 | Warnings: 1");
            Assert.Contains("NEEDLE", FindElement(window, "EntryMessage").AsTextBox().Text);
            FindElement(window, "StartTime").AsTextBox().Text = "2026/12/02 10:00:03";
            WaitForStatus(window, "Entries: 1 / 4 | Warnings: 1");

            FindElement(window, "StartTime").AsTextBox().Text = "2026/12/02 10:00:04";
            Assert.Contains("earlier than or equal", FindElement(window, "FilterValidationError").Name);
            FindElement(window, "SearchText").AsTextBox().Text = "info";
            WaitForStatus(window, "Entries: 1 / 4 | Warnings: 1");
            Assert.Contains("NEEDLE", FindElement(window, "EntryMessage").AsTextBox().Text);
            FindElement(window, "StartTime").AsTextBox().Text = "2026/12/02 10:00:02";
            Retry.WhileFalse(() => FindElement(window, "EntryMessage").AsTextBox().Text.Contains("info alpha"),
                timeout: TimeSpan.FromSeconds(5), throwOnTimeout: true);
            Assert.Null(window.FindFirstDescendant(cf => cf.ByAutomationId("FilterValidationError")));
            FindElement(window, "SearchText").AsTextBox().Text = "[.*]";
            WaitForStatus(window, "Entries: 1 / 4 | Warnings: 1");

            FindElement(window, "ClearFilters").AsButton().Invoke();
            WaitForStatus(window, "Entries: 4 / 4 | Warnings: 1");
            Assert.Equal("", FindElement(window, "SearchText").AsTextBox().Text);
            Assert.Equal("", FindElement(window, "StartTime").AsTextBox().Text);
            Assert.Equal("", FindElement(window, "EndTime").AsTextBox().Text);
            foreach (string? level in new[] { "Verbose", "Debug", "Information", "Warning", "Error", "Fatal" })
            {
                Assert.True(FindElement(window, "Level" + level).AsCheckBox().IsChecked);
            }

            FindElement(window, "SearchText").AsTextBox().Text = "no matching entry";
            WaitForStatus(window, "Entries: 0 / 4 | Warnings: 1");
            Assert.Contains("No entries match", FindElement(window, "EmptyStateDescription").Name);
            Assert.Equal("", FindElement(window, "EntryMessage").AsTextBox().Text);
            FindElement(window, "WarningsTab").AsTabItem().Select();
            Assert.NotEmpty(FindElement(window, "WarningsList").FindAllChildren());
            FindElement(window, "UnrecognizedTab").AsTabItem().Select();
            Assert.Contains("legacy prefix", FindElement(window, "UnrecognizedText").AsTextBox().Text);
            FindElement(window, "ClearFilters").AsButton().Invoke();
            WaitForStatus(window, "Entries: 4 / 4 | Warnings: 1");
            foreach (string? level in new[] { "Verbose", "Debug", "Information", "Warning", "Error", "Fatal" })
            {
                FindElement(window, "Level" + level).AsCheckBox().IsChecked = false;
            }

            WaitForStatus(window, "Entries: 0 / 4 | Warnings: 1");
            Assert.Null(window.FindFirstDescendant(cf => cf.ByAutomationId("FilterValidationError")));
            FindElement(window, "ClearFilters").AsButton().Invoke();
            WaitForStatus(window, "Entries: 4 / 4 | Warnings: 1");
            FindElement(window, "EntryDetailsTab").AsTabItem().Select();
            FindElement(window, "SearchText").AsTextBox().Text = "alpha";
            WaitForStatus(window, "Entries: 3 / 4 | Warnings: 1");
        });
    }

    /// <summary>Verifies: invalid date input recovers and filters persist through refresh and read failure.</summary>
    [Fact]
    public void InvalidDateInputRecoversAndFiltersPersistThroughRefreshAndReadFailure()
    {
        RunScenario(nameof(InvalidDateInputRecoversAndFiltersPersistThroughRefreshAndReadFailure), false, (application, automation, window) =>
        {
            string path = Path.Combine(_applicationDirectory, "filter-refresh.log");
            File.WriteAllText(path, FilterFixture);
            OpenFile(application, automation, window, path);
            WaitForStatus(window, "Entries: 4 / 4 | Warnings: 1");
            FindElement(window, "SearchText").AsTextBox().Text = "NEEDLE";
            WaitForStatus(window, "Entries: 1 / 4 | Warnings: 1");
            FindElement(window, "EndTime").AsTextBox().Text = "2026/02/30 00:00:00";
            Assert.Contains("To must use", FindElement(window, "FilterValidationError").Name);

            File.AppendAllText(path, "[2026/12/02 10:00:03 Error] : New.Source : needle newer\n");
            FindElement(window, "RefreshLogFile").AsButton().Invoke();
            WaitForStatus(window, "Entries: 2 / 5 | Warnings: 1");
            Assert.NotNull(FindElement(window, "FilterValidationError"));
            FindElement(window, "EndTime").AsTextBox().Text = "2026/12/02 10:00:03";
            Retry.WhileTrue(() => window.FindFirstDescendant(cf => cf.ByAutomationId("FilterValidationError")) is not null,
                timeout: TimeSpan.FromSeconds(5), throwOnTimeout: true);
            WaitForStatus(window, "Entries: 2 / 5 | Warnings: 1");

            File.Delete(path);
            FindElement(window, "RefreshLogFile").AsButton().Invoke();
            WaitForError(window);
            WaitForStatus(window, "Entries: 2 / 5 | Warnings: 1");
            Assert.Equal("NEEDLE", FindElement(window, "SearchText").AsTextBox().Text);
            File.WriteAllText(path, Entry("recovered info"));
            FindElement(window, "RefreshLogFile").AsButton().Invoke();
            WaitForStatus(window, "Entries: 0 / 1 | Warnings: 0");
            Assert.Null(window.FindFirstDescendant(cf => cf.ByAutomationId("LoadError")));
            FindElement(window, "ClearFilters").AsButton().Invoke();
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
        });
    }

    /// <summary>Verifies: viewer can read and refresh its own active diagnostic log.</summary>
    [Fact]
    public void ViewerCanReadAndRefreshItsOwnActiveDiagnosticLog()
    {
        RunScenario(nameof(ViewerCanReadAndRefreshItsOwnActiveDiagnosticLog), false, (application, automation, window) =>
        {
            string logs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SerilogExplorer", "logs");
            string path = Directory.GetFiles(logs, "SerilogExplorer-*.log").OrderByDescending(File.GetLastWriteTimeUtc).First();
            OpenFile(application, automation, window, path);
            Retry.WhileFalse(() => FindElement(window, "CurrentFilePath").Name == path
                && !FindElement(window, "ViewerStatus").Name.StartsWith("Loading", StringComparison.Ordinal),
                timeout: TimeSpan.FromSeconds(15), throwOnTimeout: true);
            AutomationElement grid = FindElement(window, "EntriesGrid");
            int count = grid.Patterns.Grid.Pattern.RowCount.Value;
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

    /// <summary>Verifies: keyboard shortcuts navigation and minimum window remain usable.</summary>
    [Fact]
    public void KeyboardShortcutsNavigationAndMinimumWindowRemainUsable()
    {
        RunScenario(nameof(KeyboardShortcutsNavigationAndMinimumWindowRemainUsable), false, (application, automation, window) =>
        {
            string path = Path.Combine(_applicationDirectory, "keyboard.log");
            File.WriteAllText(path, Entry("first keyboard entry") + Entry("second keyboard entry"));
            OpenFile(application, automation, window, path, useKeyboardShortcut: true);
            WaitForStatus(window, "Entries: 2 / 2 | Warnings: 0");
            GridCell firstCell = FindElement(window, "EntriesGrid").AsGrid().Rows[0].Cells[0];
            firstCell.Focus();
            Retry.WhileFalse(() => firstCell.Properties.HasKeyboardFocus.ValueOrDefault,
                timeout: TimeSpan.FromSeconds(5), throwOnTimeout: true);
            Keyboard.Type(VirtualKeyShort.DOWN);
            Retry.WhileFalse(() => FindElement(window, "EntryMessage").AsTextBox().Text.Contains("second keyboard entry"),
                timeout: TimeSpan.FromSeconds(5), throwOnTimeout: true);

            File.AppendAllText(path, Entry("third keyboard entry"));
            Keyboard.Type(VirtualKeyShort.F5);
            WaitForStatus(window, "Entries: 3 / 3 | Warnings: 0");
            AutomationElement search = FindElement(window, "SearchText");
            search.Focus();
            Retry.WhileFalse(() => search.Properties.HasKeyboardFocus.ValueOrDefault,
                timeout: TimeSpan.FromSeconds(5), throwOnTimeout: true);
            Keyboard.Type(VirtualKeyShort.TAB);
            Retry.WhileFalse(() => FindElement(window, "StartTime").Properties.HasKeyboardFocus.ValueOrDefault,
                timeout: TimeSpan.FromSeconds(5), throwOnTimeout: true);
            AutomationElement? splitter = window.FindFirstDescendant(cf => cf.ByName("Resize entry list and details"));
            Assert.NotNull(splitter);
            splitter.Focus();
            Retry.WhileFalse(() => splitter.Properties.HasKeyboardFocus.ValueOrDefault,
                timeout: TimeSpan.FromSeconds(5), throwOnTimeout: true);
            int originalGridHeight = FindElement(window, "EntriesGrid").BoundingRectangle.Height;
            Keyboard.Type(VirtualKeyShort.UP);
            Retry.WhileFalse(() => FindElement(window, "EntriesGrid").BoundingRectangle.Height != originalGridHeight,
                timeout: TimeSpan.FromSeconds(5), throwOnTimeout: true);
            System.Drawing.Rectangle initialBounds = window.BoundingRectangle;
            double minimumWidth = initialBounds.Width * 760.0 / 1200;
            double minimumHeight = initialBounds.Height * 600.0 / 800;
            window.Patterns.Transform.Pattern.Resize(minimumWidth, minimumHeight);
            Retry.WhileFalse(() => window.BoundingRectangle.Width <= minimumWidth + 2 && window.BoundingRectangle.Height <= minimumHeight + 2,
                timeout: TimeSpan.FromSeconds(5), throwOnTimeout: true);
            Assert.True(FindElement(window, "OpenLogFile").IsEnabled);
            Assert.True(FindElement(window, "RefreshLogFile").IsEnabled);
            Assert.False(FindElement(window, "SearchText").IsOffscreen);
            Assert.False(FindElement(window, "ViewerStatus").IsOffscreen);
        });
    }

    private static void OpenFile(Application application, UIA3Automation automation, Window window, string? path,
        bool useKeyboardShortcut = false)
    {
        if (useKeyboardShortcut)
        {
            AutomationElement search = FindElement(window, "SearchText");
            search.Focus();
            Retry.WhileFalse(() => search.Properties.HasKeyboardFocus.ValueOrDefault,
                timeout: TimeSpan.FromSeconds(5), throwOnTimeout: true);
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_O);
        }
        else
        {
            FindElement(window, "OpenLogFile").AsButton().Invoke();
        }
        // Native dialog creation can transiently time out in the UIA provider.
        // Retry the lookup; never treat a provider failure as a closed dialog.
        Window dialog = Retry.WhileNull(FindDialog,
            timeout: TimeSpan.FromSeconds(30), ignoreException: true, throwOnTimeout: true).Result!;
        if (path is null)
        {
            dialog.Patterns.Window.Pattern.Close();
            WaitForDialogClose();
            return;
        }

        AutomationElement filename = FindElement(dialog, "1148");
        AutomationElement? edit = filename.ControlType == ControlType.Edit ? filename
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
        Action<Application, UIA3Automation, Window>? exercise = null, bool malformedSettings = false)
    {
        string sourceDirectory = Path.Combine(AppContext.BaseDirectory, "AppUnderTest");
        Assert.True(File.Exists(Path.Combine(sourceDirectory, "SerilogExplorer.exe")),
            "Build the UI test project before running it; AppUnderTest must contain the application.");

        foreach (string sourceFile in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            string destination = Path.Combine(_applicationDirectory, Path.GetRelativePath(sourceDirectory, sourceFile));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(sourceFile, destination);
        }

        if (malformedConfiguration)
        {
            File.WriteAllText(Path.Combine(_applicationDirectory, "appsettings.json"), "{ invalid json");
        }
        if (malformedSettings)
        {
            File.WriteAllText(Path.Combine(_applicationDirectory, "viewer-settings.json"), "{ invalid settings");
        }

        string artifactDirectory = Path.Combine(AppContext.BaseDirectory, "artifacts", "ui-tests",
            scenario + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(artifactDirectory);
        output.WriteLine("UI artifacts: " + artifactDirectory);

        using var automation = new UIA3Automation();
        using Process? process = Process.Start(new ProcessStartInfo(Path.Combine(_applicationDirectory, "SerilogExplorer.exe"))
        {
            WorkingDirectory = _applicationDirectory,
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
                AutomationElement? dismissButton = window.FindFirstDescendant(cf => cf.ByControlType(ControlType.Button));
                Assert.NotNull(dismissButton);
                dismissButton.AsButton().Invoke();
            }
            else
            {
                if (malformedSettings)
                {
                    Window warning = Retry.WhileNull(() =>
                        window.FindFirstChild(cf => cf.ByName("Settings unavailable"))?.AsWindow()
                        ?? application.GetAllTopLevelWindows(automation).FirstOrDefault(item => item.Title == "Settings unavailable"),
                        timeout: TimeSpan.FromSeconds(10), throwOnTimeout: true).Result!;
                    Assert.Contains(warning.FindAllDescendants(), item => item.Name.Contains("Existing log viewing is still available", StringComparison.Ordinal));
                    AutomationElement? dismiss = warning.FindFirstDescendant(cf => cf.ByControlType(ControlType.Button));
                    Assert.NotNull(dismiss);
                    dismiss.AsButton().Invoke();
                }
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
        RetryResult<AutomationElement?> result = Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByAutomationId(automationId)),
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
            using CaptureImage capture = Capture.Element(window);
            capture.ToFile(Path.Combine(directory, "window.png"));
        }
        catch (Exception exception)
        {
            output.WriteLine("Screenshot unavailable: " + exception.Message);
        }
    }

    /// <summary>Deletes temporary files created by this fixture.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_applicationDirectory))
        {
            Directory.Delete(_applicationDirectory, recursive: true);
        }
    }
}
