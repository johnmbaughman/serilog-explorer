using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Moq;
using Serilog;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Tests WPF theme initialization, bindings, and minimum-size layout.</summary>
public sealed class WindowSmokeTests
{
    /// <summary>Verifies: window supports theme bindings minimum layout and copyable details.</summary>
    [Fact]
    public void WindowSupportsThemeBindingsMinimumLayoutAndCopyableDetails()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var app = new App();
            try
            {
                app.InitializeComponent();
                Assert.Throws<ArgumentNullException>(() => new MainWindow(null!));

                string text = "[2026/12/02 10:00:00 Error] : Example.Source : Example failure" + Environment.NewLine
                    + "System.InvalidOperationException: Details" + Environment.NewLine + "   at Example.Method()" + Environment.NewLine;
                var snapshot = new LogSnapshot("layout.log", text.Length, text.Length, new LogParser().Parse(text));
                using var viewModel = new MainViewModel(() => "layout.log",
                    (_, _) => Task.FromResult(snapshot), Mock.Of<ILogger>());
                var window = new MainWindow(viewModel);
                try
                {
                    window.Show();
                    Assert.Same(viewModel, window.DataContext);
                    Assert.Equal(viewModel.Title, window.Title);
                    Assert.NotNull(window.Style);
                    Assert.NotNull(window.FindResource("MaterialDesignWindow"));
                    viewModel.OpenCommand.ExecuteAsync(null).GetAwaiter().GetResult();
                    window.UpdateLayout();

                    TabItem rawTab = Find<TabItem>(window, "RawEntryTab");
                    rawTab.IsSelected = true;
                    window.UpdateLayout();
                    TextBox raw = Find<TextBox>(window, "RawEntryText");
                    Assert.True(raw.IsReadOnly);
                    raw.SelectAll();
                    Assert.Equal(text, raw.SelectedText);
                    Assert.True(ApplicationCommands.Copy.CanExecute(null, raw));
                    // Verify copy availability without changing the user's clipboard.
                    Find<TabItem>(window, "EntryDetailsTab").IsSelected = true;
                    window.Width = window.MinWidth;
                    window.Height = window.MinHeight;
                    window.UpdateLayout();
                    Assert.Equal(760, window.ActualWidth);
                    Assert.Equal(600, window.ActualHeight);

                    foreach (string? id in new[] { "OpenLogFile", "RefreshLogFile", "ClearFilters", "SearchText",
                        "StartTime", "EndTime", "EntriesGrid", "EntryMessage", "ViewerStatus" })
                    {
                        AssertWithinWindow(window, Find<FrameworkElement>(window, id));
                    }

                    foreach (CheckBox checkbox in Descendants(window).OfType<CheckBox>())
                    {
                        Assert.True(checkbox.Focusable);
                        AssertWithinWindow(window, checkbox);
                    }

                    TextBox message = Find<TextBox>(window, "EntryMessage");
                    Assert.True(message.IsReadOnly);
                    message.SelectAll();
                    Assert.Equal(snapshot.Content.Entries[0].Message, message.SelectedText);
                    Assert.True(ApplicationCommands.Copy.CanExecute(null, message));
                    Assert.True(Find<TextBox>(window, "SearchText").Focusable);
                }
                finally
                {
                    window.Close();
                }
            }
            catch (Exception exception)
            {
                failure = exception;
            }
            finally
            {
                app.Shutdown();
            }
        })
        { IsBackground = true };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "WPF window smoke test timed out.");
        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    private static T Find<T>(DependencyObject root, string id) where T : FrameworkElement
        => Assert.Single(Descendants(root).OfType<T>(), element => AutomationProperties.GetAutomationId(element) == id);

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (DependencyObject descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    private static void AssertWithinWindow(Window window, FrameworkElement element)
    {
        Assert.True(element.IsVisible);
        Assert.True(element.ActualWidth > 0 && element.ActualHeight > 0);
        Rect bounds = element.TransformToAncestor(window).TransformBounds(new Rect(element.RenderSize));
        Assert.True(bounds.Left >= 0 && bounds.Top >= 0 && bounds.Right <= window.ActualWidth
            && bounds.Bottom <= window.ActualHeight, $"{AutomationProperties.GetAutomationId(element)} is outside the minimum window bounds: {bounds}");
    }
}
