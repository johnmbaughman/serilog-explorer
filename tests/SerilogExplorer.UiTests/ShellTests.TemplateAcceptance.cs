using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;

namespace SerilogExplorer.UiTests;

/// <summary>Verifies the complete editor/sample/save/open/refresh path for the agreed template feature.</summary>
public sealed partial class ShellTests
{
    /// <summary>Reads real preview output with its saved layout, verifies keyboard access, and refreshes without changing source bytes.</summary>
    /// <param name="sourceName">The seeded definition cloned into an acceptance draft.</param>
    /// <param name="editedLayout">Zero keeps the exact default layout; one or two select representative supported edited layouts.</param>
    [Theory]
    [InlineData("Serilog default", 0)]
    [InlineData("Serilog Explorer", 0)]
    [InlineData("Serilog default", 1)]
    [InlineData("Serilog Explorer", 2)]
    public void TemplateAcceptanceRoundTripsPreviewThroughSavedSelectionAndRefresh(string sourceName, int editedLayout)
    {
        RunScenario(nameof(TemplateAcceptanceRoundTripsPreviewThroughSavedSelectionAndRefresh) + "-" + editedLayout,
            false, (application, automation, window) =>
        {
            Window editor = OpenTemplateEditor(application, automation, window);
            FindElement(editor, "TemplateList").AsListBox().Items.First(item => item.Text == sourceName).Select();
            InvokeEditor(editor, "CloneTemplate");
            string cloneName = sourceName + " (1)";
            WaitUntil(() => FindElement(editor, "TemplateName").AsTextBox().Text == cloneName);
            TextBox template = FindElement(editor, "TemplateText").AsTextBox();
            if (editedLayout == 1)
            {
                template.Text = "{{acceptance}} {Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} | {Level:u3} | {SourceContext} | {TraceId} | {SpanId} | {Properties:j} | {Message:lj}{NewLine}{Exception}";
            }
            else if (editedLayout == 2)
            {
                template.Text = "{{entry}} {Timestamp:yyyy/MM/dd HH:mm:ss} | {Level} | {SourceContext} | {Properties} | {Message:lj}{NewLine}{Exception}{NewLine}";
            }
            string definition = template.Text;
            TextBox preview = FindElement(editor, "TemplateSample").AsTextBox();
            WaitUntil(() => preview.Text.Contains("Processing order 42") && FindElement(editor, "SaveTemplate").IsEnabled);
            string sample = preview.Text;
            Assert.Contains("Retry scheduled.", sample);
            Assert.Contains("System.InvalidOperationException: Sample operation failed.", sample);
            Assert.True(preview.IsReadOnly);
            template.Focus();
            WaitUntil(() => template.Properties.HasKeyboardFocus.ValueOrDefault);
            Keyboard.Type(VirtualKeyShort.TAB);
            WaitUntil(() => preview.Properties.HasKeyboardFocus.ValueOrDefault);
            CaptureTemplateEditor(editor);

            // Exercise the real WPF access key from the read-only sample, rather than invoking the Save command directly.
            Keyboard.TypeSimultaneously(VirtualKeyShort.ALT, VirtualKeyShort.KEY_S);
            WaitUntil(() => FindElement(editor, "TemplateList").IsEnabled);
            string settingsPath = Path.Combine(UserSettingsDirectory, "viewer-settings.json");
            Assert.Contains(ReadSettings(settingsPath)["templates"]!.AsArray(), item =>
                item!["name"]!.GetValue<string>() == cloneName && item["template"]!.GetValue<string>() == definition);
            Keyboard.Type(VirtualKeyShort.ESCAPE);
            WaitForOwnedWindowClosed(application, automation, window, "Log templates");

            string path = Path.Combine(_applicationDirectory, "acceptance.log");
            File.WriteAllText(path, sample);
            byte[] sourceBytes = File.ReadAllBytes(path);
            Window selection = OpenSelection(application, automation, window, useKeyboardShortcut: true);
            TextBox pathInput = FindElement(selection, "OpenLogPath").AsTextBox();
            pathInput.Text = path;
            FindElement(selection, "OpenLogTemplate").AsComboBox().Select(cloneName);
            WaitUntil(() => FindElement(selection, "ConfirmOpenLog").IsEnabled);
            pathInput.Focus();
            WaitUntil(() => pathInput.Properties.HasKeyboardFocus.ValueOrDefault);
            CaptureOpenSelection(selection);
            Keyboard.Type(VirtualKeyShort.RETURN);
            WaitForOwnedWindowClosed(application, automation, window, "Open Log");
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            Assert.Equal("Template: " + cloneName, FindElement(window, "CurrentTemplateName").Name);
            Assert.Contains("Processing order 42", FindElement(window, "EntryMessage").AsTextBox().Text);
            if (editedLayout == 1)
            {
                string fields = FindElement(window, "EntryFields").AsTextBox().Text;
                Assert.Contains("TraceId: 0123456789abcdef0123456789abcdef", fields);
                Assert.Contains("SpanId: 0123456789abcdef", fields);
                Assert.Contains("Sample customer", fields);
            }
            else if (editedLayout == 2)
            {
                Assert.Contains("Sample customer", FindElement(window, "EntryFields").AsTextBox().Text);
            }
            FindElement(window, "RawEntryTab").AsTabItem().Select();
            Assert.Equal(sample, FindElement(window, "RawEntryText").AsTextBox().Text);
            Assert.Equal(sourceBytes, File.ReadAllBytes(path));
            Assert.Equal(cloneName, ReadSettings(settingsPath)["history"]!["files"]![0]!["templateName"]!.GetValue<string>());

            File.AppendAllText(path, sample);
            AutomationElement search = FindElement(window, "SearchText");
            search.Focus();
            WaitUntil(() => search.Properties.HasKeyboardFocus.ValueOrDefault);
            Keyboard.Type(VirtualKeyShort.F5);
            WaitForStatus(window, "Entries: 2 / 2 | Warnings: 0");
            Assert.Equal("Template: " + cloneName, FindElement(window, "CurrentTemplateName").Name);
            Assert.Equal(Encoding.UTF8.GetBytes(sample + sample), File.ReadAllBytes(path));
            Assert.Equal(cloneName, ReadSettings(settingsPath)["history"]!["files"]![0]!["templateName"]!.GetValue<string>());
        });
    }
}
