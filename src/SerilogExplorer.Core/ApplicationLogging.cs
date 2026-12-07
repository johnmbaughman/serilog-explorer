using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Core;

namespace SerilogExplorer.Core;

/// <summary>Creates the application's configured diagnostic file logger.</summary>
public static class ApplicationLogging
{
    /// <summary>Creates a logger with its configured file name resolved inside the diagnostic log directory.</summary>
    /// <param name="configurationPath">The required Serilog JSON configuration file.</param>
    /// <param name="logDirectory">The diagnostic directory to create and use independently of the viewed file.</param>
    /// <returns>The configured logger; the caller owns its disposal.</returns>
    /// <exception cref="InvalidDataException">The configured sink path is blank or contains a directory.</exception>
    public static Logger Create(string configurationPath, string logDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configurationPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(logDirectory);

        using var configuration = new ConfigurationManager();
        configuration.AddJsonFile(Path.GetFullPath(configurationPath), optional: false, reloadOnChange: false);

        // The single file sink writes to user data, independent of the working
        // directory and of any file selected for viewing.
        const string pathKey = "Serilog:WriteTo:0:Args:path";
        string? configuredPath = configuration[pathKey];
        if (string.IsNullOrWhiteSpace(configuredPath) || Path.IsPathRooted(configuredPath)
            || Path.GetFileName(configuredPath) != configuredPath)
        {
            throw new InvalidDataException("The diagnostic log path must be a file name without a directory.");
        }

        Directory.CreateDirectory(logDirectory);
        configuration[pathKey] = Path.Combine(Path.GetFullPath(logDirectory), configuredPath);

        return new LoggerConfiguration()
            .ReadFrom.Configuration(configuration)
            .CreateLogger();
    }
}
