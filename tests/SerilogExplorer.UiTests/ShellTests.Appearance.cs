using FlaUI.Core.AutomationElements;

namespace SerilogExplorer.UiTests;

public sealed partial class ShellTests
{
    private static void SelectAppearance(ComboBox modes, string choice)
    {
        modes.Select(choice);
        // UIA selection changes the item but leaves the popup expanded; close it before subsequent window commands.
        modes.Patterns.ExpandCollapse.Pattern.Collapse();
    }

    /// <summary>Mode changes preserve browsing/watch state, and explicit Dark/System choices survive process restarts.</summary>
    [Fact]
    public void AppearancePersistsAcrossRestartWithoutChangingFileState()
    {
        string settingsPath = Path.Combine(UserSettingsDirectory, "viewer-settings.json");
        RunScenario(nameof(AppearancePersistsAcrossRestartWithoutChangingFileState) + "-choose", false, (application, automation, window) =>
        {
            ComboBox modes = FindElement(window, "AppearanceMode").AsComboBox();
            Assert.Equal("Light", modes.SelectedItem?.Text);
            string path = Path.Combine(_applicationDirectory, "appearance.log");
            File.WriteAllText(path, Entry("first appearance entry") + Entry("second appearance entry"));
            OpenFile(application, automation, window, path);
            WaitForStatus(window, "Entries: 2 / 2 | Warnings: 0");
            FindElement(window, "SearchText").AsTextBox().Text = "first";
            WaitForStatus(window, "Entries: 1 / 2 | Warnings: 0");
            InvokeHeader(window, "Message");
            SelectAppearance(modes, "Dark");
            WaitUntil(() => ReadSettings(settingsPath)["appearance"]!.GetValue<string>() == "Dark");
            Assert.Equal("first", FindElement(window, "SearchText").AsTextBox().Text);
            Assert.Contains("first appearance entry", FindElement(window, "EntryMessage").AsTextBox().Text);
            Assert.Equal(1, FindElement(window, "EntriesGrid").AsGrid().RowCount);
            FindElement(window, "ClearFilters").AsButton().Invoke();
            WaitForStatus(window, "Entries: 2 / 2 | Warnings: 0");
            FindElement(window, "AutoRefresh").AsCheckBox().IsChecked = true;
            SelectAppearance(modes, "Light");
            WaitUntil(() => ReadSettings(settingsPath)["appearance"]!.GetValue<string>() == "Light");
            SelectAppearance(modes, "Dark");
            WaitUntil(() => ReadSettings(settingsPath)["appearance"]!.GetValue<string>() == "Dark");
            Assert.True(FindElement(window, "AutoRefresh").AsCheckBox().IsChecked);
            File.AppendAllText(path, Entry("third appearance entry"));
            WaitForStatus(window, "Entries: 3 / 3 | Warnings: 0");
            Assert.Equal(path, ReadSettings(settingsPath)["history"]!["files"]![0]!["path"]!.GetValue<string>());
        });
        RunScenario(nameof(AppearancePersistsAcrossRestartWithoutChangingFileState) + "-dark-restart", false, (_, _, window) =>
        {
            ComboBox modes = FindElement(window, "AppearanceMode").AsComboBox();
            Assert.Equal("Dark", modes.SelectedItem?.Text);
            SelectAppearance(modes, "System");
            WaitUntil(() => ReadSettings(settingsPath)["appearance"]!.GetValue<string>() == "System");
        });
        RunScenario(nameof(AppearancePersistsAcrossRestartWithoutChangingFileState) + "-system-restart", false, (_, _, window) =>
        {
            Assert.Equal("System", FindElement(window, "AppearanceMode").AsComboBox().SelectedItem?.Text);
            Assert.Equal(2, ReadSettings(settingsPath)["templates"]!.AsArray().Count);
        });
    }

    /// <summary>A failed mode save reports a temporary session choice, preserves bytes, and recovers on another selection.</summary>
    [Fact]
    public void AppearanceSaveFailureKeepsSessionUsableAndRecovers()
    {
        RunScenario(nameof(AppearanceSaveFailureKeepsSessionUsableAndRecovers), false, (_, _, window) =>
        {
            string path = Path.Combine(UserSettingsDirectory, "viewer-settings.json");
            byte[] before = File.ReadAllBytes(path);
            ComboBox modes = FindElement(window, "AppearanceMode").AsComboBox();
            using (var held = new FileStream(path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                SelectAppearance(modes, "Dark");
                WaitUntil(() => FindElement(window, "AppearanceSaveWarning").Name.Contains("for this session", StringComparison.Ordinal));
                Assert.Equal("Dark", modes.SelectedItem?.Text);
                Assert.Equal(before, File.ReadAllBytes(path));
            }
            SelectAppearance(modes, "System");
            WaitUntil(() => ReadSettings(path)["appearance"]!.GetValue<string>() == "System");
            Assert.True(FindElement(window, "OpenLogFile").IsEnabled);
        });
    }
}
