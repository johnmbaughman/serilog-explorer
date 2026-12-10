namespace SerilogExplorer.Core;

/// <summary>Exposes range guidance from the complete loaded snapshot, independently of filters and ordering.</summary>
public sealed partial class LogViewModel
{
    /// <summary>Gets the earliest parsed wall-clock timestamp, or null when no entries were recognized.</summary>
    public DateTime? EarliestLogTimestamp => Entries.IsEmpty ? null : Entries.Min(entry => entry.Timestamp);

    /// <summary>Gets the latest parsed wall-clock timestamp, or null when no entries were recognized.</summary>
    public DateTime? LatestLogTimestamp => Entries.IsEmpty ? null : Entries.Max(entry => entry.Timestamp);
}
