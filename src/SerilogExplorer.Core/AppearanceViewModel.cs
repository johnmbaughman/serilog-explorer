using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using Serilog;

namespace SerilogExplorer.Core;

/// <summary>Applies appearance choices immediately and persists only explicit user changes.</summary>
public sealed partial class AppearanceViewModel : ObservableObject
{
    private readonly Action<AppearanceMode> _apply;
    private readonly Action<AppearanceMode> _save;
    private readonly ILogger _logger;

    /// <summary>Gets or sets the selected appearance; failed persistence leaves the session choice active.</summary>
    [ObservableProperty]
    private AppearanceMode _mode;

    /// <summary>Gets or sets feedback when the current appearance choice could not be saved.</summary>
    [ObservableProperty]
    private string _saveWarning = "";

    /// <summary>Creates the selector without rewriting settings during startup.</summary>
    /// <param name="initial">The saved mode, or Light for older/unavailable settings.</param>
    /// <param name="apply">Applies the mode on the UI thread without changing file-tab state.</param>
    /// <param name="save">Persists only the mode in the current settings transaction.</param>
    /// <param name="logger">Receives nonfatal persistence failures.</param>
    public AppearanceViewModel(AppearanceMode initial, Action<AppearanceMode> apply, Action<AppearanceMode> save, ILogger logger)
    {
        if (!Enum.IsDefined(initial))
        {
            throw new ArgumentOutOfRangeException(nameof(initial));
        }
        ArgumentNullException.ThrowIfNull(apply);
        ArgumentNullException.ThrowIfNull(save);
        ArgumentNullException.ThrowIfNull(logger);
        _apply = apply;
        _save = save;
        _logger = logger;
        _mode = initial;
        _apply(initial);
    }

    /// <summary>Gets the three supported toolbar choices in display order.</summary>
    public ImmutableArray<AppearanceMode> Modes { get; } = [AppearanceMode.Light, AppearanceMode.Dark, AppearanceMode.System];

    /// <summary>Resolves the selected base palette, using Light when the Windows preference is unavailable.</summary>
    /// <param name="mode">The supported explicit or system-following choice.</param>
    /// <param name="systemDark">The current Windows preference, or null when it cannot be read.</param>
    /// <returns>Whether dark backgrounds and their paired reading defaults should be used.</returns>
    public static bool UsesDarkPalette(AppearanceMode mode, bool? systemDark) => mode switch
    {
        AppearanceMode.Light => false,
        AppearanceMode.Dark => true,
        AppearanceMode.System => systemDark ?? false,
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    /// <summary>Reapplies the Windows preference only while System is selected; no preference is saved.</summary>
    public void SystemAppearanceChanged()
    {
        if (Mode == AppearanceMode.System)
        {
            _apply(Mode);
        }
    }

    partial void OnModeChanging(AppearanceMode value)
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }
    }

    partial void OnModeChanged(AppearanceMode value)
    {
        _apply(value);
        try
        {
            _save(value);
            SaveWarning = "";
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            SaveWarning = $"Appearance changed for this session, but the choice could not be saved. {exception.Message}";
            _logger.Warning(exception, "Could not save appearance {AppearanceMode}", value);
        }
    }
}
