using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;

namespace SerilogExplorer.UiTests;

/// <summary>Exercises real icon-triggered calendar/hour/minute drafts and log-aware filtering.</summary>
public sealed partial class ShellTests
{
    /// <summary>Calendar and time choices apply minute bounds; cancel and clear preserve their explicit semantics.</summary>
    [Fact]
    public void TimestampPopupUsesLogRangeAndAppliesCalendarHourAndMinute()
    {
        RunScenario(nameof(TimestampPopupUsesLogRangeAndAppliesCalendarHourAndMinute), false, (application, automation, window) =>
        {
            string path = Path.Combine(_applicationDirectory, "calendar.log");
            File.WriteAllText(path, "[2026/12/03 12:31:59 Information] : Source : latest\n"
                + "[2026/12/01 09:15:30 Information] : Source : earliest\n"
                + "[2026/12/02 10:00:00 Error] : Source : middle\n");
            OpenFile(application, automation, window, path);
            WaitForStatus(window, "Entries: 3 / 3 | Warnings: 0");
            FindElement(window, "AutoRefresh").AsCheckBox().IsChecked = true;
            FindElement(window, "OpenFromTimestampPicker").AsButton().Invoke();
            AutomationElement heading = TimestampControl(automation, window, "TimestampPickerHeading");
            Assert.Equal("From date and time", heading.Name);
            Assert.Contains("2026/12/01 09:15", TimestampControl(automation, window, "TimestampRangeGuidance").Name);
            Assert.Contains("2026/12/03 12:31", TimestampControl(automation, window, "TimestampRangeGuidance").Name);
            Assert.True(FindElement(window, "AutoRefresh").AsCheckBox().IsChecked);
            Assert.Equal("", FindElement(window, "StartTime").AsTextBox().Text);
            Calendar calendar = TimestampControl(automation, window, "TimestampCalendar").AsCalendar();
            Assert.Contains(new DateTime(2026, 12, 1), calendar.SelectedDates);
            calendar.SelectDate(new DateTime(2026, 12, 2));
            TimestampControl(automation, window, "TimestampHour").AsComboBox().Select(10);
            TimestampControl(automation, window, "TimestampMinute").AsComboBox().Select(1);
            TimestampControl(automation, window, "ApplyTimestampBound").AsButton().Invoke();
            WaitUntil(() => FindTimestampControl(automation, window, "TimestampPickerHeading") is null);
            WaitForStatus(window, "Entries: 1 / 3 | Warnings: 0");
            Assert.Equal("2026/12/02 10:01", FindElement(window, "StartTime").AsTextBox().Text);
            Assert.False(FindElement(window, "AutoRefresh").AsCheckBox().IsChecked);
            FindElement(window, "OpenToTimestampPicker").AsButton().Invoke();
            Assert.Contains(new DateTime(2026, 12, 3), TimestampControl(automation, window, "TimestampCalendar").AsCalendar().SelectedDates);
            TimestampControl(automation, window, "TimestampHour").AsComboBox().Select(0);
            TimestampControl(automation, window, "CancelTimestampPicker").AsButton().Invoke();
            Assert.Equal("", FindElement(window, "EndTime").AsTextBox().Text);
            FindElement(window, "OpenToTimestampPicker").AsButton().Invoke();
            TimestampControl(automation, window, "ApplyTimestampBound").AsButton().Invoke();
            WaitUntil(() => FindElement(window, "EndTime").AsTextBox().Text == "2026/12/03 12:31");
            WaitForStatus(window, "Entries: 1 / 3 | Warnings: 0");
            Assert.Contains("latest", FindElement(window, "EntryMessage").AsTextBox().Text);
            FindElement(window, "OpenFromTimestampPicker").AsButton().Invoke();
            TimestampControl(automation, window, "ClearTimestampBound").AsButton().Invoke();
            WaitForStatus(window, "Entries: 3 / 3 | Warnings: 0");
            Assert.Equal("", FindElement(window, "StartTime").AsTextBox().Text);
            FindElement(window, "AutoRefresh").AsCheckBox().IsChecked = true;
            WaitUntil(() => FindElement(window, "EndTime").AsTextBox().Text == "");
            FindElement(window, "OpenToTimestampPicker").AsButton().Invoke();
            TimestampControl(automation, window, "TimestampCalendar").Focus();
            Keyboard.Type(VirtualKeyShort.ESCAPE);
            WaitUntil(() => FindTimestampControl(automation, window, "TimestampPickerHeading") is null);
            Assert.True(FindElement(window, "AutoRefresh").AsCheckBox().IsChecked);
        });
    }

    /// <summary>Unrecognized timestamps produce template-aware range guidance and canceling leaves the file unfiltered.</summary>
    [Fact]
    public void TimestampPopupExplainsUnrecognizedRangeWithoutApplyingADefault()
    {
        RunScenario(nameof(TimestampPopupExplainsUnrecognizedRangeWithoutApplyingADefault), false, (application, automation, window) =>
        {
            string path = Path.Combine(_applicationDirectory, "unrecognized-dates.log");
            File.WriteAllText(path, "A date might exist here, but this selected template does not recognize it.");
            OpenFile(application, automation, window, path);
            WaitForStatus(window, "Entries: 0 / 0 | Warnings: 1");
            FindElement(window, "OpenFromTimestampPicker").AsButton().Invoke();
            Assert.Contains("No timestamped entries were recognized with the selected template",
                TimestampControl(automation, window, "TimestampRangeGuidance").Name);
            Assert.Equal("", FindElement(window, "StartTime").AsTextBox().Text);
            ComboBox hour = TimestampControl(automation, window, "TimestampHour").AsComboBox();
            hour.Focus();
            Keyboard.Type(VirtualKeyShort.END);
            WaitUntil(() => hour.SelectedItem?.Text == "23");
            ComboBox minute = TimestampControl(automation, window, "TimestampMinute").AsComboBox();
            minute.Focus();
            Keyboard.Type(VirtualKeyShort.END);
            WaitUntil(() => minute.SelectedItem?.Text == "59");
            TimestampControl(automation, window, "CancelTimestampPicker").AsButton().Invoke();
            Assert.Equal("", FindElement(window, "StartTime").AsTextBox().Text);
            WaitForStatus(window, "Entries: 0 / 0 | Warnings: 1");
        });
    }

    private static AutomationElement? FindTimestampControl(UIA3Automation automation, Window window, string id)
        => window.FindFirstDescendant(cf => cf.ByAutomationId(id))
            ?? automation.GetDesktop().FindFirstDescendant(cf => cf.ByAutomationId(id).And(cf.ByProcessId(window.Properties.ProcessId.Value)));

    private static AutomationElement TimestampControl(UIA3Automation automation, Window window, string id)
        => Retry.WhileNull(() => FindTimestampControl(automation, window, id), timeout: TimeSpan.FromSeconds(10),
            ignoreException: true, throwOnTimeout: true).Result!;
}
