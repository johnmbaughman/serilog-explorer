using System.Text.Json.Nodes;

namespace SerilogExplorer.UiTests;

public sealed partial class ShellTests
{
    /// <summary>Actual startup migrates legacy settings once and later restarts prefer per-user edits over installation files.</summary>
    [Fact]
    public void SettingsMigrateToLocalAppDataAndUserCopiesWinOnRestart()
    {
        const string legacy = """
            {"templates":[{"name":"Legacy user","template":"{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}"}],"history":{"files":[],"folders":[]}}
            """;
        string? originalConfiguration = null;
        RunScenario(nameof(SettingsMigrateToLocalAppDataAndUserCopiesWinOnRestart) + "-migrate", false, (_, _, _) =>
        {
            Assert.Equal(legacy, File.ReadAllText(Path.Combine(UserSettingsDirectory, "viewer-settings.json")));
            Assert.Equal(legacy, File.ReadAllText(Path.Combine(_applicationDirectory, "viewer-settings.json")));
            Assert.Equal(originalConfiguration, File.ReadAllText(Path.Combine(UserSettingsDirectory, "appsettings.json")));
            Assert.True(Directory.Exists(Path.Combine(UserSettingsDirectory, "logs")));
            Assert.Empty(Directory.GetFiles(UserSettingsDirectory, "*.tmp"));
        }, beforeStart: () =>
        {
            File.WriteAllText(Path.Combine(_applicationDirectory, "viewer-settings.json"), legacy);
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "appsettings.json"),
                Path.Combine(_applicationDirectory, "appsettings.json"), overwrite: true);
            originalConfiguration = File.ReadAllText(Path.Combine(_applicationDirectory, "appsettings.json"));
        });

        string userCatalogPath = Path.Combine(UserSettingsDirectory, "viewer-settings.json");
        JsonNode userCatalog = JsonNode.Parse(File.ReadAllText(userCatalogPath))!;
        userCatalog["templates"]![0]!["name"] = "User edit after migration";
        string userEdit = userCatalog.ToJsonString();
        File.WriteAllText(userCatalogPath, userEdit);
        RunScenario(nameof(SettingsMigrateToLocalAppDataAndUserCopiesWinOnRestart) + "-restart", false, (_, _, _) =>
        {
            Assert.Equal(userEdit, File.ReadAllText(userCatalogPath));
            Assert.Equal(originalConfiguration, File.ReadAllText(Path.Combine(UserSettingsDirectory, "appsettings.json")));
            Assert.Equal("invalid old configuration", File.ReadAllText(Path.Combine(_applicationDirectory, "appsettings.json")));
            Assert.Equal("invalid old catalog", File.ReadAllText(Path.Combine(_applicationDirectory, "viewer-settings.json")));
        }, beforeStart: () =>
        {
            File.WriteAllText(Path.Combine(_applicationDirectory, "appsettings.json"), "invalid old configuration");
            File.WriteAllText(Path.Combine(_applicationDirectory, "viewer-settings.json"), "invalid old catalog");
        });
    }
}
