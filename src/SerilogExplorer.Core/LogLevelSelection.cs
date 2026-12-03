using CommunityToolkit.Mvvm.ComponentModel;
using Serilog.Events;

namespace SerilogExplorer.Core;

public sealed class LogLevelSelection(LogEventLevel level) : ObservableObject
{
    private bool isSelected = true;

    public LogEventLevel Level { get; } = level;

    public bool IsSelected
    {
        get => isSelected;
        set => SetProperty(ref isSelected, value);
    }
}
