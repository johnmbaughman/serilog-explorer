using System.ComponentModel;
using System.Windows.Controls;
using SerilogExplorer.Core;

namespace SerilogExplorer;

/// <summary>Routes header clicks through tab-owned ordering and displays matching column glyphs.</summary>
public partial class LogViewerView
{
    private void SortEntries(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        if (Enum.TryParse(e.Column.SortMemberPath, out LogSortColumn column))
        {
            _viewModel.CycleSort(column);
            UpdateSortGlyphs();
        }
    }

    private void UpdateSortGlyphs()
    {
        foreach (DataGridColumn column in EntriesGrid.Columns)
        {
            column.SortDirection = column.SortMemberPath == _viewModel.SortColumn.ToString()
                ? _viewModel.SortDescending ? ListSortDirection.Descending : ListSortDirection.Ascending : null;
        }
    }
}
