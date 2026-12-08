using System.Text.Json.Nodes;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using FlaUI.UIA3;

namespace SerilogExplorer.UiTests;

/// <summary>Tests the real catalog editor, drafts, preview, and persistence failures.</summary>
public sealed partial class ShellTests
{
    /// <summary>Exercises validation, insertion, rename/history updates, clone/cancel/save, and deletion.</summary>
    [Fact]
    public void TemplateEditorValidatesAndPersistsCatalogOperations()
    {
        RunScenario(nameof(TemplateEditorValidatesAndPersistsCatalogOperations), false, (application, automation, window) =>
        {
            string logPath = Path.Combine(_applicationDirectory, "unchanged.log");
            File.WriteAllText(logPath, Entry("Displayed snapshot stays unchanged"));
            OpenFile(application, automation, window, logPath);
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            string settingsPath = Path.Combine(_applicationDirectory, "viewer-settings.json");
            JsonNode settings = JsonNode.Parse(File.ReadAllText(settingsPath))!;
            string originalName = settings["templates"]![0]!["name"]!.GetValue<string>();
            string originalText = settings["templates"]![0]!["template"]!.GetValue<string>();
            settings["history"]!["files"] = new JsonArray(new JsonObject { ["path"] = logPath, ["templateName"] = originalName });
            File.WriteAllText(settingsPath, settings.ToJsonString());
            Window editor = OpenTemplateEditor(application, automation, window);
            Assert.Contains("Processing order 42", FindElement(editor, "TemplateSample").AsTextBox().Text);
            InvokeEditor(editor, "EditTemplate");
            TextBox name = FindElement(editor, "TemplateName").AsTextBox();
            TextBox template = FindElement(editor, "TemplateText").AsTextBox();
            name.Text = "Serilog Explorer";
            WaitUntil(() => !FindElement(editor, "SaveTemplate").IsEnabled);
            Assert.Contains("already exists", FindElement(editor, "TemplateValidation").Name);
            name.Text = "UI renamed";
            template.Text = "{Unknown}";
            WaitUntil(() => FindElement(editor, "TemplateSample").AsTextBox().Text.Length == 0);
            Assert.False(FindElement(editor, "SaveTemplate").IsEnabled);
            Assert.Contains("Unsupported", FindElement(editor, "TemplateValidation").Name);
            template.Text = "";
            FindElement(editor, "TemplateComponents").AsComboBox().Select(0);
            InvokeEditor(editor, "InsertComponent");
            Assert.Equal("{Timestamp:yyyy/MM/dd HH:mm:ss}", template.Text);
            template.Text = "UI " + originalText;
            WaitUntil(() => FindElement(editor, "SaveTemplate").IsEnabled);
            Assert.StartsWith("UI 2026-12-07 10:20:30.123 +05:30 [ERR]", FindElement(editor, "TemplateSample").AsTextBox().Text);
            InvokeEditor(editor, "SaveTemplate");
            WaitUntil(() => FindElement(editor, "TemplateList").IsEnabled);
            Assert.Equal("UI renamed", ReadSettings(settingsPath)["history"]!["files"]![0]!["templateName"]!.GetValue<string>());
            byte[] beforeClone = File.ReadAllBytes(settingsPath);
            InvokeEditor(editor, "CloneTemplate");
            WaitUntil(() => name.Text == "UI renamed (1)");
            Assert.Equal("UI renamed (1)", name.Text);
            Assert.False(FindElement(editor, "TemplateList").IsEnabled);
            Assert.Equal(beforeClone, File.ReadAllBytes(settingsPath));
            InvokeEditor(editor, "CancelTemplate");
            WaitUntil(() => FindElement(editor, "TemplateList").IsEnabled);
            Assert.Equal(beforeClone, File.ReadAllBytes(settingsPath));
            InvokeEditor(editor, "CloneTemplate");
            WaitUntil(() => FindElement(editor, "SaveTemplate").IsEnabled);
            InvokeEditor(editor, "SaveTemplate");
            WaitUntil(() => FindElement(editor, "TemplateList").IsEnabled);
            Assert.Equal(3, ReadSettings(settingsPath)["templates"]!.AsArray().Count);
            FindElement(editor, "TemplateList").AsListBox().Items.First(item => item.Text == "UI renamed").Select();
            InvokeEditor(editor, "DeleteTemplate");
            WaitUntil(() => FindElement(editor, "TemplateList").AsListBox().Items.Length == 2);
            Assert.Null(ReadSettings(settingsPath)["history"]!["files"]![0]!["templateName"]);
            CaptureTemplateEditor(editor);
            InvokeEditor(editor, "CloseTemplates");
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            Assert.Contains("Displayed snapshot stays unchanged", FindElement(window, "EntryMessage").AsTextBox().Text);
            editor = OpenTemplateEditor(application, automation, window);
            Assert.Equal(2, FindElement(editor, "TemplateList").AsListBox().Items.Length);
            Assert.Contains(FindElement(editor, "TemplateList").AsListBox().Items, item => item.Text == "UI renamed (1)");
            InvokeEditor(editor, "CloseTemplates");
        });
    }

    /// <summary>A locked settings transaction reports an error, retains the draft, and can be retried.</summary>
    [Fact]
    public void TemplateEditorRetainsDraftOnSaveFailureAndRetries()
    {
        RunScenario(nameof(TemplateEditorRetainsDraftOnSaveFailureAndRetries), false, (application, automation, window) =>
        {
            string settingsPath = Path.Combine(_applicationDirectory, "viewer-settings.json");
            Window editor = OpenTemplateEditor(application, automation, window);
            InvokeEditor(editor, "CloneTemplate");
            FindElement(editor, "TemplateName").AsTextBox().Text = "Retry draft";
            byte[] before = File.ReadAllBytes(settingsPath);
            using (var held = new FileStream(settingsPath + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                InvokeEditor(editor, "SaveTemplate");
                WaitUntil(() => FindElement(editor, "TemplateError").Name.Length > 0);
                Assert.Equal("Retry draft", FindElement(editor, "TemplateName").AsTextBox().Text);
                Assert.True(FindElement(editor, "CancelTemplate").IsEnabled);
                Assert.Equal(before, File.ReadAllBytes(settingsPath));
                CaptureTemplateEditor(editor);
            }
            InvokeEditor(editor, "SaveTemplate");
            WaitUntil(() => FindElement(editor, "TemplateList").IsEnabled);
            Assert.Contains(ReadSettings(settingsPath)["templates"]!.AsArray(), item => item!["name"]!.GetValue<string>() == "Retry draft");
            InvokeEditor(editor, "CloseTemplates");
        });
    }

    /// <summary>Invalid settings stay intact, and the editor can reload after an external repair.</summary>
    [Fact]
    public void TemplateEditorReportsInvalidSettingsAndReloadsAfterRepair()
    {
        RunScenario(nameof(TemplateEditorReportsInvalidSettingsAndReloadsAfterRepair), false, (application, automation, window) =>
        {
            string settingsPath = Path.Combine(_applicationDirectory, "viewer-settings.json");
            Window editor = OpenTemplateEditor(application, automation, window);
            Assert.False(FindElement(editor, "AddTemplate").IsEnabled);
            Assert.NotEmpty(FindElement(editor, "TemplateError").Name);
            Assert.Equal("{ invalid settings", File.ReadAllText(settingsPath));
            File.Delete(settingsPath);
            InvokeEditor(editor, "ReloadTemplates");
            WaitUntil(() => FindElement(editor, "AddTemplate").IsEnabled);
            Assert.Equal(2, FindElement(editor, "TemplateList").AsListBox().Items.Length);
            InvokeEditor(editor, "CloseTemplates");
        }, malformedSettings: true);
    }

    /// <summary>Closing a changed draft requires an explicit discard decision and never saves it.</summary>
    [Fact]
    public void TemplateEditorProtectsUnsavedDraftOnClose()
    {
        RunScenario(nameof(TemplateEditorProtectsUnsavedDraftOnClose), false, (application, automation, window) =>
        {
            string settingsPath = Path.Combine(_applicationDirectory, "viewer-settings.json");
            byte[] before = File.ReadAllBytes(settingsPath);
            Window editor = OpenTemplateEditor(application, automation, window);
            InvokeEditor(editor, "AddTemplate");
            FindElement(editor, "TemplateName").AsTextBox().Text = "Unsaved draft";
            InvokeEditor(editor, "CloseTemplates");
            Window confirmation = Retry.WhileNull(() => FindOwnedWindow(application, automation, editor, "Unsaved template"),
                timeout: TimeSpan.FromSeconds(10), throwOnTimeout: true).Result!;
            confirmation.FindAllDescendants().First(item => item.ControlType == ControlType.Button && item.Name == "No").AsButton().Invoke();
            Assert.Equal("Unsaved draft", FindElement(editor, "TemplateName").AsTextBox().Text);
            Assert.Equal(before, File.ReadAllBytes(settingsPath));
            InvokeEditor(editor, "CloseTemplates");
            confirmation = Retry.WhileNull(() => FindOwnedWindow(application, automation, editor, "Unsaved template"),
                timeout: TimeSpan.FromSeconds(10), throwOnTimeout: true).Result!;
            confirmation.FindAllDescendants().First(item => item.ControlType == ControlType.Button && item.Name == "Yes").AsButton().Invoke();
            WaitUntil(() => FindOwnedWindow(application, automation, window, "Log templates") is null);
            Assert.Equal(before, File.ReadAllBytes(settingsPath));
        });
    }

    private static Window OpenTemplateEditor(Application application, UIA3Automation automation, Window window)
    {
        FindElement(window, "ManageTemplates").AsButton().Invoke();
        return Retry.WhileNull(() => FindOwnedWindow(application, automation, window, "Log templates"),
            timeout: TimeSpan.FromSeconds(15), throwOnTimeout: true).Result!;
    }

    private static Window? FindOwnedWindow(Application application, UIA3Automation automation, Window owner, string title)
        => owner.FindFirstChild(cf => cf.ByControlType(ControlType.Window).And(cf.ByName(title)))?.AsWindow()
            ?? application.GetAllTopLevelWindows(automation).FirstOrDefault(item => item.Title == title);

    private static void InvokeEditor(Window editor, string id) => FindElement(editor, id).AsButton().Invoke();

    private static void WaitUntil(Func<bool> condition)
        => Retry.WhileFalse(condition, timeout: TimeSpan.FromSeconds(10), throwOnTimeout: true);

    private static JsonNode ReadSettings(string path) => JsonNode.Parse(File.ReadAllText(path))!;

    private void CaptureTemplateEditor(Window editor)
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "artifacts", "ui-tests", "TemplateEditor-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        SaveDiagnostics(editor, directory);
        output.WriteLine("Editor artifacts: " + directory);
    }
}
