using System;
using System.Collections.Generic;
using System.IO;
using UltraPlusModManager.Models;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public class SkipUE4SSPreferenceTests : IDisposable
    {
        private readonly string _tempDir;

        public SkipUE4SSPreferenceTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "SkipUE4SSPreferenceTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_tempDir))
                    Directory.Delete(_tempDir, true);
            }
            catch { }
        }

        [Fact]
        public void GetSkipUE4SS_DefaultsToFalse_ForUnsetNullOrBlankKeys()
        {
            var preferences = new UserPreferences();
            Assert.False(preferences.GetSkipUE4SS("Avowed"));
            Assert.False(preferences.GetSkipUE4SS(null!));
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

            // Updating with different casing reuses the existing key instead of creating a duplicate.
            preferences.SetSkipUE4SS("avowed", false);
            Assert.False(preferences.GetSkipUE4SS("Avowed"));
            Assert.Equal(2, preferences.SkipUE4SSByGame.Count);
            Assert.True(preferences.SkipUE4SSByGame.ContainsKey("Avowed"));
            Assert.False(preferences.SkipUE4SSByGame["Avowed"]);
        }

        [Fact]
        public void SkipUE4SSByGame_PersistsAcrossReloads_PreservesOtherPreferences_AndSurvivesClearCache()
        {
            var dataService = new DataPersistenceService(_tempDir);
            var preferences = new UserPreferences
            {
                Theme = "Dark",
                LastSelectedGameKey = "Avowed",
                GenericModOverrides = new Dictionary<string, GenericModOverride>
                {
                    ["CustomGame"] = new GenericModOverride { EngineVersion = 5, ExecutablePath = "C:\\Game.exe" }
                }
            };
            preferences.SetSkipUE4SS("Avowed", true);
            preferences.SetSkipUE4SS("Hogwarts", false);

            dataService.SaveData("preferences.json", preferences);

            // Simulate cache clear to ensure durable preference is preserved.
            dataService.ClearCache();

            var reloaded = dataService.LoadData<UserPreferences>("preferences.json");
            Assert.Equal("Dark", reloaded.Theme);
            Assert.Equal("Avowed", reloaded.LastSelectedGameKey);
            Assert.True(reloaded.GenericModOverrides.ContainsKey("CustomGame"));
            Assert.True(reloaded.GetSkipUE4SS("Avowed"));
            Assert.False(reloaded.GetSkipUE4SS("Hogwarts"));
            Assert.False(reloaded.GetSkipUE4SS("Cyberpunk2077"));
        }

        [Fact]
        public void LegacyPreferencesJson_WithoutSkipUE4SSByGame_DeserializesCleanly()
        {
            var path = Path.Combine(_tempDir, "preferences.json");
            File.WriteAllText(path, """{ "Theme": "Light", "LastSelectedGameKey": "Avowed" }""");

            var dataService = new DataPersistenceService(_tempDir);
            var loaded = dataService.LoadData<UserPreferences>("preferences.json");

            Assert.Equal("Light", loaded.Theme);
            Assert.False(loaded.GetSkipUE4SS("Avowed"));

            loaded.SetSkipUE4SS("Avowed", true);
            dataService.SaveData("preferences.json", loaded);

            var reloaded = dataService.LoadData<UserPreferences>("preferences.json");
            Assert.True(reloaded.GetSkipUE4SS("Avowed"));
            Assert.Equal("Light", reloaded.Theme);
        }

        [Fact]
        public void NullSkipUE4SSByGameInJson_AllowsSavingNewSelection()
        {
            var path = Path.Combine(_tempDir, "preferences.json");
            File.WriteAllText(path, """{ "SkipUE4SSByGame": null }""");

            var dataService = new DataPersistenceService(_tempDir);
            var loaded = dataService.LoadData<UserPreferences>("preferences.json");

            Assert.False(loaded.GetSkipUE4SS("Avowed"));
            loaded.SetSkipUE4SS("Avowed", true);
            dataService.SaveData("preferences.json", loaded);

            var reloaded = dataService.LoadData<UserPreferences>("preferences.json");
            Assert.True(reloaded.GetSkipUE4SS("Avowed"));
        }
    }
}
