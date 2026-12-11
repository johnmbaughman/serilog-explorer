namespace SerilogExplorer.Core;

/// <summary>Owns per-user runtime paths and non-destructive installation-side settings migration.</summary>
public sealed class ApplicationPaths
{
    private ApplicationPaths(string directory) => DirectoryPath = directory;

    /// <summary>Gets the per-user Serilog Explorer directory.</summary>
    public string DirectoryPath { get; }

    /// <summary>Gets the active manual reading and diagnostic logging configuration.</summary>
    public string ConfigurationPath => Path.Combine(DirectoryPath, "appsettings.json");

    /// <summary>Gets the active template catalog, history, and future appearance preferences.</summary>
    public string ViewerSettingsPath => Path.Combine(DirectoryPath, "viewer-settings.json");

    /// <summary>Gets the diagnostic log directory beside the per-user settings.</summary>
    public string LogDirectory => Path.Combine(DirectoryPath, "logs");

    /// <summary>Creates user storage and atomically copies only missing settings without modifying originals.</summary>
    /// <param name="installationDirectory">The directory containing executable-side seeds and legacy settings.</param>
    /// <param name="localApplicationData">The process's per-user local application data directory.</param>
    /// <param name="openConfigurationSeed">Opens an owned default stream only when both user and installation configuration are missing.</param>
    /// <returns>The paths that all runtime settings readers and writers must use.</returns>
    /// <exception cref="IOException">A required seed or migration copy could not be read or published.</exception>
    /// <exception cref="UnauthorizedAccessException">The settings source or destination is inaccessible.</exception>
    public static ApplicationPaths Prepare(string installationDirectory, string localApplicationData, Func<Stream>? openConfigurationSeed = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installationDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(localApplicationData);
        var paths = new ApplicationPaths(Path.Combine(Path.GetFullPath(localApplicationData), "SerilogExplorer"));
        Directory.CreateDirectory(paths.DirectoryPath);
        string installation = Path.GetFullPath(installationDirectory);
        CopyMissing(Path.Combine(installation, "appsettings.json"), paths.ConfigurationPath, openConfigurationSeed);
        string legacyViewer = Path.Combine(installation, "viewer-settings.json");
        if (!File.Exists(paths.ViewerSettingsPath) && LegacySourceExists(legacyViewer))
        {
            CopyMissing(legacyViewer, paths.ViewerSettingsPath);
        }
        return paths;
    }

    private static bool LegacySourceExists(string path)
    {
        try
        {
            _ = File.GetAttributes(path);
            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
    }

    private static void CopyMissing(string source, string destination, Func<Stream>? openFallback = null)
    {
        if (File.Exists(destination))
        {
            return;
        }
        string temporary = destination + ".migration-" + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            if (openFallback is null || LegacySourceExists(source))
            {
                File.Copy(source, temporary);
            }
            else
            {
                using Stream input = openFallback();
                using var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                input.CopyTo(output);
                output.Flush(flushToDisk: true);
            }
            try
            {
                File.Move(temporary, destination, overwrite: false);
            }
            catch (IOException) when (File.Exists(destination))
            {
                // Another process published a complete destination first; its copy takes priority.
            }
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
