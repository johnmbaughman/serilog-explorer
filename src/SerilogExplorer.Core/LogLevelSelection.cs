using CommunityToolkit.Mvvm.ComponentModel;
using Serilog.Events;

namespace SerilogExplorer.Core;

public sealed partial class LogLevelSelection(LogEventLevel level) : ObservableObject
{
    public LogEventLevel Level { get; } = level;

    [ObservableProperty]
    public partial bool IsSelected { get; set; } = true;
}
