using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Serilog;
using Serilog.Events;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

public sealed class ApplicationLoggingTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SerilogExplorer.Tests", Guid.NewGuid().ToString("N"));

    private static string ConfigurationPath => Path.Combine(AppContext.BaseDirectory, "appsettings.json");

    [Fact]
    public void ConfiguredLoggerWritesTemplateContextAndExceptionAndReleasesFile()
    {
        using (Serilog.Core.Logger logger = ApplicationLogging.Create(ConfigurationPath, _directory))
        {
            logger.ForContext("SourceContext", "Example.Component")
                .Error(new InvalidOperationException("Example failure"), "Operation failed for {File}", "example.log");
        }

        string file = Assert.Single(Directory.GetFiles(_directory, "SerilogExplorer-*.log"));
        Assert.Matches(@"^SerilogExplorer-\d{8}\.log$", Path.GetFileName(file));
        string text = File.ReadAllText(file);
        Match match = Regex.Match(text, @"^\[(?<timestamp>\d{4}/\d{2}/\d{2} \d{2}:\d{2}:\d{2}) Error\] : Example\.Component : Operation failed for example\.log ");
        Assert.True(match.Success, text);
        Assert.True(DateTime.TryParseExact(match.Groups["timestamp"].Value, "yyyy/MM/dd HH:mm:ss",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out _));
        Assert.Contains(Environment.NewLine + "System.InvalidOperationException: Example failure" + Environment.NewLine, text);
        using var exclusive = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [Fact]
    public void ConfiguredLoggerUsesDebugMinimumLevel()
    {
        using Serilog.Core.Logger logger = ApplicationLogging.Create(ConfigurationPath, _directory);
        Assert.True(logger.IsEnabled(LogEventLevel.Debug));
        Assert.False(logger.IsEnabled(LogEventLevel.Verbose));
    }

    [Fact]
    public void MissingConfigurationFailsInsteadOfSilentlyStartingWithoutLogging()
    {
        Assert.Throws<FileNotFoundException>(() => ApplicationLogging.Create(
            Path.Combine(_directory, "missing.json"), _directory));
    }

    [Fact]
    public void MalformedConfigurationFailsAndCorrectedConfigurationCanBeRetried()
    {
        Directory.CreateDirectory(_directory);
        string configPath = Path.Combine(_directory, "appsettings.json");
        File.WriteAllText(configPath, "{ invalid json");
        Assert.Throws<InvalidDataException>(() => ApplicationLogging.Create(configPath, _directory));

        File.Copy(ConfigurationPath, configPath, overwrite: true);
        using (Serilog.Core.Logger logger = ApplicationLogging.Create(configPath, _directory))
        {
            logger.Information("Retry succeeded");
        }

        Assert.Contains("Retry succeeded", File.ReadAllText(Assert.Single(Directory.GetFiles(_directory, "*.log"))));
    }

    [Theory]
    [InlineData("../outside.log")]
    [InlineData("C:/outside.log")]
    [InlineData("")]
    public void InvalidConfiguredFileNameIsRejected(string path)
    {
        Directory.CreateDirectory(_directory);
        string configPath = Path.Combine(_directory, "appsettings.json");
        File.WriteAllText(configPath, File.ReadAllText(ConfigurationPath).Replace("SerilogExplorer-.log", path));

        Assert.Throws<InvalidDataException>(() => ApplicationLogging.Create(configPath, _directory));
        Assert.Empty(Directory.GetFiles(_directory, "*.log"));
    }

    [Fact]
    public void FileBlockingLogDirectoryProducesIoFailure()
    {
        Directory.CreateDirectory(_directory);
        string blockedPath = Path.Combine(_directory, "not-a-directory");
        File.WriteAllText(blockedPath, "Keep this content");

        Assert.Throws<IOException>(() => ApplicationLogging.Create(ConfigurationPath, blockedPath));
        Assert.Equal("Keep this content", File.ReadAllText(blockedPath));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
