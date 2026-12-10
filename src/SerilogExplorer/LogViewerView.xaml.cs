using System.Windows.Controls;
using System.Windows.Threading;
using SerilogExplorer.Core;

namespace SerilogExplorer;

/// <summary>Displays one file's filters, entries, details, and operation feedback in a reusable view.</summary>
public partial class LogViewerView : UserControl, IDisposable
{
    private readonly LogViewModel _viewModel;
    private readonly DispatcherTimer _timer;
    private bool _disposed;
    /// <summary>Initializes the file view and binds it to its independent viewer state.</summary>
    /// <param name="viewModel">The single-file state displayed by this view instance.</param>
    public LogViewerView(LogViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        _viewModel = viewModel;
        _timer = new(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += CheckForUpdates;
        _viewModel.PropertyChanging += CaptureViewport;
        _viewModel.PropertyChanged += ViewerStateChanged;
        Loaded += RestoreViewport;
        _timer.IsEnabled = viewModel.AutoRefreshEnabled;
    }

    /// <summary>Stops scheduling and releases view subscriptions without disposing the workspace-owned view model.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        TimestampPickerPopup.IsOpen = false;
        _timer.Stop();
        _timer.Tick -= CheckForUpdates;
        _viewModel.PropertyChanging -= CaptureViewport;
        _viewModel.PropertyChanged -= ViewerStateChanged;
        Loaded -= RestoreViewport;
    }
}
