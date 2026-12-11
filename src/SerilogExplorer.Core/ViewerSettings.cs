using System.Collections.Immutable;

namespace SerilogExplorer.Core;

/// <summary>A named Serilog output template in the saved catalog.</summary>
/// <param name="Name">The trimmed, case-insensitively unique catalog name.</param>
/// <param name="Template">The output template text, preserved exactly as entered.</param>
public sealed record LogTemplate(string Name, string Template);

/// <summary>A recent log path and its current template association.</summary>
/// <param name="Path">The normalized absolute path; the file need not still exist.</param>
/// <param name="TemplateName">The catalog name, or null when the associated template has been deleted.</param>
public sealed record RecentLogFile(string Path, string? TemplateName);

/// <summary>Recent files and folders, ordered from newest to oldest.</summary>
/// <param name="Files">Up to 20 files with case-insensitively unique normalized paths.</param>
/// <param name="Folders">Up to 20 folders with case-insensitively unique normalized paths.</param>
public sealed record ViewerHistory(ImmutableArray<RecentLogFile> Files, ImmutableArray<string> Folders);

/// <summary>An immutable template catalog and recent-path history.</summary>
/// <param name="Templates">The saved templates, including an intentionally empty catalog.</param>
/// <param name="History">The recent file and folder selections.</param>
public sealed record ViewerSettings(ImmutableArray<LogTemplate> Templates, ViewerHistory History)
{
    /// <summary>Gets the remembered appearance; older documents retain the original Light default without rewriting.</summary>
    public AppearanceMode Appearance { get; init; } = AppearanceMode.Light;

    /// <summary>Gets the two initial templates and empty history used only when the settings file is missing.</summary>
    public static ViewerSettings Defaults { get; } = new(
        [new("Serilog default", "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}"),
         new("Serilog Explorer", "[{Timestamp:yyyy/MM/dd HH:mm:ss} {Level}] : {SourceContext} : {Message:lj} {NewLine}{Exception}{NewLine}")],
        new([], []));
}
