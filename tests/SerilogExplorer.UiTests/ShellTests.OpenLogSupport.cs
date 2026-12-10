using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;

namespace SerilogExplorer.UiTests;

/// <summary>Shares Open Log, owned native picker, and acceptance helpers across desktop workflows.</summary>
public sealed partial class ShellTests
{
    private static void OpenFile(Application application, UIA3Automation automation, Window window, string? path,
        bool useKeyboardShortcut = false, string templateName = "Serilog Explorer")
    {
        Window selection = OpenSelection(application, automation, window, useKeyboardShortcut);
        BrowseLog(application, automation, selection, path);
        if (path is null)
        {
            FindElement(selection, "CancelOpenLog").AsButton().Invoke();
        }
        else
        {
            FindElement(selection, "OpenLogTemplate").AsComboBox().Select(templateName);
            FindElement(selection, "ConfirmOpenLog").AsButton().Invoke();
        }
        WaitForOwnedWindowClosed(application, automation, window, "Open Log");
    }

    private static Window OpenSelection(Application application, UIA3Automation automation, Window window, bool useKeyboardShortcut = false)
    {
        if (useKeyboardShortcut)
        {
            AutomationElement search = window.FindFirstDescendant(cf => cf.ByAutomationId("SearchText"))
                ?? FindElement(window, "OpenLogFile");
            search.Focus();
            WaitUntil(() => search.Properties.HasKeyboardFocus.ValueOrDefault);
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_O);
        }
        else
        {
            FindElement(window, "OpenLogFile").AsButton().Invoke();
        }
        return Retry.WhileNull(() => FindOwnedWindow(application, automation, window, "Open Log"),
            timeout: TimeSpan.FromSeconds(30), ignoreException: true, throwOnTimeout: true).Result!;
    }

    private static void BrowseLog(Application application, UIA3Automation automation, Window selection, string? path)
    {
        FindElement(selection, "BrowseLogFile").AsButton().Invoke();
        Window dialog = Retry.WhileNull(() => FindOwnedWindow(application, automation, selection, "Open log file"),
            timeout: TimeSpan.FromSeconds(30), ignoreException: true, throwOnTimeout: true).Result!;
        if (path is null)
        {
            dialog.Patterns.Window.Pattern.Close();
        }
        else
        {
            AutomationElement filename = FindElement(dialog, "1148");
            AutomationElement? edit = filename.ControlType == FlaUI.Core.Definitions.ControlType.Edit ? filename
                : filename.FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Edit));
            Assert.NotNull(edit);
            edit.AsTextBox().Text = path;
            WaitUntil(() => edit.AsTextBox().Text == path);
            edit.Focus();
            WaitUntil(() => edit.Properties.HasKeyboardFocus.ValueOrDefault);
            Keyboard.Type(VirtualKeyShort.RETURN);
        }
        WaitForOwnedWindowClosed(application, automation, selection, "Open log file");
    }

    private static void ConfirmSelection(Application application, UIA3Automation automation, Window main, Window selection)
    {
        WaitUntil(() => FindElement(selection, "ConfirmOpenLog").IsEnabled);
        FindElement(selection, "ConfirmOpenLog").AsButton().Invoke();
        WaitForOwnedWindowClosed(application, automation, main, "Open Log");
    }

    private void CaptureOpenSelection(Window selection)
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "artifacts", "ui-tests", "OpenLog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        SaveDiagnostics(selection, directory);
        output.WriteLine("Open Log artifacts: " + directory);
    }
}
