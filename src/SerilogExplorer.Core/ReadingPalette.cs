using System.Collections.Immutable;

namespace SerilogExplorer.Core;

/// <summary>Contains resolved opaque text colors, independent of UI framework and mutable configuration.</summary>
public sealed class ReadingPalette
{
    private readonly ImmutableDictionary<ReadingColorRole, string> _colors;

    /// <summary>Creates a complete palette from validated semantic colors.</summary>
    /// <param name="colors">Every role's normalized six-digit RGB value.</param>
    internal ReadingPalette(ImmutableDictionary<ReadingColorRole, string> colors) => _colors = colors;

    /// <summary>Gets a resolved RGB hex value for a semantic reading role.</summary>
    /// <param name="role">The desired severity or trace role.</param>
    /// <returns>The normalized opaque color.</returns>
    public string ColorFor(ReadingColorRole role) => _colors.TryGetValue(role, out string? color)
        ? color : throw new ArgumentOutOfRangeException(nameof(role));

    /// <summary>Creates the approved light or dark palette with hard-coded defaults.</summary>
    /// <param name="dark">Whether to use the approved dark-background variants.</param>
    /// <returns>A complete immutable palette.</returns>
    public static ReadingPalette Defaults(bool dark)
    {
        string[] levels = dark
            ? ["#94A3B8", "#60A5FA", "#4ADE80", "#FBBF24", "#F87171", "#C084FC"]
            : ["#475569", "#1D4ED8", "#166534", "#854D0E", "#B91C1C", "#7E22CE"];
        ImmutableDictionary<ReadingColorRole, string>.Builder colors = ImmutableDictionary.CreateBuilder<ReadingColorRole, string>();
        for (int index = 0; index < levels.Length; index++)
        {
            colors[(ReadingColorRole)index] = levels[index];
        }
        colors[ReadingColorRole.Exception] = levels[4];
        colors[ReadingColorRole.ApplicationFrame] = levels[1];
        colors[ReadingColorRole.FrameworkFrame] = dark ? "#B0BAC7" : "#475569";
        colors[ReadingColorRole.SourceLocation] = dark ? "#B0BAC7" : "#475569";
        return new(colors.ToImmutable());
    }

    /// <summary>Overlays validated configuration without changing this palette.</summary>
    /// <param name="overrides">Only explicitly supplied valid role colors.</param>
    /// <returns>A complete resolved palette.</returns>
    internal ReadingPalette WithOverrides(ImmutableDictionary<ReadingColorRole, string> overrides)
        => new(_colors.SetItems(overrides));
}
