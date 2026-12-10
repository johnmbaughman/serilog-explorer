using System.Collections.Immutable;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SerilogExplorer.Core;

/// <summary>Owns an unapplied calendar/hour/minute selection without changing a file tab or its watching state.</summary>
public sealed partial class TimestampPickerViewModel : ObservableObject
{
    /// <summary>Seeds a draft from an existing valid bound, the matching end of the log range, or today's date.</summary>
    /// <param name="bound">The current bound text; invalid or blank text uses range guidance.</param>
    /// <param name="isUpperBound">Whether to seed from the latest rather than earliest log timestamp.</param>
    /// <param name="earliest">The earliest parsed wall-clock timestamp in the loaded snapshot, if any.</param>
    /// <param name="latest">The latest parsed wall-clock timestamp in the loaded snapshot, if any.</param>
    public TimestampPickerViewModel(string bound, bool isUpperBound, DateTime? earliest, DateTime? latest)
    {
        ArgumentNullException.ThrowIfNull(bound);
        DateTime seed = LogFilter.TryParseBound(bound, isUpperBound, out DateTime? parsed) && parsed.HasValue
            ? parsed.Value : (isUpperBound ? latest : earliest) ?? DateTime.Today;
        SelectedDate = seed.Date;
        InitialDisplayDate = seed.Date;
        Hour = seed.Hour;
        Minute = seed.Minute;
        Heading = isUpperBound ? "To date and time" : "From date and time";
        RangeGuidance = earliest.HasValue && latest.HasValue
            ? $"Log range: {earliest.Value.ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture)} – {latest.Value.ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture)}. Outside dates are allowed."
            : "No timestamped entries were recognized with the selected template. Check its fields. Any date may be selected; today's date is only a starting point.";
    }

    /// <summary>Gets the bound being edited.</summary>
    public string Heading { get; }

    /// <summary>Gets the calendar month initially displayed for this draft.</summary>
    public DateTime InitialDisplayDate { get; }

    /// <summary>Gets loaded-log range guidance without restricting selectable dates.</summary>
    public string RangeGuidance { get; }

    /// <summary>Gets the 24 selectable wall-clock hours.</summary>
    public ImmutableArray<int> Hours { get; } = Enumerable.Range(0, 24).ToImmutableArray();

    /// <summary>Gets the 60 selectable minutes; seconds and fractions have no picker controls.</summary>
    public ImmutableArray<int> Minutes { get; } = Enumerable.Range(0, 60).ToImmutableArray();

    /// <summary>Gets or sets the draft calendar date.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanApply))]
    public partial DateTime? SelectedDate { get; set; }

    /// <summary>Gets or sets the draft hour, valid from zero through 23.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanApply))]
    public partial int Hour { get; set; }

    /// <summary>Gets or sets the draft minute, valid from zero through 59.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanApply))]
    public partial int Minute { get; set; }

    /// <summary>Gets whether the complete draft can be applied.</summary>
    public bool CanApply => SelectedDate.HasValue && Hour is >= 0 and <= 23 && Minute is >= 0 and <= 59;

    /// <summary>Formats a validated draft at minute precision without applying it to a tab.</summary>
    /// <param name="bound">The invariant minute bound on success; blank on failure.</param>
    /// <returns>Whether the draft is complete and valid.</returns>
    public bool TryCreateBound(out string bound)
    {
        bound = CanApply ? SelectedDate!.Value.Date.AddHours(Hour).AddMinutes(Minute)
            .ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture) : "";
        return CanApply;
    }
}
