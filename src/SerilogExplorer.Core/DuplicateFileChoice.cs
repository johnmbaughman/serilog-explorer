namespace SerilogExplorer.Core;

/// <summary>Records the user's explicit decision when a file already has an open tab.</summary>
public enum DuplicateFileChoice
{
    /// <summary>Leaves the workspace unchanged.</summary>
    Cancel,
    /// <summary>Activates the identified existing tab without reading the file.</summary>
    Switch,
    /// <summary>Reads another independent tab using the identified tab's template choice.</summary>
    OpenAnother
}
