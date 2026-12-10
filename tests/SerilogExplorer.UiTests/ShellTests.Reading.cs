using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;

namespace SerilogExplorer.UiTests;

public sealed partial class ShellTests
{
    /// <summary>Formatted trace remains selectable, follows row changes, and leaves both original views available.</summary>
    [Fact]
    public void FormattedTraceKeepsOriginalsAndFollowsSelection()
    {
        RunScenario(nameof(FormattedTraceKeepsOriginalsAndFollowsSelection), false, (application, automation, window) =>
        {
            string path = Path.Combine(_applicationDirectory, "trace.log");
            string first = "[2026/12/02 01:02:03 Error] : Example.Source : Failed request\n"
                + "System.InvalidOperationException: outer\n ---> App.CustomException: inner\n"
                + "   at App.Worker.Run() in C:\\source\\Worker.cs:line 42\n"
                + "   at System.Threading.Tasks.Task.Run()\n"
                + "   --- End of inner exception stack trace ---\n";
            File.WriteAllText(path, first + Entry("Second plain message"));
            OpenFile(application, automation, window, path);
            WaitForStatus(window, "Entries: 2 / 2 | Warnings: 0");
            string original = FindElement(window, "EntryMessage").AsTextBox().Text;
            Assert.Contains("App.Worker.Run()", original);
            FindElement(window, "FormattedTraceTab").AsTabItem().Select();
            AutomationElement formatted = FindElement(window, "FormattedTrace");
            Assert.True(formatted.Patterns.Text.IsSupported);
            Assert.Contains("App.CustomException: inner", formatted.Patterns.Text.Pattern.DocumentRange.GetText(-1));
            formatted.Patterns.Text.Pattern.DocumentRange.Select();
            Assert.Contains("Worker.cs:line 42", formatted.Patterns.Text.Pattern.GetSelection().Single().GetText(-1));
            FindElement(window, "EntriesGrid").AsGrid().Rows[1].Select();
            Retry.WhileFalse(() => formatted.Patterns.Text.Pattern.DocumentRange.GetText(-1).Contains("Second plain message", StringComparison.Ordinal),
                timeout: TimeSpan.FromSeconds(5), throwOnTimeout: true);
            Assert.DoesNotContain("App.CustomException", formatted.Patterns.Text.Pattern.DocumentRange.GetText(-1));
            FindElement(window, "EntriesGrid").AsGrid().Rows[0].Select();
            FindElement(window, "EntryDetailsTab").AsTabItem().Select();
            Assert.Equal(original, FindElement(window, "EntryMessage").AsTextBox().Text);
            FindElement(window, "RawEntryTab").AsTabItem().Select();
            Assert.Equal(first, FindElement(window, "RawEntryText").AsTextBox().Text);
            FindElement(window, "FormattedTraceTab").AsTabItem().Select();
        });
    }
}
