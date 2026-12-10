using System.Collections.Immutable;
using Microsoft.Extensions.Configuration;

namespace SerilogExplorer.Core;

/// <summary>Captures an optional named color scheme once without writing configuration or changing log settings.</summary>
public sealed class ReadingSettings
{
    private readonly ImmutableDictionary<ReadingColorRole, string> _overrides;

    private ReadingSettings(string colorScheme, ImmutableDictionary<ReadingColorRole, string> overrides)
    {
        ColorScheme = colorScheme;
        _overrides = overrides;
    }

    /// <summary>Gets built-in reading defaults with no configured overrides.</summary>
    public static ReadingSettings Default { get; } = new("Default", ImmutableDictionary<ReadingColorRole, string>.Empty);

    /// <summary>Gets the selected configuration name, or Default after unavailable/ambiguous selection.</summary>
    public string ColorScheme { get; }

    /// <summary>Resolves the captured overrides over the correct hard-coded background palette.</summary>
    /// <param name="dark">Whether the application uses a dark background.</param>
    /// <returns>An immutable complete palette.</returns>
    public ReadingPalette Resolve(bool dark) => ReadingPalette.Defaults(dark).WithOverrides(_overrides);

    /// <summary>Reads optional startup configuration, returning usable defaults and warnings for invalid reading settings.</summary>
    /// <param name="path">The application JSON configuration path; no file is written.</param>
    /// <returns>The captured settings and any nonfatal reading warnings.</returns>
    public static ReadingSettingsResult Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        try
        {
            using var configuration = new ConfigurationManager();
            configuration.AddJsonFile(Path.GetFullPath(path), optional: true, reloadOnChange: false);
            return Read(configuration.GetSection("Reading"));
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or FormatException)
        {
            return new(Default, [$"Reading configuration could not be loaded; defaults are active. {exception.Message}"]);
        }
    }

    private static ReadingSettingsResult Read(IConfiguration section)
    {
        string name = section["colorScheme"]?.Trim() ?? "Default";
        IConfigurationSection[] matches = section.GetSection("schemes").GetChildren()
            .Where(item => string.Equals(item["name"]?.Trim(), name, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length == 0)
        {
            return string.Equals(name, "Default", StringComparison.OrdinalIgnoreCase)
                ? new(Default, []) : new(Default, [$"Reading color scheme '{name}' was not found; defaults are active."]);
        }
        if (matches.Length != 1)
        {
            return new(Default, [$"Reading color scheme '{name}' has duplicate names; defaults are active."]);
        }
        ImmutableDictionary<ReadingColorRole, string>.Builder colors = ImmutableDictionary.CreateBuilder<ReadingColorRole, string>();
        ImmutableArray<string>.Builder warnings = ImmutableArray.CreateBuilder<string>();
        foreach (IConfigurationSection item in matches[0].GetChildren())
        {
            if (string.Equals(item.Key, "name", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (!Enum.TryParse(item.Key, true, out ReadingColorRole role) || !Enum.IsDefined(role)
                || int.TryParse(item.Key, out _))
            {
                warnings.Add($"Unknown reading color role '{item.Key}' was ignored.");
                continue;
            }
            if (!TryNormalizeColor(item.Value, out string color))
            {
                warnings.Add($"Reading color '{item.Key}' must use #RGB or #RRGGBB; its default is active.");
                continue;
            }
            colors[role] = color;
        }
        return new(new(name, colors.ToImmutable()), warnings.ToImmutable());
    }

    private static bool TryNormalizeColor(string? value, out string color)
    {
        color = "";
        string text = value?.Trim() ?? "";
        if ((text.Length != 4 && text.Length != 7) || text[0] != '#' || !text.Skip(1).All(Uri.IsHexDigit))
        {
            return false;
        }
        color = text.Length == 4 ? $"#{text[1]}{text[1]}{text[2]}{text[2]}{text[3]}{text[3]}" : text;
        color = color.ToUpperInvariant();
        return true;
    }
}

/// <summary>Returns usable reading settings even when individual overrides are unavailable.</summary>
/// <param name="Settings">The validated snapshot of reading configuration.</param>
/// <param name="Warnings">Nonfatal diagnostics for ignored or unavailable overrides.</param>
public sealed record ReadingSettingsResult(ReadingSettings Settings, ImmutableArray<string> Warnings);
