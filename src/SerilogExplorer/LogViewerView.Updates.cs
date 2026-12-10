using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using SerilogExplorer.Core;

namespace SerilogExplorer;

/// <summary>Schedules per-tab change checks and restores presentation after automatic snapshot replacement.</summary>
public partial class LogViewerView
{
    private bool _pendingViewport;
    private double _verticalOffset;
    private double _horizontalOffset;

    private async void CheckForUpdates(object? sender, EventArgs e)
    {
        if (!_disposed)
        {
            await _viewModel.CheckForUpdatesAsync();
        }
    }

    private void CaptureViewport(object? sender, PropertyChangingEventArgs e)
    {
        if (e.PropertyName != nameof(LogViewModel.Snapshot))
        {
            return;
        }
        _pendingViewport = _viewModel.IsAutoRefreshing;
        if (_pendingViewport && FindScrollViewer(EntriesGrid) is { } scroll)
        {
            _verticalOffset = scroll.VerticalOffset;
            _horizontalOffset = scroll.HorizontalOffset;
        }
    }

    private void ViewerStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(LogViewModel.SortColumn) or nameof(LogViewModel.SortDescending))
        {
            UpdateSortGlyphs();
        }
        if (e.PropertyName == nameof(LogViewModel.VisibleEntries))
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(UpdateSortGlyphs));
        }
        if (e.PropertyName == nameof(LogViewModel.AutoRefreshEnabled))
        {
            _timer.IsEnabled = _viewModel.AutoRefreshEnabled;
        }
        if ((e.PropertyName is nameof(LogViewModel.AutoRefreshEnabled) or nameof(LogViewModel.FollowNewest))
            && _viewModel.AutoRefreshEnabled && _viewModel.FollowNewest)
        {
            _pendingViewport = true;
        }
        if (_pendingViewport && (e.PropertyName is nameof(LogViewModel.Snapshot)
            or nameof(LogViewModel.AutoRefreshEnabled) or nameof(LogViewModel.FollowNewest)))
        {
            ScheduleViewport();
        }
    }

    private void RestoreViewport(object sender, RoutedEventArgs e)
    {
        if (_pendingViewport)
        {
            ScheduleViewport();
        }
    }

    private void ScheduleViewport()
        => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(ApplyViewport));

    private void ApplyViewport()
    {
        if (_disposed || !_pendingViewport || !IsVisible)
        {
            return;
        }
        EntriesGrid.UpdateLayout();
        if (_viewModel.AutoRefreshEnabled && _viewModel.FollowNewest && _viewModel.SelectedEntry is { } newest)
        {
            EntriesGrid.ScrollIntoView(newest);
        }
        else if (FindScrollViewer(EntriesGrid) is { } scroll)
        {
            scroll.ScrollToVerticalOffset(_verticalOffset);
            scroll.ScrollToHorizontalOffset(_horizontalOffset);
        }
        _pendingViewport = false;
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        if (root is ScrollViewer scroll)
        {
            return scroll;
        }
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            if (FindScrollViewer(VisualTreeHelper.GetChild(root, index)) is { } found)
            {
                return found;
            }
        }
        return null;
    }
}
