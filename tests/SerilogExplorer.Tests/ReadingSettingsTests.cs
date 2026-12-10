using System.IO;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Tests hard-coded reading defaults and nonfatal manual named-scheme overrides.</summary>
public sealed class ReadingSettingsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SerilogExplorer-colors-" + Guid.NewGuid().ToString("N"));
    private readonly string _path;

    /// <summary>Creates an isolated configuration directory without copying user settings.</summary>
    public ReadingSettingsTests()
    {
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "appsettings.json");
    }

    /// <summary>Missing reading configuration uses approved immutable palettes without creating or rewriting a file.</summary>
    [Fact]
    public void MissingConfigurationKeepsHardCodedDefaults()
    {
        ReadingSettingsResult result = ReadingSettings.Load(_path);
        Assert.False(File.Exists(_path));
        Assert.Empty(result.Warnings);
        Assert.Equal("Default", result.Settings.ColorScheme);
        Assert.Equal("#B91C1C", result.Settings.Resolve(false).ColorFor(ReadingColorRole.Error));
        Assert.Equal("#F87171", result.Settings.Resolve(true).ColorFor(ReadingColorRole.Error));
        Assert.All(Enum.GetValues<ReadingColorRole>(), role => Assert.Matches("^#[0-9A-F]{6}$", result.Settings.Resolve(false).ColorFor(role)));
        Assert.Throws<ArgumentOutOfRangeException>(() => result.Settings.Resolve(false).ColorFor((ReadingColorRole)999));
    }

    /// <summary>Only selected scheme values override defaults, with case-insensitive names/roles and normalized short hex.</summary>
    [Fact]
    public void SelectedSchemePartiallyOverridesDefaultsWithoutMutation()
    {
        string json = """
            {"Reading":{"colorScheme":"my SCHEME","schemes":[
                {"name":"Other","error":"#000000"},
                {"name":"My Scheme","ERROR":"#abc","warning":"#123456","applicationFrame":"#234567"}
            ]}}
            """;
        File.WriteAllText(_path, json);
        ReadingSettingsResult result = ReadingSettings.Load(_path);
        Assert.Empty(result.Warnings);
        Assert.Equal("#AABBCC", result.Settings.Resolve(false).ColorFor(ReadingColorRole.Error));
        Assert.Equal("#AABBCC", result.Settings.Resolve(true).ColorFor(ReadingColorRole.Error));
        Assert.Equal("#123456", result.Settings.Resolve(false).ColorFor(ReadingColorRole.Warning));
        Assert.Equal("#234567", result.Settings.Resolve(false).ColorFor(ReadingColorRole.ApplicationFrame));
        Assert.Equal("#475569", result.Settings.Resolve(false).ColorFor(ReadingColorRole.Verbose));
        Assert.Equal("#94A3B8", result.Settings.Resolve(true).ColorFor(ReadingColorRole.Verbose));
        Assert.Equal(json, File.ReadAllText(_path));
        File.WriteAllText(_path, "{}");
        Assert.Equal("#AABBCC", result.Settings.Resolve(false).ColorFor(ReadingColorRole.Error));
    }

    /// <summary>Default can be overridden by name without repeating every built-in value.</summary>
    [Fact]
    public void DefaultNameCanBeOverridden()
    {
        File.WriteAllText(_path, """{"Reading":{"schemes":[{"name":"Default","fatal":"#123"}]}}""");
        ReadingSettingsResult result = ReadingSettings.Load(_path);
        Assert.Empty(result.Warnings);
        Assert.Equal("#112233", result.Settings.Resolve(false).ColorFor(ReadingColorRole.Fatal));
        Assert.Equal("#B91C1C", result.Settings.Resolve(false).ColorFor(ReadingColorRole.Error));
    }

    /// <summary>Invalid and ambiguous selections keep the complete usable default palette with diagnostics.</summary>
    /// <param name="json">The malformed/unavailable selected scheme scenario.</param>
    [Theory]
    [InlineData("{ invalid")]
    [InlineData("{\"Reading\":{\"colorScheme\":\"Missing\"}}")]
    [InlineData("{\"Reading\":{\"colorScheme\":\"\"}}")]
    [InlineData("{\"Reading\":{\"schemes\":[{\"name\":\"Default\",\"error\":\"#123456\"},{\"name\":\"DEFAULT\"}]}}")]
    public void InvalidSelectionKeepsDefaults(string json)
    {
        File.WriteAllText(_path, json);
        ReadingSettingsResult result = ReadingSettings.Load(_path);
        Assert.NotEmpty(result.Warnings);
        Assert.Equal("Default", result.Settings.ColorScheme);
        Assert.Equal("#B91C1C", result.Settings.Resolve(false).ColorFor(ReadingColorRole.Error));
        Assert.Equal(json, File.ReadAllText(_path));
    }

    /// <summary>Bad individual colors never replace good fields or discard unspecified defaults.</summary>
    /// <param name="value">The invalid color expression.</param>
    [Theory]
    [InlineData("red")]
    [InlineData("#12")]
    [InlineData("#GG0000")]
    [InlineData("#80123456")]
    [InlineData("")]
    public void InvalidRoleKeepsItsDefault(string value)
    {
        File.WriteAllText(_path, $$$"""{"Reading":{"schemes":[{"name":"Default","error":"{{{value}}}","warning":"#abc","typo":"#123456","999":"#123456"}]}}""");
        ReadingSettingsResult result = ReadingSettings.Load(_path);
        Assert.Equal(3, result.Warnings.Length);
        Assert.Equal("#B91C1C", result.Settings.Resolve(false).ColorFor(ReadingColorRole.Error));
        Assert.Equal("#AABBCC", result.Settings.Resolve(false).ColorFor(ReadingColorRole.Warning));
    }

    /// <summary>An exclusive lock produces usable defaults without modifying the locked file.</summary>
    [Fact]
    public void UnreadableConfigurationKeepsDefaults()
    {
        File.WriteAllText(_path, "{}");
        using var held = new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        ReadingSettingsResult result = ReadingSettings.Load(_path);
        Assert.NotEmpty(result.Warnings);
        Assert.Equal("Default", result.Settings.ColorScheme);
    }

    /// <summary>Removes only this fixture's temporary configuration.</summary>
    public void Dispose() => Directory.Delete(_directory, true);
}
