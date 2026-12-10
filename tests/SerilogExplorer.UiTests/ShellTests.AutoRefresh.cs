using FlaUI.Core.AutomationElements;

namespace SerilogExplorer.UiTests;

/// <summary>Tests real timed automatic reads, independent tabs, retained position, following, and recovery.</summary>
public sealed partial class ShellTests
{
    /// <summary>Automatic updates preserve selection and viewport unless Follow newest is explicitly enabled.</summary>
    [Fact]
    public void AutoRefreshPreservesPositionAndFollowsOnlyWhenEnabled()
    {
        RunScenario(nameof(AutoRefreshPreservesPositionAndFollowsOnlyWhenEnabled), false, (application, automation, window) =>
        {
            string path = Path.Combine(_applicationDirectory, "automatic.log");
            File.WriteAllText(path, string.Concat(Enumerable.Range(0, 400).Select(index => Entry($"original {index}"))));
            OpenFile(application, automation, window, path);
            WaitForStatus(window, "Entries: 400 / 400 | Warnings: 0");
            CheckBox automatic = FindElement(window, "AutoRefresh").AsCheckBox();
            CheckBox follow = FindElement(window, "FollowNewest").AsCheckBox();
            Assert.False(automatic.IsChecked);
            Assert.False(follow.IsChecked);
            Assert.False(follow.IsEnabled);
            automatic.IsChecked = true;
            WaitUntil(() => follow.IsEnabled);
            var scroll = FindElement(window, "EntriesGrid").Patterns.Scroll.Pattern;
            scroll.SetScrollPercent(-1, 50);
            WaitUntil(() => scroll.VerticalScrollPercent.Value > 0);
            double position = scroll.VerticalScrollPercent.Value;
            File.AppendAllText(path, Entry("arrived while watching"));
            WaitForStatus(window, "Entries: 401 / 401 | Warnings: 0");
            Assert.Contains("original 0", FindElement(window, "EntryMessage").AsTextBox().Text);
            WaitUntil(() => Math.Abs(FindElement(window, "EntriesGrid").Patterns.Scroll.Pattern.VerticalScrollPercent.Value - position) < 1);
            follow.IsChecked = true;
            WaitUntil(() => FindElement(window, "EntryMessage").AsTextBox().Text.Contains("arrived while watching"));
            WaitUntil(() => FindElement(window, "EntriesGrid").Patterns.Scroll.Pattern.VerticalScrollPercent.Value > 99);
            File.AppendAllText(path, Entry("followed newest"));
            WaitForStatus(window, "Entries: 402 / 402 | Warnings: 0");
            WaitUntil(() => FindElement(window, "EntryMessage").AsTextBox().Text.Contains("followed newest"));
            automatic.IsChecked = false;
            File.AppendAllText(path, Entry("held while disabled"));
            // Observe more than two nominal timer intervals before asserting that disabling stopped publication.
            Thread.Sleep(2200);
            WaitForStatus(window, "Entries: 402 / 402 | Warnings: 0");
            Assert.False(FindElement(window, "FollowNewest").IsEnabled);
            FindElement(window, "RefreshLogFile").AsButton().Invoke();
            WaitForStatus(window, "Entries: 403 / 403 | Warnings: 0");
            Assert.Contains("original 0", FindElement(window, "EntryMessage").AsTextBox().Text);
        });
    }

    /// <summary>Background tabs keep watching independently; a missing file recovers without affecting another tab.</summary>
    [Fact]
    public void AutomaticTabsUpdateInBackgroundAndRecoverIndependently()
    {
        RunScenario(nameof(AutomaticTabsUpdateInBackgroundAndRecoverIndependently), false, (application, automation, window) =>
        {
            string first = Path.Combine(_applicationDirectory, "background.log");
            string second = Path.Combine(_applicationDirectory, "foreground.log");
            File.WriteAllText(first, Entry("first original"));
            File.WriteAllText(second, Entry("second original"));
            OpenFile(application, automation, window, first);
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            FindElement(window, "AutoRefresh").AsCheckBox().IsChecked = true;
            OpenFile(application, automation, window, second);
            WaitUntil(() => FindElement(window, "CurrentFilePath").Name == second);
            Assert.False(FindElement(window, "AutoRefresh").AsCheckBox().IsChecked);
            File.AppendAllText(first, Entry("first background update"));
            File.AppendAllText(second, Entry("second held update"));
            Thread.Sleep(2200);
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            FileTabItems(window)[0].Select();
            WaitUntil(() => FindElement(window, "CurrentFilePath").Name == first);
            WaitForStatus(window, "Entries: 2 / 2 | Warnings: 0");
            Assert.True(FindElement(window, "AutoRefresh").AsCheckBox().IsChecked);
            File.Delete(first);
            WaitUntil(() => window.FindFirstDescendant(cf => cf.ByAutomationId("AutoRefreshWarning")) is not null);
            WaitForStatus(window, "Entries: 2 / 2 | Warnings: 0");
            FileTabItems(window)[1].Select();
            WaitUntil(() => FindElement(window, "CurrentFilePath").Name == second);
            FindElement(window, "AutoRefresh").AsCheckBox().IsChecked = true;
            WaitForStatus(window, "Entries: 2 / 2 | Warnings: 0");
            File.WriteAllText(first, Entry("first recovered"));
            File.AppendAllText(second, Entry("second continues"));
            WaitForStatus(window, "Entries: 3 / 3 | Warnings: 0");
            Assert.Null(window.FindFirstDescendant(cf => cf.ByAutomationId("AutoRefreshWarning")));
            FileTabItems(window)[0].Select();
            WaitUntil(() => FindElement(window, "CurrentFilePath").Name == first);
            WaitForStatus(window, "Entries: 1 / 1 | Warnings: 0");
            WaitUntil(() => window.FindFirstDescendant(cf => cf.ByAutomationId("AutoRefreshWarning")) is null);
            Assert.Contains("first recovered", FindElement(window, "EntryMessage").AsTextBox().Text);
        });
    }
}
