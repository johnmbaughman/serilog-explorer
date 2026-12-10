using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;

namespace SerilogExplorer.UiTests;

/// <summary>Tests selected-template opening, persisted recent choices, definition changes, and settings failures.</summary>
public sealed partial class ShellTests
{
    /// <summary>Both selected formats and their file/folder choices survive a real process shutdown and restart.</summary>
    [Fact]
    public void OpenLogRestoresTemplateAndHistoryAfterProcessRestart()
    {
        string path = Path.Combine(_applicationDirectory, "default.log");
        RunScenario(nameof(OpenLogRestoresTemplateAndHistoryAfterProcessRestart) + "-first", false, (application, automation, window) =>
        {
            File.WriteAllText(path, DefaultEntry("Default format"));
            OpenFile(application, automation, window, path, templateName: "Serilog default");
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            Assert.Contains("Serilog default", FindElement(window, "CurrentTemplateName").Name);
            FindElement(window, "RawEntryTab").AsTabItem().Select();
            Assert.Contains("10:20:30.123 +05:30", FindElement(window, "RawEntryText").AsTextBox().Text);
        });
        RunScenario(nameof(OpenLogRestoresTemplateAndHistoryAfterProcessRestart) + "-restart", false, (application, automation, window) =>
        {
            string settingsPath = Path.Combine(_applicationDirectory, "viewer-settings.json");
            byte[] before = File.ReadAllBytes(settingsPath);
            Window selection = OpenSelection(application, automation, window);
            FindElement(selection, "RecentLogFiles").AsComboBox().Select(0);
            WaitUntil(() => FindElement(selection, "OpenLogPath").AsTextBox().Text == path);
            Assert.Equal("Serilog default", FindElement(selection, "OpenLogTemplate").AsComboBox().SelectedItem?.Text);
            FindElement(selection, "RecentLogFolders").AsComboBox().Select(0);
            Assert.Equal(_applicationDirectory, FindElement(selection, "RecentLogFolders").AsComboBox().SelectedItem?.Text);
            BrowseLog(application, automation, selection, path: null);
            Assert.Equal(before, File.ReadAllBytes(settingsPath));
            CaptureOpenSelection(selection);
            ConfirmSelection(application, automation, window, selection);
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            Assert.Contains("Default format", FindElement(window, "EntryMessage").AsTextBox().Text);
        });
    }

    /// <summary>Refresh resolves edited/renamed templates and refuses deleted associations while keeping the snapshot.</summary>
    [Fact]
    public void OpenLogRefreshUsesEditsAndRequiresSelectionAfterDeletion()
    {
        RunScenario(nameof(OpenLogRefreshUsesEditsAndRequiresSelectionAfterDeletion), false, (application, automation, window) =>
        {
            string path = Path.Combine(_applicationDirectory, "definition.log");
            File.WriteAllText(path, DefaultEntry("Original snapshot"));
            OpenFile(application, automation, window, path, templateName: "Serilog default");
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            Window editor = OpenTemplateEditor(application, automation, window);
            InvokeEditor(editor, "EditTemplate");
            FindElement(editor, "TemplateName").AsTextBox().Text = "Renamed default";
            TextBox text = FindElement(editor, "TemplateText").AsTextBox();
            text.Text = "edited " + text.Text;
            InvokeEditor(editor, "SaveTemplate");
            WaitUntil(() => FindElement(editor, "TemplateList").IsEnabled);
            InvokeEditor(editor, "CloseTemplates");
            WaitForOwnedWindowClosed(application, automation, window, "Log templates");
            Assert.Contains("Serilog default", FindElement(window, "CurrentTemplateName").Name);
            Assert.Contains("Original snapshot", FindElement(window, "EntryMessage").AsTextBox().Text);
            File.WriteAllText(path, "edited " + DefaultEntry("Edited definition"));
            FindElement(window, "RefreshLogFile").AsButton().Invoke();
            WaitUntil(() => FindElement(window, "CurrentTemplateName").Name.Contains("Renamed default"));
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            Assert.Contains("Edited definition", FindElement(window, "EntryMessage").AsTextBox().Text);
            editor = OpenTemplateEditor(application, automation, window);
            InvokeEditor(editor, "DeleteTemplate");
            WaitUntil(() => FindElement(editor, "TemplateList").AsListBox().Items.Length == 1);
            InvokeEditor(editor, "CloseTemplates");
            WaitForOwnedWindowClosed(application, automation, window, "Log templates");
            FindElement(window, "RefreshLogFile").AsButton().Invoke();
            WaitForError(window);
            Assert.Contains("Use Open", FindElement(window, "LoadError").Name);
            Assert.Contains("Edited definition", FindElement(window, "EntryMessage").AsTextBox().Text);
            Window selection = OpenSelection(application, automation, window);
            Assert.False(FindElement(selection, "ConfirmOpenLog").IsEnabled);
            FindElement(selection, "OpenLogTemplate").AsComboBox().Select("Serilog Explorer");
            ConfirmSelection(application, automation, window, selection);
            ChooseDuplicate(application, automation, window, "OpenAnotherTab");
            WaitForError(window);
            Assert.Contains("deleted", FindElement(window, "OpenError").Name);
            Assert.Contains("Edited definition", FindElement(window, "EntryMessage").AsTextBox().Text);
            CloseActiveFileTab(window);
            OpenFile(application, automation, window, path);
            WaitForStatus(window, "Entries: 0 / 0 | Warnings: 1");
            FindElement(window, "UnrecognizedTab").AsTabItem().Select();
            Assert.Equal("edited " + DefaultEntry("Edited definition"), FindElement(window, "UnrecognizedText").AsTextBox().Text);
        });
    }

    /// <summary>An empty catalog is not reset and can be populated through the editor embedded in Open Log.</summary>
    [Fact]
    public void OpenLogCanCreateAndSelectATemplateInAnEmptyCatalog()
    {
        RunScenario(nameof(OpenLogCanCreateAndSelectATemplateInAnEmptyCatalog), false, (application, automation, window) =>
        {
            string settingsPath = Path.Combine(_applicationDirectory, "viewer-settings.json");
            JsonNode settings = ReadSettings(settingsPath);
            settings["templates"] = new JsonArray();
            File.WriteAllText(settingsPath, settings.ToJsonString());
            string path = Path.Combine(_applicationDirectory, "created.log");
            File.WriteAllText(path, "2026/12/02 01:02:03 | Information | 0123456789abcdef0123456789abcdef | Created template\n");
            Window selection = OpenSelection(application, automation, window);
            FindElement(selection, "OpenLogPath").AsTextBox().Text = path;
            Assert.False(FindElement(selection, "ConfirmOpenLog").IsEnabled);
            Assert.Contains("catalog is empty", FindElement(selection, "OpenSettingsWarning").Name);
            Assert.Empty(ReadSettings(settingsPath)["templates"]!.AsArray());
            FindElement(selection, "OpenManageTemplates").AsButton().Invoke();
            Window editor = Retry.WhileNull(() => FindOwnedWindow(application, automation, selection, "Log templates"),
                timeout: TimeSpan.FromSeconds(10), throwOnTimeout: true).Result!;
            InvokeEditor(editor, "AddTemplate");
            FindElement(editor, "TemplateName").AsTextBox().Text = "Created format";
            FindElement(editor, "TemplateText").AsTextBox().Text = "{Timestamp:yyyy/MM/dd HH:mm:ss} | {Level} | {TraceId} | {Message:lj}{NewLine}";
            InvokeEditor(editor, "SaveTemplate");
            WaitUntil(() => FindElement(editor, "TemplateList").IsEnabled);
            InvokeEditor(editor, "CloseTemplates");
            WaitUntil(() => FindElement(selection, "OpenLogTemplate").AsComboBox().Items.Length == 1);
            FindElement(selection, "OpenLogTemplate").AsComboBox().Select("Created format");
            CaptureOpenSelection(selection);
            ConfirmSelection(application, automation, window, selection);
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            Assert.Equal("Created format", ReadSettings(settingsPath)["history"]!["files"]![0]!["templateName"]!.GetValue<string>());
            Assert.Contains("TraceId: 0123456789abcdef0123456789abcdef", FindElement(window, "EntryFields").AsTextBox().Text);
        });
    }

    /// <summary>Unavailable settings require an explicit temporary choice and can recover without overwriting corrupt data.</summary>
    [Fact]
    public void OpenLogOffersExplicitTemporaryTemplatesAndRecoversAfterRepair()
    {
        RunScenario(nameof(OpenLogOffersExplicitTemporaryTemplatesAndRecoversAfterRepair), false, (application, automation, window) =>
        {
            string settingsPath = Path.Combine(_applicationDirectory, "viewer-settings.json");
            string path = Path.Combine(_applicationDirectory, "temporary.log");
            File.WriteAllText(path, Entry("Temporary choice"));
            Window selection = OpenSelection(application, automation, window);
            FindElement(selection, "OpenLogPath").AsTextBox().Text = path;
            Assert.False(FindElement(selection, "ConfirmOpenLog").IsEnabled);
            Assert.Contains("temporary built-in", FindElement(selection, "OpenSettingsWarning").Name);
            FindElement(selection, "OpenLogTemplate").AsComboBox().Select("Serilog Explorer");
            ConfirmSelection(application, automation, window, selection);
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            Assert.Contains("temporary built-in", FindElement(window, "CurrentTemplateName").Name);
            Assert.Contains("history was not saved", FindElement(window, "HistoryWarning").Name);
            Assert.Equal("{ invalid settings", File.ReadAllText(settingsPath));
            FindElement(window, "RefreshLogFile").AsButton().Invoke();
            WaitForError(window);
            Assert.Contains("Use Open", FindElement(window, "LoadError").Name);
            File.Delete(settingsPath); // Explicit repair of this fixture's intentionally corrupt file.
            CloseActiveFileTab(window);
            selection = OpenSelection(application, automation, window);
            FindElement(selection, "OpenLogPath").AsTextBox().Text = path;
            FindElement(selection, "OpenLogTemplate").AsComboBox().Select("Serilog Explorer");
            ConfirmSelection(application, automation, window, selection);
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            Assert.DoesNotContain("temporary", FindElement(window, "CurrentTemplateName").Name);
            Assert.Null(window.FindFirstDescendant(cf => cf.ByAutomationId("HistoryWarning")));
            Assert.Single(ReadSettings(settingsPath)["history"]!["files"]!.AsArray());
        }, malformedSettings: true);
    }

    /// <summary>A locked JSON destination causes only a history warning; the successful read stays visible and retries.</summary>
    [Fact]
    public void OpenLogHistoryFailureDoesNotTurnASuccessfulReadIntoAnError()
    {
        RunScenario(nameof(OpenLogHistoryFailureDoesNotTurnASuccessfulReadIntoAnError), false, (application, automation, window) =>
        {
            string settingsPath = Path.Combine(_applicationDirectory, "viewer-settings.json");
            string path = Path.Combine(_applicationDirectory, "history-failure.log");
            File.WriteAllText(path, Entry("Read succeeded"));
            using (var held = new FileStream(settingsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                OpenFile(application, automation, window, path);
                WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
                Assert.Contains("could not be saved", FindElement(window, "HistoryWarning").Name);
                Assert.Null(window.FindFirstDescendant(cf => cf.ByAutomationId("LoadError")));
                Assert.Contains("Read succeeded", FindElement(window, "EntryMessage").AsTextBox().Text);
            }
            Assert.Empty(ReadSettings(settingsPath)["history"]!["files"]!.AsArray());
            FindElement(window, "RefreshLogFile").AsButton().Invoke();
            WaitUntil(() => window.FindFirstDescendant(cf => cf.ByAutomationId("HistoryWarning")) is null);
            Assert.Single(ReadSettings(settingsPath)["history"]!["files"]!.AsArray());
        });
    }

    private static string DefaultEntry(string message) => $"2026-12-07 10:20:30.123 +05:30 [INF] {message}\n";

    /// <summary>Missing recent paths stay selectable and failed reads keep both the prior snapshot and history.</summary>
    [Fact]
    public void OpenLogKeepsMissingRecentFilesAndPreservesTheSnapshot()
    {
        RunScenario(nameof(OpenLogKeepsMissingRecentFilesAndPreservesTheSnapshot), false, (application, automation, window) =>
        {
            string path = Path.Combine(_applicationDirectory, "missing-recent.log");
            string settingsPath = Path.Combine(_applicationDirectory, "viewer-settings.json");
            File.WriteAllText(path, Entry("Retained after missing recent"));
            OpenFile(application, automation, window, path);
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            byte[] before = File.ReadAllBytes(settingsPath);
            File.Delete(path);
            Window selection = OpenSelection(application, automation, window);
            FindElement(selection, "RecentLogFiles").AsComboBox().Select(0);
            Assert.Equal(path, FindElement(selection, "OpenLogPath").AsTextBox().Text);
            ConfirmSelection(application, automation, window, selection);
            ChooseDuplicate(application, automation, window, "OpenAnotherTab");
            WaitForError(window);
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            Assert.Equal(path, FindElement(window, "CurrentFilePath").Name);
            Assert.Contains("Retained after missing recent", FindElement(window, "EntryMessage").AsTextBox().Text);
            Assert.Equal(before, File.ReadAllBytes(settingsPath));
            Assert.Equal(path, ReadSettings(settingsPath)["history"]!["files"]![0]!["path"]!.GetValue<string>());
        });
    }
}
