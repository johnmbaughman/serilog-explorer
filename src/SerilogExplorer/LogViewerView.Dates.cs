using System.Windows;
using System.Windows.Input;
using SerilogExplorer.Core;

namespace SerilogExplorer;

/// <summary>Edits date/time bounds in an isolated popup draft, applying only an explicit minute-level choice.</summary>
public partial class LogViewerView
{
    private bool _editingUpperBound;

    private void OpenFromTimestampPicker(object sender, RoutedEventArgs e) => OpenTimestampPicker(false);
    private void OpenToTimestampPicker(object sender, RoutedEventArgs e) => OpenTimestampPicker(true);

    private void OpenTimestampPicker(bool isUpperBound)
    {
        _editingUpperBound = isUpperBound;
        TimestampPickerPanel.DataContext = new TimestampPickerViewModel(isUpperBound ? _viewModel.EndText : _viewModel.StartText,
            isUpperBound, _viewModel.EarliestLogTimestamp, _viewModel.LatestLogTimestamp);
        TimestampPickerPopup.PlacementTarget = isUpperBound ? ToTimestampField : FromTimestampField;
        TimestampPickerPopup.IsOpen = true;
    }

    private void TimestampPickerOpened(object? sender, EventArgs e) => PickerCalendar.Focus();

    private void ApplyTimestampBound(object sender, RoutedEventArgs e)
    {
        if (TimestampPickerPanel.DataContext is TimestampPickerViewModel draft && draft.TryCreateBound(out string bound))
        {
            SetTimestampBound(bound);
        }
    }

    private void ClearTimestampBound(object sender, RoutedEventArgs e) => SetTimestampBound("");

    private void SetTimestampBound(string bound)
    {
        if (_editingUpperBound)
        {
            _viewModel.EndText = bound;
        }
        else
        {
            _viewModel.StartText = bound;
        }
        CloseTimestampPicker();
    }

    private void CancelTimestampPicker(object sender, RoutedEventArgs e) => CloseTimestampPicker();

    private void TimestampPickerKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseTimestampPicker();
        }
    }

    private void CloseTimestampPicker()
    {
        TimestampPickerPopup.IsOpen = false;
        (_editingUpperBound ? ToTimestampField : FromTimestampField).Children.OfType<System.Windows.Controls.TextBox>().First().Focus();
    }
}
