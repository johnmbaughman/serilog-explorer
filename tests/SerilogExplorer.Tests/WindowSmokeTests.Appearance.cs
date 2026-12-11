using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

public sealed partial class WindowSmokeTests
{
    private static void VerifyAppearance(Window window, AppearanceViewModel appearance, LogViewModel model, ViewerSettingsStore store, string directory)
    {
        LogEntry? original = model.SelectedEntry;
        string search = model.SearchText;
        ComboBox selector = Find<ComboBox>(window, "AppearanceMode");
        AssertWithinWindow(window, selector);
        Assert.Equal(3, selector.Items.Count);
        appearance.Mode = AppearanceMode.Dark;
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        Assert.Equal(AppearanceMode.Dark, selector.SelectedItem);
        Assert.True(Assert.IsType<SolidColorBrush>(window.Background).Color.R < 128);
        Assert.Equal((Color)ColorConverter.ConvertFromString("#9FA8DA"),
            Assert.IsType<SolidColorBrush>(window.FindResource("MaterialDesign.Brush.Primary")).Color);
        Assert.True(Assert.IsType<SolidColorBrush>(Find<TextBlock>(window, "ApplicationHeading").Foreground).Color.R > 128);
        Assert.True(Assert.IsType<SolidColorBrush>(Find<Button>(window, "OpenFromTimestampPicker").Foreground).Color.R > 128);
        Assert.True(Assert.IsType<SolidColorBrush>(Find<Button>(window, "OpenToTimestampPicker").Foreground).Color.R > 128);
        TextBox originalText = Find<TextBox>(window, "EntryMessage");
        Assert.True(Assert.IsType<SolidColorBrush>(originalText.Background).Color.R < 128);
        Assert.True(Assert.IsType<SolidColorBrush>(originalText.Foreground).Color.R > 128);
        Find<TabItem>(window, "FormattedTraceTab").IsSelected = true;
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        FormattedTraceBox trace = Find<FormattedTraceBox>(window, "FormattedTrace");
        Assert.True(Assert.IsType<SolidColorBrush>(trace.Background).Color.R < 128);
        Run[] runs = Assert.IsType<Paragraph>(Assert.Single(trace.Document.Blocks.Cast<Block>())).Inlines.OfType<Run>().ToArray();
        Assert.True(Assert.IsType<SolidColorBrush>(runs[0].Foreground).Color.R > 128);
        Run heading = Assert.Single(runs, run => run.Text.StartsWith("System.InvalidOperationException", StringComparison.Ordinal));
        Assert.Equal((Color)ColorConverter.ConvertFromString("#F87171"), Assert.IsType<SolidColorBrush>(heading.Foreground).Color);
        VerifyCapturedOverrides(window, heading, directory);
        Assert.True(Assert.IsType<SolidColorBrush>(window.Background).Color.R < 128);
        Assert.Equal((Color)ColorConverter.ConvertFromString("#F87171"), Assert.IsType<SolidColorBrush>(heading.Foreground).Color);
        VerifySelectionContrast(window);
        SaveMinimumLayout(window, "dark-trace.png");
        Find<TabItem>(window, "RawEntryTab").IsSelected = true;
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        TextBox raw = Find<TextBox>(window, "RawEntryText");
        Assert.True(Assert.IsType<SolidColorBrush>(raw.Foreground).Color.R > 128);
        Assert.True(Assert.IsType<SolidColorBrush>(raw.Background).Color.R < 128);
        Find<TabItem>(window, "EntryDetailsTab").IsSelected = true;
        LogViewerView view = Assert.Single(Descendants(window).OfType<LogViewerView>());
        var popup = (Popup)view.FindName("TimestampPickerPopup");
        Find<Button>(window, "OpenFromTimestampPicker").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        var panel = Assert.IsType<Border>(popup.Child);
        Assert.True(Assert.IsType<SolidColorBrush>(panel.Background).Color.R < 128);
        Assert.True(Assert.IsType<SolidColorBrush>(Find<TextBlock>(panel, "TimestampPickerHeading").Foreground).Color.R > 128);
        SaveTimestampPopup(panel, "dark-timestamp-popup.png");
        Find<Button>(panel, "CancelTimestampPicker").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var editor = new TemplateEditorWindow(new TemplateEditorViewModel(store)) { Owner = window };
        try
        {
            editor.Show();
            editor.UpdateLayout();
            TextBox sample = Find<TextBox>(editor, "TemplateSample");
            Assert.True(Assert.IsType<SolidColorBrush>(sample.Background).Color.R < 128);
            Assert.True(Assert.IsType<SolidColorBrush>(sample.Foreground).Color.R > 128);
            SaveMinimumLayout(editor, "dark-template-editor.png");
        }
        finally
        {
            editor.Close();
        }
        Assert.Same(original, model.SelectedEntry);
        Assert.Equal(search, model.SearchText);
        appearance.Mode = AppearanceMode.System;
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        Assert.True(Assert.IsType<SolidColorBrush>(window.Background).Color.R > 128);
        appearance.Mode = AppearanceMode.Light;
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        Assert.True(Assert.IsType<SolidColorBrush>(window.Background).Color.R > 128);
        Assert.True(Assert.IsType<SolidColorBrush>(originalText.Foreground).Color.R < 128);
        VerifySelectionContrast(window);
        Assert.Equal("", appearance.SaveWarning);
    }

    private static void VerifySelectionContrast(Window window)
    {
        DataGridRow row = Assert.Single(Descendants(Find<DataGrid>(window, "EntriesGrid")).OfType<DataGridRow>());
        Border border = Assert.IsType<Border>(row.Template.FindName("DGR_Border", row));
        Color background = Assert.IsType<SolidColorBrush>(border.Background).Color;
        Assert.Equal(Assert.IsType<SolidColorBrush>(window.FindResource("MaterialDesign.Brush.DataGrid.Selected")).Color, background);
        foreach (ReadingColorRole role in Enum.GetValues<ReadingColorRole>().Take(6))
        {
            Color foreground = Assert.IsType<SolidColorBrush>(window.FindResource($"Reading{role}Brush")).Color;
            double first = RelativeLuminance(foreground);
            double second = RelativeLuminance(background);
            double ratio = (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
            Assert.True(ratio >= 4.5, $"{role} default on selected row has only {ratio:F2}:1 contrast.");
        }
    }

    private static double RelativeLuminance(Color color)
    {
        static double Linear(byte channel)
        {
            double value = channel / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }

    private static void VerifyCapturedOverrides(Window window, Run heading, string directory)
    {
        string path = System.IO.Path.Combine(directory, "reading-overrides.json");
        System.IO.File.WriteAllText(path, """{"Reading":{"schemes":[{"name":"Default","error":"#123456","exception":"#abc"}]}}""");
        ReadingSettings captured = ReadingSettings.Load(path).Settings;
        System.IO.File.WriteAllText(path, "{}");
        foreach (bool dark in new[] { true, false })
        {
            AppearancePresentation.Apply(Application.Current.Resources, captured, dark);
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            Assert.Equal((Color)ColorConverter.ConvertFromString("#AABBCC"), Assert.IsType<SolidColorBrush>(heading.Foreground).Color);
            Assert.Equal((Color)ColorConverter.ConvertFromString("#123456"),
                Assert.IsType<SolidColorBrush>(window.FindResource("ReadingErrorBrush")).Color);
            Assert.Equal((Color)ColorConverter.ConvertFromString(dark ? "#94A3B8" : "#475569"),
                Assert.IsType<SolidColorBrush>(window.FindResource("ReadingVerboseBrush")).Color);
        }
        AppearancePresentation.Apply(Application.Current.Resources, ReadingSettings.Default, true);
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        window.UpdateLayout();
    }
}
