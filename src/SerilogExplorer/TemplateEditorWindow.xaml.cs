using System.ComponentModel;
using System.Windows;
using SerilogExplorer.Core;

namespace SerilogExplorer;

/// <summary>Displays catalog drafts and delegates persistence and preview state to the editor view model.</summary>
public partial class TemplateEditorWindow : Window
{
    private readonly TemplateEditorViewModel _viewModel;

    /// <summary>Binds the editor to its catalog state and protects unsaved drafts on close.</summary>
    /// <param name="viewModel">The catalog editor to display.</param>
    public TemplateEditorWindow(TemplateEditorViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
    }

    private void InsertComponent(object sender, RoutedEventArgs e)
    {
        if (_viewModel.HasDraft && ComponentList.SelectedItem is TemplateComponent component)
        {
            int position = TemplateInput.SelectionStart;
            TemplateInput.SelectedText = component.Token;
            TemplateInput.Select(position + component.Token.Length, 0);
            TemplateInput.Focus();
        }
    }

    /// <inheritdoc />
    protected override void OnClosing(CancelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (_viewModel.HasUnsavedChanges && MessageBox.Show(this,
            "Discard the unsaved template draft? Saved catalog changes will be kept.", "Unsaved template",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            e.Cancel = true;
        }
        base.OnClosing(e);
    }
}
