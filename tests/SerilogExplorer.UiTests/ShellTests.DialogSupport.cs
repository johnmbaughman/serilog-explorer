using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using FlaUI.UIA3;

namespace SerilogExplorer.UiTests;

/// <summary>Shares owned-dialog lookup and bounded completion waits across desktop scenarios.</summary>
public sealed partial class ShellTests
{
    private static Window? FindOwnedWindow(Application application, UIA3Automation automation, Window owner, string title)
        => owner.FindFirstChild(cf => cf.ByControlType(ControlType.Window).And(cf.ByName(title)))?.AsWindow()
            ?? application.GetAllTopLevelWindows(automation).FirstOrDefault(item => item.Title == title);

    private static void WaitForOwnedWindowClosed(Application application, UIA3Automation automation, Window owner, string title)
        // UIA can time out while WPF removes an owned window; retry the lookup rather than declaring it closed or failing early.
        => Retry.WhileTrue(() => FindOwnedWindow(application, automation, owner, title) is not null,
            timeout: TimeSpan.FromSeconds(30), ignoreException: true, throwOnTimeout: true);

    private static void WaitUntil(Func<bool> condition)
        => Retry.WhileFalse(condition, timeout: TimeSpan.FromSeconds(10), throwOnTimeout: true);
}
