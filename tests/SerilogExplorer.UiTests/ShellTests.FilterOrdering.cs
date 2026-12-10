using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;

namespace SerilogExplorer.UiTests;

/// <summary>Exercises header sorting and complete browsing resets when watching resumes.</summary>
public sealed partial class ShellTests
{
    /// <summary>Header ordering pauses watching; resume clears text, bounds, all severity choices, and ordering.</summary>
    [Fact]
    public void HeaderOrderingPausesAndResumeResetsEveryFilterIncludingLevels()
    {
        RunScenario(nameof(HeaderOrderingPausesAndResumeResetsEveryFilterIncludingLevels), false, (application, automation, window) =>
        {
            string path = Path.Combine(_applicationDirectory, "ordering.log");
            File.WriteAllText(path, "[2026/12/02 10:00:02 Warning] : Source : beta first\n"
                + "[2026/12/02 10:00:00 Error] : Source : zeta second\n"
                + "[2026/12/02 10:00:01 Verbose] : Source : alpha third\n");
            OpenFile(application, automation, window, path);
            WaitForStatus(window, "Entries: 3 / 3 | Warnings: 0");
            FindElement(window, "AutoRefresh").AsCheckBox().IsChecked = true;
            InvokeHeader(window, "Level");
            WaitUntil(() => FindElement(window, "AutoRefresh").AsCheckBox().IsChecked == false);
            Assert.Contains("column ordering", FindElement(window, "WatchingPauseReason").Name);
            SelectFirstAndWaitForMessage(window, "alpha third");
            InvokeHeader(window, "Level");
            SelectFirstAndWaitForMessage(window, "zeta second");
            InvokeHeader(window, "Level");
            SelectFirstAndWaitForMessage(window, "beta first");
            InvokeHeader(window, "Timestamp");
            SelectFirstAndWaitForMessage(window, "zeta second");
            FindElement(window, "SearchText").AsTextBox().Text = "zeta";
            FindElement(window, "LevelError").AsCheckBox().IsChecked = false;
            FindElement(window, "LevelFatal").AsCheckBox().IsChecked = false;
            FindElement(window, "StartTime").AsTextBox().Text = "invalid";
            WaitForStatus(window, "Entries: 0 / 3 | Warnings: 0");
            FindElement(window, "AutoRefresh").AsCheckBox().IsChecked = true;
            WaitForStatus(window, "Entries: 3 / 3 | Warnings: 0");
            Assert.Equal("", FindElement(window, "SearchText").AsTextBox().Text);
            Assert.Equal("", FindElement(window, "StartTime").AsTextBox().Text);
            Assert.Equal("", FindElement(window, "EndTime").AsTextBox().Text);
            foreach (string level in new[] { "Verbose", "Debug", "Information", "Warning", "Error", "Fatal" })
            {
                Assert.True(FindElement(window, "Level" + level).AsCheckBox().IsChecked);
            }
            Assert.Null(window.FindFirstDescendant(cf => cf.ByAutomationId("FilterValidationError")));
            Assert.Null(window.FindFirstDescendant(cf => cf.ByAutomationId("WatchingPauseReason")));
            SelectFirstAndWaitForMessage(window, "beta first");
            File.AppendAllText(path, Entry("resumed update"));
            WaitForStatus(window, "Entries: 4 / 4 | Warnings: 0");
            FindElement(window, "SearchText").AsTextBox().Text = "alpha";
            WaitUntil(() => FindElement(window, "AutoRefresh").AsCheckBox().IsChecked == false);
            WaitForStatus(window, "Entries: 1 / 4 | Warnings: 0");
        });
    }

    private static void InvokeHeader(Window window, string name)
    {
        AutomationElement? header = FindElement(window, "EntriesGrid")
            .FindFirstDescendant(cf => cf.ByControlType(ControlType.HeaderItem).And(cf.ByName(name)));
        Assert.NotNull(header);
        header.Patterns.Invoke.Pattern.Invoke();
    }

    private static void SelectFirstAndWaitForMessage(Window window, string text)
    {
        FindElement(window, "EntriesGrid").AsGrid().Rows[0].Select();
        WaitUntil(() => FindElement(window, "EntryMessage").AsTextBox().Text.Contains(text, StringComparison.Ordinal));
    }
}
