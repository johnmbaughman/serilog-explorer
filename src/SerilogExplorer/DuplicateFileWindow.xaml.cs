using System.Windows;
using SerilogExplorer.Core;

namespace SerilogExplorer;

/// <summary>Presents explicit duplicate-file actions without reading or changing any tab.</summary>
public partial class DuplicateFileWindow : Window
{
    /// <summary>Identifies the existing tab that Switch and Open another will use.</summary>
    /// <param name="existing">The matching tab selected by the workspace's deterministic duplicate policy.</param>
    public DuplicateFileWindow(LogViewModel existing)
    {
        ArgumentNullException.ThrowIfNull(existing);
        InitializeComponent();
        DataContext = existing;
    }

    /// <summary>Gets the explicit action; closing or canceling the dialog leaves the default Cancel result.</summary>
    public DuplicateFileChoice Choice { get; private set; }

    private void SwitchTab(object sender, RoutedEventArgs e)
    {
        Choice = DuplicateFileChoice.Switch;
        DialogResult = true;
    }

    private void OpenAnother(object sender, RoutedEventArgs e)
    {
        Choice = DuplicateFileChoice.OpenAnother;
        DialogResult = true;
    }
}
