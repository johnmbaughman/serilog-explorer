using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Verifies the native calendar/time popup within the suite's single WPF application lifetime.</summary>
public sealed partial class WindowSmokeTests
{
    private static void VerifyTimestampPicker(Window window, LogViewModel model)
    {
        LogViewerView view = Assert.Single(Descendants(window).OfType<LogViewerView>());
        var popup = (Popup)view.FindName("TimestampPickerPopup");
        var panel = (FrameworkElement)popup.Child;
        model.AutoRefreshEnabled = true;
        Find<Button>(window, "OpenFromTimestampPicker").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        Assert.True(popup.IsOpen);
        Assert.True(model.AutoRefreshEnabled);
        Assert.Empty(model.StartText);
        TimestampPickerViewModel draft = Assert.IsType<TimestampPickerViewModel>(panel.DataContext);
        Assert.Equal(model.EarliestLogTimestamp!.Value.Date, draft.SelectedDate);
        Assert.Equal(24, Find<ComboBox>(panel, "TimestampHour").Items.Count);
        Assert.Equal(60, Find<ComboBox>(panel, "TimestampMinute").Items.Count);
        Calendar calendar = Find<Calendar>(panel, "TimestampCalendar");
        Assert.Null(calendar.DisplayDateStart);
        Assert.Null(calendar.DisplayDateEnd);
        SaveTimestampPopup(panel);
        draft.Minute = 30;
        Find<Button>(panel, "CancelTimestampPicker").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.False(popup.IsOpen);
        Assert.Empty(model.StartText);
        Assert.True(model.AutoRefreshEnabled);
        Find<Button>(window, "OpenFromTimestampPicker").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        draft = Assert.IsType<TimestampPickerViewModel>(panel.DataContext);
        draft.Hour = 10;
        draft.Minute = 0;
        Find<Button>(panel, "ApplyTimestampBound").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("2026/12/02 10:00", model.StartText);
        Assert.False(model.AutoRefreshEnabled);
        Find<Button>(window, "OpenToTimestampPicker").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        draft = Assert.IsType<TimestampPickerViewModel>(panel.DataContext);
        draft.SelectedDate = new DateTime(2025, 1, 1);
        Find<Button>(panel, "ApplyTimestampBound").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Contains("earlier than or equal", model.FilterError);
        Assert.Single(model.VisibleEntries);
        Find<Button>(window, "OpenToTimestampPicker").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        Find<Button>(panel, "ClearTimestampBound").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Empty(model.EndText);
        Assert.Empty(model.FilterError);
        model.AutoRefreshEnabled = true;
        Assert.Empty(model.StartText);
        Assert.Empty(model.EndText);
        model.AutoRefreshEnabled = false;
    }

    private static void SaveTimestampPopup(FrameworkElement panel, string fileName = "timestamp-popup.png")
    {
        panel.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(panel.ActualWidth), (int)Math.Ceiling(panel.ActualHeight),
            96, 96, PixelFormats.Pbgra32);
        bitmap.Render(panel);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        string directory = System.IO.Path.Combine(AppContext.BaseDirectory, "artifacts", "layout");
        System.IO.Directory.CreateDirectory(directory);
        using System.IO.FileStream file = System.IO.File.Create(System.IO.Path.Combine(directory, fileName));
        encoder.Save(file);
    }
}
