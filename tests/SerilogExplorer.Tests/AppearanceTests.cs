using System.IO;
using Moq;
using Serilog;
using SerilogExplorer.Core;

namespace SerilogExplorer.Tests;

/// <summary>Tests appearance compatibility, targeted persistence, and session-only recovery after failures.</summary>
public sealed class AppearanceTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SerilogExplorer-appearance-" + Guid.NewGuid().ToString("N"));
    private readonly string _path;
    private readonly ViewerSettingsStore _store;

    /// <summary>Creates a separate per-test settings store.</summary>
    public AppearanceTests()
    {
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "viewer-settings.json");
        _store = new(_path);
    }

    /// <summary>Older settings retain Light without rewriting their original bytes.</summary>
    [Fact]
    public void OldSettingsKeepLightWithoutRewrite()
    {
        const string old = """{"templates":[],"history":{"files":[],"folders":[]}}""";
        File.WriteAllText(_path, old);
        Assert.Equal(AppearanceMode.Light, _store.LoadOrCreate().Appearance);
        Assert.Equal(old, File.ReadAllText(_path));
    }

    /// <summary>System follows the available OS preference with a Light fallback; manual choices ignore it.</summary>
    /// <param name="mode">The toolbar selection.</param>
    /// <param name="systemDark">The available Windows preference.</param>
    /// <param name="expected">The resolved base palette.</param>
    [Theory]
    [InlineData(AppearanceMode.Light, true, false)]
    [InlineData(AppearanceMode.Light, null, false)]
    [InlineData(AppearanceMode.Dark, false, true)]
    [InlineData(AppearanceMode.Dark, null, true)]
    [InlineData(AppearanceMode.System, false, false)]
    [InlineData(AppearanceMode.System, true, true)]
    [InlineData(AppearanceMode.System, null, false)]
    public void ResolvesSystemAndManualPalettes(AppearanceMode mode, bool? systemDark, bool expected)
        => Assert.Equal(expected, AppearanceViewModel.UsesDarkPalette(mode, systemDark));

    /// <summary>Appearance and catalog/history transactions preserve each other's latest changes.</summary>
    [Fact]
    public void AppearanceTransactionsPreserveConcurrentCatalogAndHistory()
    {
        _store.LoadOrCreate();
        var other = new ViewerSettingsStore(_path);
        other.AddTemplate(new("Added elsewhere", ViewerSettings.Defaults.Templates[0].Template));
        ViewerSettings saved = _store.SetAppearance(AppearanceMode.Dark);
        Assert.Contains(saved.Templates, template => template.Name == "Added elsewhere");
        other.RecordOpen(Path.Combine(_directory, "recent.log"), "Added elsewhere");
        Assert.Equal(AppearanceMode.Dark, new ViewerSettingsStore(_path).LoadOrCreate().Appearance);
        _store.SetAppearance(AppearanceMode.System);
        Assert.Single(other.LoadOrCreate().History.Files);
        Assert.Equal(AppearanceMode.System, other.LoadOrCreate().Appearance);
    }

    /// <summary>Startup and Windows notifications never persist a choice; only explicit changes do.</summary>
    [Fact]
    public void SelectorSavesOnlyExplicitChangesAndIgnoresSystemNotificationsInManualModes()
    {
        var applied = new List<AppearanceMode>();
        var saved = new List<AppearanceMode>();
        var model = new AppearanceViewModel(AppearanceMode.Light, applied.Add, saved.Add, Mock.Of<ILogger>());
        Assert.Equal([AppearanceMode.Light], applied);
        Assert.Empty(saved);
        model.SystemAppearanceChanged();
        Assert.Single(applied);
        model.Mode = AppearanceMode.Dark;
        model.SystemAppearanceChanged();
        Assert.Equal([AppearanceMode.Dark], saved);
        Assert.Equal(2, applied.Count);
        model.Mode = AppearanceMode.System;
        model.SystemAppearanceChanged();
        Assert.Equal(4, applied.Count);
        Assert.Equal([AppearanceMode.Dark, AppearanceMode.System], saved);
        Assert.Empty(model.SaveWarning);
        Assert.Throws<ArgumentOutOfRangeException>(() => model.Mode = (AppearanceMode)999);
        Assert.Equal(AppearanceMode.System, model.Mode);
        Assert.Equal(4, applied.Count);
    }

    /// <summary>A locked settings file keeps the session choice and bytes, then a later explicit choice can save.</summary>
    [Fact]
    public void FailedSaveKeepsSessionChoiceAndRecoversWithoutLosingSettings()
    {
        _store.LoadOrCreate();
        byte[] before = File.ReadAllBytes(_path);
        var applied = new List<AppearanceMode>();
        var model = new AppearanceViewModel(AppearanceMode.Light, applied.Add, mode => _store.SetAppearance(mode), Mock.Of<ILogger>());
        using (var held = new FileStream(_path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            model.Mode = AppearanceMode.Dark;
            Assert.Equal(AppearanceMode.Dark, model.Mode);
            Assert.Contains("for this session", model.SaveWarning);
            Assert.Equal(before, File.ReadAllBytes(_path));
        }
        model.Mode = AppearanceMode.System;
        Assert.Empty(model.SaveWarning);
        Assert.Equal(AppearanceMode.System, _store.LoadOrCreate().Appearance);
        Assert.Equal([AppearanceMode.Light, AppearanceMode.Dark, AppearanceMode.System], applied);
    }

    /// <summary>Unknown or malformed saved modes preserve invalid settings instead of resetting them.</summary>
    /// <param name="appearance">The invalid JSON appearance value.</param>
    [Theory]
    [InlineData("\"Unknown\"")]
    [InlineData("999")]
    [InlineData("null")]
    public void InvalidSavedModeIsPreserved(string appearance)
    {
        string json = "{\"templates\":[],\"history\":{\"files\":[],\"folders\":[]},\"appearance\":" + appearance + "}";
        File.WriteAllText(_path, json);
        Assert.Throws<InvalidDataException>(() => _store.LoadOrCreate());
        var model = new AppearanceViewModel(AppearanceMode.Light, _ => { }, mode => _store.SetAppearance(mode), Mock.Of<ILogger>());
        model.Mode = AppearanceMode.Dark;
        Assert.NotEmpty(model.SaveWarning);
        Assert.Equal(json, File.ReadAllText(_path));
        Assert.Throws<ArgumentOutOfRangeException>(() => _store.SetAppearance((AppearanceMode)999));
    }

    /// <summary>Deletes only this fixture's settings.</summary>
    public void Dispose() => Directory.Delete(_directory, true);
}
