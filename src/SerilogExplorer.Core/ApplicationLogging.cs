using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Core;

namespace SerilogExplorer.Core;

public static class ApplicationLogging
{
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
