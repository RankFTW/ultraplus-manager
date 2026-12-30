using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

public sealed class LinuxFeatureParityTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "LinuxFeatureParityTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void PresetLibrary_SavesListsRestoresAndDeletesDurably()
    {
        Directory.CreateDirectory(_root);
        var library = new GamePresetLibraryService(new TestPaths(_root));

        var saved = library.SavePreset(
            "Avowed",
            "Avowed",
            "Balanced RT",
            "Great FPS with RTGI",
            new Dictionary<string, string> { ["RayTracing"] = "1", ["Lumen"] = "high" });

        Assert.Equal("Balanced RT", saved.Name);
        Assert.Equal("Great FPS with RTGI", saved.Description);
        Assert.Equal(2, saved.Settings.Count);

        var names = library.GetAvailablePresetNames("Avowed", new[] { "uplus_recommended", "high" });
        Assert.Contains("Balanced RT", names);
        Assert.Contains("uplus_recommended", names);

        // Reload from disk in a fresh instance
        var reloaded = new GamePresetLibraryService(new TestPaths(_root));
        var fetched = reloaded.GetPreset("Avowed", "balanced rt");
        Assert.NotNull(fetched);
        Assert.Equal("high", fetched!.Settings["Lumen"]);

        Assert.True(reloaded.DeletePreset("Avowed", "Balanced RT"));
        Assert.Empty(reloaded.GetPresets("Avowed"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("uplus_recommended")]
    [InlineData("uplus_defaults")]
    public void PresetLibrary_RejectsInvalidOrReservedNames(string badName)
    {
        Assert.NotNull(GamePresetLibraryService.ValidatePresetName(badName));
    }

    [Fact]
    public void ConfigSetting_AlwaysHighlightMode_TracksDifferenceFromDefault()
    {
        var setting = new ConfigSetting
        {
            Key = "RayTracing",
            DefaultValue = "0",
            Value = "0",
            ShowDefault = true
        };

        setting.ConfigureHighlighting(-1);
        Assert.False(setting.IsHighlighted);
        Assert.Equal("Default: 0", setting.DefaultDisplay);

        setting.Value = "1";
        Assert.True(setting.IsHighlighted);

        setting.Value = "0";
        Assert.False(setting.IsHighlighted);

        // Timed highlight mode highlights explicitly on change
        setting.ConfigureHighlighting(30);
        Assert.False(setting.IsHighlighted);
        setting.HighlightChange();
        Assert.True(setting.IsHighlighted);
    }

    [Theory]
    [InlineData("2.1.0", "2.0.8", true)]
    [InlineData("2.0.8", "2.0.8", false)]
    [InlineData("2.0.7", "2.0.8", false)]
    [InlineData("v8.1.0", "8.0.5", true)]
    [InlineData("8.0.0", "8.0.0_beta1", true)]
    [InlineData("8.0.0_beta2", "8.0.0_beta1", true)]
    [InlineData("2.1.0", "Local File", false)]
    public void Game_IsNewerModVersion_HandlesSemverAndSuffixes(string available, string installed, bool expected)
    {
        Assert.Equal(expected, Game.IsNewerModVersion(available, installed));
    }

    private sealed class TestPaths(string root) : IPathService
    {
        public string GetDataPath() => root;
        public string GetGameDatabasePath() => Path.Combine(root, "gamedata.json");
        public string CombinePath(params string[] paths) => Path.Combine(paths);
        public bool DirectoryExists(string path) => Directory.Exists(path);
        public bool FileExists(string path) => File.Exists(path);
        public string ExpandPath(string path) => path;
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
