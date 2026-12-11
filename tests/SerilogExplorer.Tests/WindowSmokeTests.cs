using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Moq;
using Serilog;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Tests WPF theme initialization, bindings, and minimum-size layout.</summary>
public sealed partial class WindowSmokeTests
{
    /// <summary>Verifies: window supports theme bindings minimum layout and copyable details.</summary>
    [Fact]
    public void WindowSupportsThemeBindingsMinimumLayoutAndCopyableDetails()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SerilogExplorer-smoke-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(directory);
            var app = new App();
            try
            {
                app.InitializeComponent();
                ReadingPresentation.Apply(app.Resources, ReadingSettings.Default.Resolve(dark: false));
                var store = new ViewerSettingsStore(System.IO.Path.Combine(directory, "settings.json"));
                Assert.Throws<ArgumentNullException>(() => new MainWindow(null!, store));

                string text = "[2026/12/02 10:00:00 Error] : Example.Source : Example failure" + Environment.NewLine
                    + "System.InvalidOperationException: Details" + Environment.NewLine + "   at Example.Method()" + Environment.NewLine;
                var snapshot = new LogSnapshot("layout.log", text.Length, text.Length, new LogParser().Parse(text));
                using var viewModel = new MainViewModel(_ => new("layout.log", CompiledLogTemplate.Compile(ViewerSettings.Defaults.Templates[1])),
                    _ => DuplicateFileChoice.Cancel, (_, _) => Task.FromResult(snapshot), store, Mock.Of<ILogger>());
                var appearance = new AppearanceViewModel(AppearanceMode.Light,
                    mode => AppearancePresentation.Apply(app.Resources, ReadingSettings.Default, AppearanceViewModel.UsesDarkPalette(mode, false)),
                    mode => store.SetAppearance(mode), Mock.Of<ILogger>());
                var window = new MainWindow(viewModel, store, appearance);
                try
                {
                    window.Show();
                    Assert.Same(viewModel, window.DataContext);
                    Assert.Equal(viewModel.Title, window.Title);
                    Assert.NotNull(window.Style);
                    Assert.NotNull(window.FindResource("MaterialDesignWindow"));
                    viewModel.OpenCommand.ExecuteAsync(null).GetAwaiter().GetResult();
                    window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.DataBind);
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
                    window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    window.UpdateLayout();
                    Assert.Equal(760, window.ActualWidth);
                    Assert.Equal(600, window.ActualHeight);

                    foreach (string? id in new[] { "OpenLogFile", "RefreshLogFile", "ClearFilters", "SearchText",
                        "StartTime", "EndTime", "OpenFromTimestampPicker", "OpenToTimestampPicker", "EntriesGrid", "EntryMessage", "ViewerStatus" })
                    {
                        AssertWithinWindow(window, Find<FrameworkElement>(window, id));
                    }

                    foreach (CheckBox checkbox in Descendants(window).OfType<CheckBox>())
                    {
                        Assert.True(checkbox.Focusable);
                        AssertWithinWindow(window, checkbox);
                    }

                    TextBox message = Find<TextBox>(window, "EntryMessage");
                    Assert.True(message.ActualHeight >= 20, "The minimum layout must leave a readable message line.");
                    Assert.True(message.IsReadOnly);
                    message.SelectAll();
                    Assert.Equal(snapshot.Content.Entries[0].Message, message.SelectedText);
                    Assert.True(ApplicationCommands.Copy.CanExecute(null, message));
                    Assert.True(Find<TextBox>(window, "SearchText").Focusable);
                    DataGrid grid = Find<DataGrid>(window, "EntriesGrid");
                    Assert.Equal(3, grid.Columns.Count);
                    Assert.All(grid.Columns, column => Assert.True(column.ActualWidth > 0, $"{column.Header} column has no width"));
                    TextBlock severity = Assert.Single(Descendants(grid).OfType<TextBlock>(), block => block.Text == "Error");
                    Assert.Equal(FontWeights.Bold, severity.FontWeight);
                    Assert.Equal((Color)ColorConverter.ConvertFromString("#B91C1C"), Assert.IsType<SolidColorBrush>(severity.Foreground).Color);
                    Assert.True(Assert.IsType<SolidColorBrush>(severity.Foreground).IsFrozen);
                    ReadingPresentation.Apply(app.Resources, ReadingSettings.Default.Resolve(dark: true));
                    window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    Assert.Equal((Color)ColorConverter.ConvertFromString("#F87171"), Assert.IsType<SolidColorBrush>(severity.Foreground).Color);
                    ReadingPresentation.Apply(app.Resources, ReadingSettings.Default.Resolve(dark: false));
                    VerifyFormattedTrace(window, viewModel.SelectedTab!);
                    VerifyAppearance(window, appearance, viewModel.SelectedTab!, store, directory);
                    viewModel.SelectedTab!.CycleSort(LogSortColumn.Timestamp);
                    window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    Assert.Equal(System.ComponentModel.ListSortDirection.Ascending, grid.Columns[0].SortDirection);
                    viewModel.SelectedTab.AutoRefreshEnabled = true;
                    window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    Assert.All(grid.Columns, column => Assert.Null(column.SortDirection));
                    viewModel.SelectedTab.AutoRefreshEnabled = false;
                    window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    SaveMinimumLayout(window);
                    VerifyTimestampPicker(window, viewModel.SelectedTab);
                    VerifyTemplateEditor(window);
                    VerifyOpenLogWindow(window, store);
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
                System.IO.Directory.Delete(directory, true);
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

    private static void VerifyTemplateEditor(Window owner)
    {
        string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SerilogExplorer-layout-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(directory);
        var viewModel = new TemplateEditorViewModel(new ViewerSettingsStore(System.IO.Path.Combine(directory, "settings.json")));
        var editor = new TemplateEditorWindow(viewModel) { Owner = owner };
        try
        {
            editor.Show();
            editor.Width = editor.MinWidth;
            editor.Height = editor.MinHeight;
            editor.UpdateLayout();
            Assert.True(Find<TextBox>(editor, "TemplateText").IsReadOnly);
            viewModel.EditCommand.Execute(null);
            editor.UpdateLayout();
            TextBox text = Find<TextBox>(editor, "TemplateText");
            Assert.False(text.IsReadOnly);
            Assert.False(Find<ListBox>(editor, "TemplateList").IsEnabled);
            int levelPosition = text.Text.IndexOf("{Level:u3}", StringComparison.Ordinal);
            Assert.True(levelPosition >= 0);
            text.Select(levelPosition, "{Level:u3}".Length);
            Find<ComboBox>(editor, "TemplateComponents").SelectedIndex = 2;
            Find<Button>(editor, "InsertComponent").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Contains("{Level}", viewModel.TemplateText);
            Assert.DoesNotContain("{Level:u3}", viewModel.TemplateText);
            Assert.Equal(levelPosition + "{Level}".Length, text.SelectionStart);
            TextBox sample = Find<TextBox>(editor, "TemplateSample");
            Assert.True(sample.IsReadOnly);
            Assert.Contains("[Error]", sample.Text);
            sample.SelectAll();
            Assert.Equal(viewModel.SampleOutput, sample.SelectedText);
            Assert.True(ApplicationCommands.Copy.CanExecute(null, sample));
            editor.UpdateLayout();
            Assert.True(sample.TransformToAncestor(editor).Transform(new Point()).Y
                >= text.TransformToAncestor(editor).Transform(new Point(0, text.ActualHeight)).Y);
            foreach (string id in new[] { "TemplateList", "TemplateName", "TemplateText", "TemplateComponents",
                "InsertComponent", "TemplateSample", "SaveTemplate", "CancelTemplate", "CloseTemplates" })
            {
                AssertWithinWindow(editor, Find<FrameworkElement>(editor, id));
            }
            viewModel.TemplateText = "{Unknown}";
            editor.UpdateLayout();
            AssertWithinWindow(editor, Find<FrameworkElement>(editor, "TemplateValidation"));
            Assert.False(Find<Button>(editor, "SaveTemplate").IsEnabled);
        }
        finally
        {
            viewModel.CancelCommand.Execute(null);
            editor.Close();
            System.IO.Directory.Delete(directory, true);
        }
    }

    private static void VerifyOpenLogWindow(Window owner, ViewerSettingsStore store)
    {
        var model = new OpenLogViewModel(store);
        var dialog = new OpenLogWindow(model, store) { Owner = owner };
        try
        {
            dialog.Show();
            dialog.Width = dialog.MinWidth;
            dialog.Height = dialog.MinHeight;
            dialog.UpdateLayout();
            Assert.False(Find<Button>(dialog, "ConfirmOpenLog").IsEnabled);
            model.PathText = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "not-opened.log");
            dialog.UpdateLayout();
            Assert.True(Find<Button>(dialog, "ConfirmOpenLog").IsEnabled);
            foreach (string id in new[] { "OpenLogPath", "OpenLogTemplate", "BrowseLogFile", "ConfirmOpenLog", "CancelOpenLog" })
            {
                AssertWithinWindow(dialog, Find<FrameworkElement>(dialog, id));
            }
            model.SelectedTemplate = null;
            dialog.UpdateLayout();
            Assert.False(Find<Button>(dialog, "ConfirmOpenLog").IsEnabled);
            Assert.Null(dialog.Request);
        }
        finally
        {
            dialog.Close();
        }
    }

    private static T Find<T>(DependencyObject root, string id) where T : FrameworkElement
        => Assert.Single(Descendants(root).OfType<T>(), element => element.IsVisible && AutomationProperties.GetAutomationId(element) == id);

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
        Assert.True(element.ActualWidth > 0 && element.ActualHeight > 0,
            $"{AutomationProperties.GetAutomationId(element)} has size {element.ActualWidth} × {element.ActualHeight}");
        Rect bounds = element.TransformToAncestor(window).TransformBounds(new Rect(element.RenderSize));
        Assert.True(bounds.Left >= 0 && bounds.Top >= 0 && bounds.Right <= window.ActualWidth
            && bounds.Bottom <= window.ActualHeight, $"{AutomationProperties.GetAutomationId(element)} is outside the minimum window bounds: {bounds}");
    }

    private static void SaveMinimumLayout(Window window, string fileName = "minimum-tabs.png")
    {
        // Render the WPF visual directly so desktop DPI/capture coordinates cannot crop the layout evidence.
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        string directory = System.IO.Path.Combine(AppContext.BaseDirectory, "artifacts", "layout");
        System.IO.Directory.CreateDirectory(directory);
        using System.IO.FileStream file = System.IO.File.Create(System.IO.Path.Combine(directory, fileName));
        encoder.Save(file);
    }

}
