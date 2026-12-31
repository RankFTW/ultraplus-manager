using System;
using System.Collections.Generic;
using System.IO;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

public sealed class SkipUE4SSPreferenceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "LinuxSkipUE4SSPreferenceTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void GetSkipUE4SS_DefaultsToFalse_ForUnsetNullOrBlankKeys()
    {
        var preferences = new UserPreferences();
        Assert.False(preferences.GetSkipUE4SS("Avowed"));
        Assert.False(preferences.GetSkipUE4SS(null));
        Assert.False(preferences.GetSkipUE4SS(""));
        Assert.False(preferences.GetSkipUE4SS("   "));

        preferences.SkipUE4SSByGame = null!;
        Assert.False(preferences.GetSkipUE4SS("Avowed"));
    }

    [Fact]
    public void SetSkipUE4SS_StoresPerGameIndependently_AndUpdatesCaseInsensitively()
    {
        var preferences = new UserPreferences();

        preferences.SetSkipUE4SS("Avowed", true);
        preferences.SetSkipUE4SS("Stalker2", false);
        preferences.SetSkipUE4SS("   ", true);

        Assert.True(preferences.GetSkipUE4SS("Avowed"));
        Assert.True(preferences.GetSkipUE4SS("avowed"));
        Assert.False(preferences.GetSkipUE4SS("Stalker2"));
        Assert.False(preferences.GetSkipUE4SS("UnknownGame"));

        preferences.SetSkipUE4SS("avowed", false);
        Assert.False(preferences.GetSkipUE4SS("Avowed"));
        Assert.Equal(2, preferences.SkipUE4SSByGame.Count);
        Assert.True(preferences.SkipUE4SSByGame.ContainsKey("Avowed"));
        Assert.False(preferences.SkipUE4SSByGame["Avowed"]);
    }

    [Fact]
    public void UserPreferencesService_RoundTripsSkipUE4SSByGame_AndPreservesOtherPreferences()
    {
        Directory.CreateDirectory(_root);
        var service = new UserPreferencesService(new TestPaths(_root));
        var preferences = new UserPreferences
        {
            HideDescriptions = true,
            LastSelectedGameKey = "Avowed",
            GenericModOverrides = new Dictionary<string, GenericModOverride>
            {
                ["CustomGame"] = new GenericModOverride { EngineVersion = 5, ExecutablePath = "/games/custom.exe" }
            }
        };
        preferences.SetSkipUE4SS("Avowed", true);
        preferences.SetSkipUE4SS("Hogwarts", false);

        service.Save(preferences);
        var reloaded = service.Load();

        Assert.True(reloaded.HideDescriptions);
        Assert.Equal("Avowed", reloaded.LastSelectedGameKey);
        Assert.True(reloaded.GenericModOverrides.ContainsKey("CustomGame"));
        Assert.True(reloaded.GetSkipUE4SS("Avowed"));
        Assert.False(reloaded.GetSkipUE4SS("Hogwarts"));
        Assert.False(reloaded.GetSkipUE4SS("Cyberpunk2077"));
    }

    [Fact]
    public void LegacyPreferencesJson_WithoutSkipUE4SSByGame_DeserializesCleanly()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(
            Path.Combine(_root, "preferences.json"),
            """{ "HideDescriptions": true, "LastSelectedGameKey": "Avowed" }""");

        var service = new UserPreferencesService(new TestPaths(_root));
        var loaded = service.Load();

        Assert.True(loaded.HideDescriptions);
        Assert.False(loaded.GetSkipUE4SS("Avowed"));

        loaded.SetSkipUE4SS("Avowed", true);
        service.Save(loaded);

        var reloaded = service.Load();
        Assert.True(reloaded.GetSkipUE4SS("Avowed"));
        Assert.True(reloaded.HideDescriptions);
    }

    [Fact]
    public void NullSkipUE4SSByGameInJson_InitializesDictionaryAndAllowsSaving()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(
            Path.Combine(_root, "preferences.json"),
            """{ "SkipUE4SSByGame": null }""");

        var service = new UserPreferencesService(new TestPaths(_root));
        var loaded = service.Load();

        Assert.NotNull(loaded.SkipUE4SSByGame);
        Assert.False(loaded.GetSkipUE4SS("Avowed"));

        loaded.SetSkipUE4SS("Avowed", true);
        service.Save(loaded);

        var reloaded = service.Load();
        Assert.True(reloaded.GetSkipUE4SS("Avowed"));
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
