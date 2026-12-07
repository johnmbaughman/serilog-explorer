using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace SerilogExplorer.Core;

/// <summary>Coordinates targeted settings changes through a stable Windows lock file.</summary>
public sealed class ViewerSettingsStore
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false
    };
    private readonly string path;
    private readonly Action<string, string, bool> commit;

    public ViewerSettingsStore(string path) : this(path, CommitFile)
    {
    }

    internal ViewerSettingsStore(string settingsPath, Action<string, string, bool> atomicCommit)
    {
        path = Path.GetFullPath(settingsPath);
        commit = atomicCommit;
    }

    public ViewerSettings LoadOrCreate() => Transact(null);

    public ViewerSettings AddTemplate(LogTemplate template) => Transact(settings =>
        settings with
        {
            Templates = settings.Templates.Add(Normalize(template))
        });

    public ViewerSettings UpdateTemplate(LogTemplate original, LogTemplate replacement) => Transact(settings =>
    {
        var index = FindOriginal(settings, original);
        replacement = Normalize(replacement);
        return settings with
        {
            Templates = settings.Templates.SetItem(index, replacement),
            History = settings.History with
            {
                Files = settings.History.Files.Select(file => Names.Equals(file.TemplateName, original.Name)
                    ? file with
                    {
                        TemplateName = replacement.Name
                    } : file).ToImmutableArray()
            }
        };
    });

    public ViewerSettings DeleteTemplate(LogTemplate original) => Transact(settings =>
    {
        var index = FindOriginal(settings, original);
        return settings with
        {
            Templates = settings.Templates.RemoveAt(index),
            History = settings.History with
            {
                Files = settings.History.Files.Select(file => Names.Equals(file.TemplateName, original.Name)
                    ? file with
                    {
                        TemplateName = null
                    } : file).ToImmutableArray()
            }
        };
    });

    public LogTemplate CreateClone(string sourceName)
    {
        var settings = LoadOrCreate();
        var source = settings.Templates.FirstOrDefault(item => Names.Equals(item.Name, sourceName))
            ?? throw new InvalidOperationException("The source template no longer exists.");
        var baseName = Regex.Replace(source.Name, @"(?: \([1-9][0-9]*\))+$", "");
        var suffix = 1;
        while (settings.Templates.Any(item => Names.Equals(item.Name, $"{baseName} ({suffix})")))
        {
            suffix++;
        }
        return source with
        {
            Name = $"{baseName} ({suffix})"
        };
    }

    public ViewerSettings RecordOpen(string filePath, string templateName) => Transact(settings =>
    {
        var template = settings.Templates.FirstOrDefault(item => Names.Equals(item.Name, templateName))
            ?? throw new InvalidOperationException("Select an existing template before recording an opened file.");
        var fullPath = Path.GetFullPath(filePath);
        var folder = Path.GetDirectoryName(fullPath)
            ?? throw new ArgumentException("A log file must have a parent folder.", nameof(filePath));
        return settings with
        {
            History = new(
                settings.History.Files.Where(file => !Names.Equals(file.Path, fullPath))
                    .Prepend(new RecentLogFile(fullPath, template.Name)).Take(20).ToImmutableArray(),
                settings.History.Folders.Where(item => !Names.Equals(item, folder))
                    .Prepend(folder).Take(20).ToImmutableArray())
        };
    });

    private ViewerSettings Transact(Func<ViewerSettings, ViewerSettings>? update)
    {
        using var settingsLock = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var originalBytes = ReadBytes();
        var settings = originalBytes is null ? ViewerSettings.Defaults : Deserialize(originalBytes);
        var result = update is null ? settings : update(settings);
        Validate(result);
        if (originalBytes is null || update is not null)
        {
            Save(result, originalBytes);
        }
        return result;
    }

    private byte[]? ReadBytes()
    {
        try
        {
            return File.ReadAllBytes(path);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    private ViewerSettings Deserialize(byte[] bytes)
    {
        try
        {
            var settings = JsonSerializer.Deserialize<ViewerSettings>(bytes, JsonOptions)
                ?? throw new InvalidDataException("Settings must contain a JSON object.");
            Validate(settings);
            return settings;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Invalid settings in '{path}'. The file was preserved.", exception);
        }
    }

    private void Save(ViewerSettings settings, byte[]? originalBytes)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, settings, JsonOptions);
                stream.Flush(true);
            }
            var current = ReadBytes();
            if (originalBytes is null ? current is not null : current is null || !originalBytes.AsSpan().SequenceEqual(current))
            {
                throw new IOException("Settings changed outside this application. Reload and retry.");
            }
            commit(temporary, path, originalBytes is not null);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static void CommitFile(string temporary, string destination, bool exists)
    {
        if (exists)
        {
            File.Replace(temporary, destination, null);
        }
        else
        {
            File.Move(temporary, destination);
        }
    }

    private static LogTemplate Normalize(LogTemplate template) => template with
    {
        Name = template.Name.Trim()
    };

    private static int FindOriginal(ViewerSettings settings, LogTemplate original)
    {
        for (var index = 0; index < settings.Templates.Length; index++)
        {
            if (settings.Templates[index] == original)
            {
                return index;
            }
        }
        throw new IOException("The template was changed or deleted. Reload before trying again.");
    }

    private static void Validate(ViewerSettings settings)
    {
        if (settings.Templates.IsDefault || settings.History is null ||
            settings.History.Files.IsDefault || settings.History.Folders.IsDefault)
        {
            throw new InvalidDataException("Settings require templates and history arrays.");
        }
        var names = new HashSet<string>(Names);
        foreach (var template in settings.Templates)
        {
            if (template is null || string.IsNullOrWhiteSpace(template.Name) || template.Name != template.Name.Trim() ||
                string.IsNullOrWhiteSpace(template.Template) || !names.Add(template.Name))
            {
                throw new InvalidDataException("Template names must be trimmed, nonblank and unique; template text is required.");
            }
        }
        var paths = new HashSet<string>(Names);
        if (settings.History.Files.Length > 20 || settings.History.Folders.Length > 20)
        {
            throw new InvalidDataException("History is limited to 20 files and 20 folders.");
        }
        foreach (var file in settings.History.Files)
        {
            if (file is null || !IsNormalizedPath(file.Path) || !paths.Add(file.Path) ||
                file.TemplateName is not null && !names.Contains(file.TemplateName))
            {
                throw new InvalidDataException("Recent files require unique absolute paths and valid template references.");
            }
        }
        paths.Clear();
        foreach (var folder in settings.History.Folders)
        {
            if (!IsNormalizedPath(folder) || !paths.Add(folder))
            {
                throw new InvalidDataException("Recent folders require unique absolute paths.");
            }
        }
    }

    private static bool IsNormalizedPath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value))
        {
            return false;
        }
        try
        {
            return Names.Equals(value, Path.GetFullPath(value));
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
