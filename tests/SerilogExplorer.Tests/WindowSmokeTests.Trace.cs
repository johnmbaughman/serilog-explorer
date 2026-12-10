using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

public sealed partial class WindowSmokeTests
{
    private static void VerifyFormattedTrace(Window window, LogViewModel model)
    {
        LogEntry original = Assert.IsType<LogEntry>(model.SelectedEntry);
        Find<TabItem>(window, "FormattedTraceTab").IsSelected = true;
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        FormattedTraceBox trace = Find<FormattedTraceBox>(window, "FormattedTrace");
        AssertWithinWindow(window, trace);
        foreach (string id in new[] { "EntryDetailsTab", "FormattedTraceTab", "RawEntryTab", "WarningsTab", "UnrecognizedTab" })
        {
            AssertWithinWindow(window, Find<TabItem>(window, id));
        }
        Assert.True(trace.IsReadOnly);
        Assert.False(trace.IsUndoEnabled);
        Assert.Equal(original.Message, trace.SourceText);
        Run[] runs = Assert.IsType<Paragraph>(Assert.Single(trace.Document.Blocks.Cast<Block>())).Inlines.OfType<Run>().ToArray();
        Assert.Equal(original.Message, string.Concat(runs.Select(run => run.Text)));
        Run heading = Assert.Single(runs, run => run.Text.StartsWith("System.InvalidOperationException", StringComparison.Ordinal));
        Assert.Equal(FontWeights.Bold, heading.FontWeight);
        Assert.Equal((Color)ColorConverter.ConvertFromString("#B91C1C"), Assert.IsType<SolidColorBrush>(heading.Foreground).Color);
        trace.SelectAll();
        Assert.Contains("Example.Method()", trace.Selection.Text);
        SaveMinimumLayout(window, "formatted-trace.png");
        model.SelectedEntry = null;
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        Assert.Empty(Assert.IsType<Paragraph>(Assert.Single(trace.Document.Blocks.Cast<Block>())).Inlines);
        model.SelectedEntry = original;
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        Assert.Equal(original.Message, trace.SourceText);
        Find<TabItem>(window, "EntryDetailsTab").IsSelected = true;
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        Assert.Equal(original.Message, Find<TextBox>(window, "EntryMessage").Text);
        Find<TabItem>(window, "RawEntryTab").IsSelected = true;
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        Assert.Equal(original.RawText, Find<TextBox>(window, "RawEntryText").Text);
        Find<TabItem>(window, "EntryDetailsTab").IsSelected = true;
    }
}
