using System.IO;
using System.Text.Json;

namespace SerilogExplorer.Tests;

/// <summary>Verifies configuration required by a standalone executable is embedded in the production assembly.</summary>
public sealed class PackagingTests
{
    /// <summary>The embedded default matches the development seed and retains the explicit logging sink assembly.</summary>
    [Fact]
    public void ApplicationContainsCompleteDefaultConfiguration()
    {
        using Stream? stream = typeof(App).Assembly.GetManifestResourceStream("SerilogExplorer.DefaultAppSettings.json");
        Assert.NotNull(stream);
        using var reader = new StreamReader(stream);
        string text = reader.ReadToEnd();
        Assert.Equal(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "appsettings.json")), text);
        using JsonDocument json = JsonDocument.Parse(text);
        Assert.Equal("Default", json.RootElement.GetProperty("Reading").GetProperty("colorScheme").GetString());
        Assert.Contains(json.RootElement.GetProperty("Serilog").GetProperty("Using").EnumerateArray(),
            item => item.GetString() == "Serilog.Sinks.File");
    }
}
