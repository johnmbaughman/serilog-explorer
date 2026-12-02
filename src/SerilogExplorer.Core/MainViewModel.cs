using CommunityToolkit.Mvvm.ComponentModel;

namespace SerilogExplorer.Core;

public sealed class MainViewModel : ObservableObject
{
    public string Title => "Serilog Explorer";

    public string Status => "No log file loaded";

    public string Description => "The application foundation is ready. File loading and browsing are coming in the next stages.";
}
