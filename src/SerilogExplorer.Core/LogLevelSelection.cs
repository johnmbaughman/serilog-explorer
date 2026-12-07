using CommunityToolkit.Mvvm.ComponentModel;
using Serilog.Events;

namespace SerilogExplorer.Core;

/// <summary>An observable selection for one exact Serilog severity.</summary>
/// <param name="level">The severity represented by this selection.</param>
public sealed partial class LogLevelSelection(LogEventLevel level) : ObservableObject
{
    /// <summary>Gets the exact severity represented by this selection.</summary>
    public LogEventLevel Level { get; } = level;

    /// <summary>Gets or sets whether entries of this severity are included by the filter.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; } = true;
}
