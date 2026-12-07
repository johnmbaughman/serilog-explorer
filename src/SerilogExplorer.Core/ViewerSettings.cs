using System.Collections.Immutable;

namespace SerilogExplorer.Core;

public sealed record LogTemplate(string Name, string Template);

public sealed record RecentLogFile(string Path, string? TemplateName);

public sealed record ViewerHistory(ImmutableArray<RecentLogFile> Files, ImmutableArray<string> Folders);

public sealed record ViewerSettings(ImmutableArray<LogTemplate> Templates, ViewerHistory History)
{
    public static ViewerSettings Defaults { get; } = new(
        [new("Serilog default", "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}"),
         new("Serilog Explorer", "[{Timestamp:yyyy/MM/dd HH:mm:ss} {Level}] : {SourceContext} : {Message:lj} {NewLine}{Exception}{NewLine}")],
        new([], []));
}
