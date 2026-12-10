using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;

namespace SerilogExplorer.UiTests;

/// <summary>Exercises real file tabs, duplicate alerts, retained presentation state, and window shortcuts.</summary>
public sealed partial class ShellTests
{
    /// <summary>Switching files preserves filters, selected entry, detail page, and divider position.</summary>
    [Fact]
    public void FileTabsPreserveIndependentViewerStateAndKeyboardNavigation()
    {
        RunScenario(nameof(FileTabsPreserveIndependentViewerStateAndKeyboardNavigation), false, (application, automation, window) =>
        {
            string first = Path.Combine(_applicationDirectory, "first.log");
            string second = Path.Combine(_applicationDirectory, "second.log");
            File.WriteAllText(first, Entry("first one") + Entry("first two"));
            File.WriteAllText(second, DefaultEntry("other format"));
            OpenFile(application, automation, window, first);
            WaitForStatus(window, "Entries: 2 / 2 | Warnings: 0");
            FindElement(window, "SearchText").AsTextBox().Text = "first";
            FindElement(window, "EntriesGrid").AsGrid().Rows[1].Select();
            WaitUntil(() => FindElement(window, "EntryMessage").AsTextBox().Text.Contains("first two"));
            FindElement(window, "RawEntryTab").AsTabItem().Select();
            AutomationElement splitter = window.FindFirstDescendant(cf => cf.ByName("Resize entry list and details"))!;
            splitter.Focus();
            WaitUntil(() => splitter.Properties.HasKeyboardFocus.ValueOrDefault);
            Keyboard.Type(VirtualKeyShort.UP);
            int height = FindElement(window, "EntriesGrid").BoundingRectangle.Height;
            OpenFile(application, automation, window, second, templateName: "Serilog default");
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            Assert.Equal(2, FileTabItems(window).Length);
            Assert.Equal("", FindElement(window, "SearchText").AsTextBox().Text);
            Assert.Contains("Serilog default", FindElement(window, "CurrentTemplateName").Name);
            FileTabItems(window)[0].Select();
            WaitUntil(() => FindElement(window, "CurrentFilePath").Name == first);
            Assert.Equal("first", FindElement(window, "SearchText").AsTextBox().Text);
            Assert.Contains("first two", FindElement(window, "RawEntryText").AsTextBox().Text);
            Assert.Equal(height, FindElement(window, "EntriesGrid").BoundingRectangle.Height);
            FindElement(window, "SearchText").Focus();
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.TAB);
            WaitUntil(() => FindElement(window, "CurrentFilePath").Name == second);
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.SHIFT, VirtualKeyShort.TAB);
            WaitUntil(() => FindElement(window, "CurrentFilePath").Name == first);
            CloseActiveFileTab(window);
            WaitUntil(() => FindElement(window, "CurrentFilePath").Name == second);
            CloseActiveFileTab(window);
            WaitForStatus(window, "No log file loaded");
            Assert.True(FindElement(window, "OpenLogFile").IsEnabled);
            Assert.False(FindElement(window, "RefreshLogFile").IsEnabled);
        });
    }

    /// <summary>The duplicate alert identifies its target, exposes the requested copy, and honors each action.</summary>
    /// <param name="action">The explicit action automation identifier.</param>
    [Theory]
    [InlineData("SwitchToTab")]
    [InlineData("OpenAnotherTab")]
    [InlineData("CancelDuplicate")]
    [InlineData("CloseDuplicate")]
    public void DuplicateAlertHonorsExplicitActions(string action)
    {
        RunScenario(nameof(DuplicateAlertHonorsExplicitActions) + "-" + action, false, (application, automation, window) =>
        {
            string path = Path.Combine(_applicationDirectory, "duplicate.log");
            string other = Path.Combine(_applicationDirectory, "other.log");
            File.WriteAllText(path, Entry("original"));
            File.WriteAllText(other, Entry("other file"));
            OpenFile(application, automation, window, path);
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            FindElement(window, "SearchText").AsTextBox().Text = "original";
            OpenFile(application, automation, window, other);
            WaitUntil(() => FindElement(window, "CurrentFilePath").Name == other);
            File.AppendAllText(path, Entry("added after original read"));
            OpenFile(application, automation, window, path, templateName: "Serilog default");
            Window alert = FindDuplicate(application, automation, window);
            Assert.Equal("duplicate.log", FindElement(alert, "DuplicateTargetTab").Name);
            Assert.Equal("File tail watching is available.", FindElement(alert, "DuplicateTailGuidance").Name);
            string directory = Path.Combine(AppContext.BaseDirectory, "artifacts", "ui-tests", "Duplicate-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            SaveDiagnostics(alert, directory);
            ChooseDuplicate(application, automation, window, action);
            if (action == "OpenAnotherTab")
            {
                WaitForStatus(window, "Entries: 2 / 2 | Warnings: 0");
                Assert.Equal(3, FileTabItems(window).Length);
                Assert.Contains("Serilog Explorer", FindElement(window, "CurrentTemplateName").Name);
                Assert.Equal("", FindElement(window, "SearchText").AsTextBox().Text);
            }
            else
            {
                WaitUntil(() => FindElement(window, "CurrentFilePath").Name == (action == "SwitchToTab" ? path : other));
                Assert.Equal(2, FileTabItems(window).Length);
                WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            }
            FileTabItems(window)[0].Select();
            WaitUntil(() => FindElement(window, "CurrentFilePath").Name == path);
            Assert.Equal("original", FindElement(window, "SearchText").AsTextBox().Text);
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
        });
    }

    /// <summary>Identical basenames have distinct labels and closing a background tab preserves the active file.</summary>
    [Fact]
    public void DuplicateBasenamesAndBackgroundCloseRemainUnambiguous()
    {
        RunScenario(nameof(DuplicateBasenamesAndBackgroundCloseRemainUnambiguous), false, (application, automation, window) =>
        {
            string first = Path.Combine(_applicationDirectory, "one", "same.log");
            string second = Path.Combine(_applicationDirectory, "two", "same.log");
            Directory.CreateDirectory(Path.GetDirectoryName(first)!);
            Directory.CreateDirectory(Path.GetDirectoryName(second)!);
            File.WriteAllText(first, Entry("first directory"));
            File.WriteAllText(second, Entry("second directory"));
            OpenFile(application, automation, window, first);
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            OpenFile(application, automation, window, second);
            WaitUntil(() => FindElement(window, "CurrentFilePath").Name == second);
            TabItem[] tabs = FileTabItems(window);
            Assert.NotEqual(tabs[0].Name, tabs[1].Name);
            tabs[0].FindFirstDescendant(cf => cf.ByAutomationId("CloseFileTab"))!.AsButton().Invoke();
            WaitUntil(() => FileTabItems(window).Length == 1);
            Assert.Equal(second, FindElement(window, "CurrentFilePath").Name);
        });
    }

    private static TabItem[] FileTabItems(Window window)
        => window.FindFirstDescendant(cf => cf.ByAutomationId("FileTabs"))?
            .FindAllDescendants(cf => cf.ByAutomationId("FileTab"))
            .Select(item => item.AsTabItem()).ToArray() ?? [];

    /// <summary>Virtualized entry scroll position survives switching files, and Ctrl+W closes the selected file.</summary>
    [Fact]
    public void FileTabScrollPositionSurvivesSwitchAndControlWClosesTheActiveFile()
    {
        RunScenario(nameof(FileTabScrollPositionSurvivesSwitchAndControlWClosesTheActiveFile), false, (application, automation, window) =>
        {
            string first = Path.Combine(_applicationDirectory, "scroll.log");
            string second = Path.Combine(_applicationDirectory, "short.log");
            File.WriteAllText(first, string.Concat(Enumerable.Range(0, 400).Select(index => Entry($"scroll entry {index}"))));
            File.WriteAllText(second, Entry("short file"));
            OpenFile(application, automation, window, first);
            WaitForStatus(window, "Entries: 400 / 400 | Warnings: 0");
            var scroll = FindElement(window, "EntriesGrid").Patterns.Scroll.Pattern;
            scroll.SetScrollPercent(-1, 50);
            WaitUntil(() => scroll.VerticalScrollPercent.Value > 0);
            double position = scroll.VerticalScrollPercent.Value;
            OpenFile(application, automation, window, second);
            WaitUntil(() => FindElement(window, "CurrentFilePath").Name == second);
            FileTabItems(window)[0].Select();
            WaitUntil(() => FindElement(window, "CurrentFilePath").Name == first);
            Assert.InRange(FindElement(window, "EntriesGrid").Patterns.Scroll.Pattern.VerticalScrollPercent.Value,
                position - 0.1, position + 0.1);
            FindElement(window, "SearchText").Focus();
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_W);
            WaitUntil(() => FileTabItems(window).Length == 1);
            Assert.Equal(second, FindElement(window, "CurrentFilePath").Name);
        });
    }

    private static void CloseActiveFileTab(Window window)
    {
        int count = FileTabItems(window).Length;
        TabItem active = Assert.Single(FileTabItems(window), item => item.Patterns.SelectionItem.Pattern.IsSelected.Value);
        active.FindFirstDescendant(cf => cf.ByAutomationId("CloseFileTab"))!.AsButton().Invoke();
        WaitUntil(() => FileTabItems(window).Length == count - 1);
    }

    private static Window FindDuplicate(Application application, UIA3Automation automation, Window window)
        => FlaUI.Core.Tools.Retry.WhileNull(() => FindOwnedWindow(application, automation, window, "File already open"),
            timeout: TimeSpan.FromSeconds(15), ignoreException: true, throwOnTimeout: true).Result!;

    private static void ChooseDuplicate(Application application, UIA3Automation automation, Window window, string action)
    {
        Window alert = FindDuplicate(application, automation, window);
        if (action == "CloseDuplicate")
        {
            alert.Patterns.Window.Pattern.Close();
        }
        else
        {
            FindElement(alert, action).AsButton().Invoke();
        }
        WaitForOwnedWindowClosed(application, automation, window, "File already open");
    }
}
