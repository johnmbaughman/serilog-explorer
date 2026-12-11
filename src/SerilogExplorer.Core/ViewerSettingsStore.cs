using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace SerilogExplorer.Core;

/// <summary>Coordinates targeted settings changes through a stable Windows lock file.</summary>
public sealed class ViewerSettingsStore
{
    private static readonly StringComparer _names = StringComparer.OrdinalIgnoreCase;
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false
    };
    private readonly string _path;
    private readonly Action<string, string, bool> _commit;

    /// <summary>Creates a store for a settings file and its stable companion lock file.</summary>
    /// <param name="path">The settings path to resolve; its parent directory must already exist.</param>
    public ViewerSettingsStore(string path) : this(path, CommitFile)
    {
    }

    /// <summary>Creates a store with an injected atomic-commit operation for deterministic failure tests.</summary>
    /// <param name="settingsPath">The settings file path to resolve.</param>
    /// <param name="atomicCommit">Commits the temporary file to the destination; the flag indicates whether the destination existed.</param>
    internal ViewerSettingsStore(string settingsPath, Action<string, string, bool> atomicCommit)
    {
        _path = Path.GetFullPath(settingsPath);
        _commit = atomicCommit;
    }

    /// <summary>Loads current settings under the exclusive lock, seeding defaults only when the file is missing.</summary>
    /// <returns>The validated saved settings.</returns>
    /// <exception cref="InvalidDataException">The existing document is invalid; it is preserved.</exception>
    /// <exception cref="IOException">The lock, read, or atomic save failed; the operation may be retried.</exception>
    public ViewerSettings LoadOrCreate() => Transact(null);

    /// <summary>Saves only appearance while retaining the latest catalog and history under their shared lock.</summary>
    /// <param name="appearance">The supported mode to persist in per-user settings.</param>
    /// <returns>The current settings with the appearance choice saved.</returns>
    public ViewerSettings SetAppearance(AppearanceMode appearance)
    {
        if (!Enum.IsDefined(appearance))
        {
            throw new ArgumentOutOfRangeException(nameof(appearance));
        }
        return Transact(settings => settings with { Appearance = appearance });
    }

    /// <summary>Adds a template after trimming its name and rechecking catalog invariants under the settings lock.</summary>
    /// <param name="template">The new name and output text; an existing name cannot be reused ignoring case.</param>
    /// <returns>The latest settings with the new template saved.</returns>
    public ViewerSettings AddTemplate(LogTemplate template) => Transact(settings =>
        settings with
        {
            Templates = settings.Templates.Add(Normalize(template))
        });

    /// <summary>Updates a template and renames its history associations in one transaction.</summary>
    /// <param name="original">The exact saved definition expected to still exist; stale edits are rejected.</param>
    /// <param name="replacement">The replacement name and output text; the name is trimmed before validation.</param>
    /// <returns>The latest settings with the edited definition and updated associations.</returns>
    /// <exception cref="IOException">The original definition changed or was deleted, or persistence failed.</exception>
    public ViewerSettings UpdateTemplate(LogTemplate original, LogTemplate replacement) => Transact(settings =>
    {
        int index = FindOriginal(settings, original);
        replacement = Normalize(replacement);
        return settings with
        {
            Templates = settings.Templates.SetItem(index, replacement),
            History = settings.History with
            {
                Files = settings.History.Files.Select(file => _names.Equals(file.TemplateName, original.Name)
                    ? file with
                    {
                        TemplateName = replacement.Name
                    } : file).ToImmutableArray()
            }
        };
    });

    /// <summary>Deletes an unchanged template and clears its associations while retaining recent paths.</summary>
    /// <param name="original">The exact saved definition expected to still exist; stale deletions are rejected.</param>
    /// <returns>The latest settings with the template removed.</returns>
    public ViewerSettings DeleteTemplate(LogTemplate original) => Transact(settings =>
    {
        int index = FindOriginal(settings, original);
        return settings with
        {
            Templates = settings.Templates.RemoveAt(index),
            History = settings.History with
            {
                Files = settings.History.Files.Select(file => _names.Equals(file.TemplateName, original.Name)
                    ? file with
                    {
                        TemplateName = null
                    } : file).ToImmutableArray()
            }
        };
    });

    /// <summary>Prepares an unsaved clone using the lowest available positive numeric name suffix.</summary>
    /// <param name="sourceName">The source catalog name, matched case-insensitively; existing clone suffixes are stripped.</param>
    /// <returns>A copied definition named with a suffix such as Name (1); saving must recheck uniqueness.</returns>
    public LogTemplate CreateClone(string sourceName)
    {
        ViewerSettings settings = LoadOrCreate();
        LogTemplate source = settings.Templates.FirstOrDefault(item => _names.Equals(item.Name, sourceName))
            ?? throw new InvalidOperationException("The source template no longer exists.");
        string baseName = Regex.Replace(source.Name, @"(?: \([1-9][0-9]*\))+$", "");
        int suffix = 1;
        while (settings.Templates.Any(item => _names.Equals(item.Name, $"{baseName} ({suffix})")))
        {
            suffix++;
        }
        return source with
        {
            Name = $"{baseName} ({suffix})"
        };
    }

    /// <summary>Records a successfully read file and its folder, deduplicating paths and retaining the latest 20 of each.</summary>
    /// <param name="filePath">The opened log path to normalize; this operation does not read or verify the file.</param>
    /// <param name="templateName">An existing catalog name to associate with the file.</param>
    /// <returns>The latest settings with the file and its folder moved to the front of history.</returns>
    public ViewerSettings RecordOpen(string filePath, string templateName) => Transact(settings =>
    {
        LogTemplate template = settings.Templates.FirstOrDefault(item => _names.Equals(item.Name, templateName))
            ?? throw new InvalidOperationException("Select an existing template before recording an opened file.");
        string fullPath = Path.GetFullPath(filePath);
        string folder = Path.GetDirectoryName(fullPath)
            ?? throw new ArgumentException("A log file must have a parent folder.", nameof(filePath));
        return settings with
        {
            History = new(
                settings.History.Files.Where(file => !_names.Equals(file.Path, fullPath))
                    .Prepend(new RecentLogFile(fullPath, template.Name)).Take(20).ToImmutableArray(),
                settings.History.Folders.Where(item => !_names.Equals(item, folder))
                    .Prepend(folder).Take(20).ToImmutableArray())
        };
    });

    private ViewerSettings Transact(Func<ViewerSettings, ViewerSettings>? update)
    {
        using var settingsLock = new FileStream(_path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        byte[]? originalBytes = ReadBytes();
        ViewerSettings settings = originalBytes is null ? ViewerSettings.Defaults : Deserialize(originalBytes);
        ViewerSettings result = update is null ? settings : update(settings);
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
            return File.ReadAllBytes(_path);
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
            ViewerSettings settings = JsonSerializer.Deserialize<ViewerSettings>(bytes, _jsonOptions)
                ?? throw new InvalidDataException("Settings must contain a JSON object.");
            Validate(settings);
            return settings;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Invalid settings in '{_path}'. The file was preserved.", exception);
        }
    }

    private void Save(ViewerSettings settings, byte[]? originalBytes)
    {
        string temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, settings, _jsonOptions);
                stream.Flush(true);
            }
            byte[]? current = ReadBytes();
            if (originalBytes is null ? current is not null : current is null || !originalBytes.AsSpan().SequenceEqual(current))
            {
                throw new IOException("Settings changed outside this application. Reload and retry.");
            }
            _commit(temporary, _path, originalBytes is not null);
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
        for (int index = 0; index < settings.Templates.Length; index++)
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
        if (!Enum.IsDefined(settings.Appearance))
        {
            throw new InvalidDataException("Settings appearance must be Light, Dark, or System.");
        }
        if (settings.Templates.IsDefault || settings.History is null ||
            settings.History.Files.IsDefault || settings.History.Folders.IsDefault)
        {
            throw new InvalidDataException("Settings require templates and history arrays.");
        }
        var names = new HashSet<string>(_names);
        foreach (LogTemplate template in settings.Templates)
        {
            if (template is null || string.IsNullOrWhiteSpace(template.Name) || template.Name != template.Name.Trim() ||
                string.IsNullOrWhiteSpace(template.Template) || !names.Add(template.Name))
            {
                throw new InvalidDataException("Template names must be trimmed, nonblank and unique; template text is required.");
            }
        }
        foreach (LogTemplate template in settings.Templates)
        {
            CompiledLogTemplate.Compile(template);
        }
        var paths = new HashSet<string>(_names);
        if (settings.History.Files.Length > 20 || settings.History.Folders.Length > 20)
        {
            throw new InvalidDataException("History is limited to 20 files and 20 folders.");
        }
        foreach (RecentLogFile file in settings.History.Files)
        {
            if (file is null || !IsNormalizedPath(file.Path) || !paths.Add(file.Path) ||
                file.TemplateName is not null && !names.Contains(file.TemplateName))
            {
                throw new InvalidDataException("Recent files require unique absolute paths and valid template references.");
            }
        }
        paths.Clear();
        foreach (string folder in settings.History.Folders)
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
            return _names.Equals(value, Path.GetFullPath(value));
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
