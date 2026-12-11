using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using SerilogExplorer.Core;

namespace SerilogExplorer;

/// <summary>Hosts independent file views and the shared template editor in one workspace.</summary>
public partial class MainWindow : Window
{
    private readonly ViewerSettingsStore _settingsStore;
    private readonly MainViewModel _viewModel;
    private readonly Dictionary<LogViewModel, TabItem> _views = [];
    private bool _synchronizingTabs;

    /// <summary>Initializes the themed workspace and observes its tab ownership.</summary>
    /// <param name="viewModel">The window's file-tab and command owner.</param>
    /// <param name="settingsStore">The shared catalog transaction owner.</param>
    /// <param name="appearance">The application appearance selector, omitted by isolated non-appearance fixtures.</param>
    public MainWindow(MainViewModel viewModel, ViewerSettingsStore settingsStore, AppearanceViewModel? appearance = null)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(settingsStore);
        InitializeComponent();
        _viewModel = viewModel;
        _settingsStore = settingsStore;
        DataContext = viewModel;
        AppearancePanel.DataContext = appearance;
        AppearanceWarning.DataContext = appearance;
        AppearancePanel.Visibility = appearance is null ? Visibility.Collapsed : Visibility.Visible;
        ((INotifyCollectionChanged)viewModel.Tabs).CollectionChanged += TabsChanged;
        viewModel.PropertyChanged += WorkspaceChanged;
        SynchronizeTabs();
    }

    private void TabsChanged(object? sender, NotifyCollectionChangedEventArgs e) => SynchronizeTabs();

    private void SynchronizeTabs()
    {
        _synchronizingTabs = true;
        try
        {
            foreach (LogViewModel removed in _views.Keys.Where(tab => !_viewModel.Tabs.Contains(tab)).ToArray())
            {
                TabItem item = _views[removed];
                (item.Content as LogViewerView)?.Dispose();
                FileTabs.Items.Remove(item);
                item.Content = null;
                _views.Remove(removed);
            }
            foreach (LogViewModel tab in _viewModel.Tabs.Where(tab => !_views.ContainsKey(tab)))
            {
                var item = new TabItem
                {
                    DataContext = tab,
                    Header = tab,
                    HeaderTemplate = (DataTemplate)FindResource("FileTabHeader"),
                    Content = new LogViewerView(tab)
                };
                item.SetBinding(ToolTipProperty, new Binding(nameof(LogViewModel.TabToolTip)));
                item.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(LogViewModel.TabTitle)));
                AutomationProperties.SetAutomationId(item, "FileTab");
                _views.Add(tab, item);
                FileTabs.Items.Add(item);
            }
            FileTabs.SelectedItem = _viewModel.SelectedTab is { } selected && _views.TryGetValue(selected, out TabItem? view)
                ? view : null;
        }
        finally
        {
            _synchronizingTabs = false;
        }
    }

    private void WorkspaceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.SelectedTab))
        {
            SynchronizeTabs();
        }
    }

    private void SelectFileTab(object sender, SelectionChangedEventArgs e)
    {
        if (!_synchronizingTabs && e.OriginalSource == FileTabs)
        {
            _viewModel.SelectedTab = (FileTabs.SelectedItem as TabItem)?.DataContext as LogViewModel;
        }
    }

    private void CloseFileTab(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: LogViewModel tab })
        {
            _viewModel.CloseTab(tab);
            e.Handled = true;
        }
    }

    private void ManageTemplates(object sender, RoutedEventArgs e)
        => new TemplateEditorWindow(new TemplateEditorViewModel(_settingsStore)) { Owner = this }.ShowDialog();

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        ((INotifyCollectionChanged)_viewModel.Tabs).CollectionChanged -= TabsChanged;
        _viewModel.PropertyChanged -= WorkspaceChanged;
        _viewModel.Dispose();
        foreach (TabItem item in _views.Values)
        {
            (item.Content as LogViewerView)?.Dispose();
        }
        base.OnClosed(e);
    }
}
