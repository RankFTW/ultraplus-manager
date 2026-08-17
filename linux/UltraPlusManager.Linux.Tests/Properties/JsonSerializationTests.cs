using System.Text.Json;
using FsCheck;
using FsCheck.Xunit;
using UltraPlusManager.Linux.Models;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Property-based tests for JSON serialization.
/// Feature: avalonia-linux-port
/// </summary>
public class JsonSerializationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = null,
        WriteIndented = false
    };

    /// <summary>
    /// Property 1: JSON Serialization Round-Trip
    /// For any valid GameData object, serializing to JSON and then deserializing 
    /// should produce an equivalent GameData object with the same Version and SupportedGames entries.
    /// Validates: Requirements 1.2, 6.3
    /// </summary>
    [Property(MaxTest = 100)]
    public bool GameData_SerializationRoundTrip_PreservesData(
        NonEmptyString version,
        NonEmptyString[] gameKeys)
    {
        // Create a GameData with random games
        var original = new GameData
        {
            Version = version.Get,
            SupportedGames = new Dictionary<string, GameConfig>()
        };

        foreach (var key in gameKeys ?? Array.Empty<NonEmptyString>())
        {
            if (!original.SupportedGames.ContainsKey(key.Get))
            {
                original.SupportedGames[key.Get] = new GameConfig
                {
                    game_name = key.Get,
                    full_name = $"Full {key.Get}",
                    install_folder = $"Install_{key.Get}"
                };
            }
        }

        // Serialize and deserialize
        var json = JsonSerializer.Serialize(original, JsonOptions);
        var deserialized = JsonSerializer.Deserialize<GameData>(json, JsonOptions);

        // Verify round-trip
        if (deserialized == null)
            return false;

        if (deserialized.Version != original.Version)
            return false;

        if (deserialized.SupportedGames.Count != original.SupportedGames.Count)
            return false;

        foreach (var kvp in original.SupportedGames)
        {
            if (!deserialized.SupportedGames.TryGetValue(kvp.Key, out var deserializedConfig))
                return false;

            if (deserializedConfig.game_name != kvp.Value.game_name)
                return false;

            if (deserializedConfig.full_name != kvp.Value.full_name)
                return false;

            if (deserializedConfig.install_folder != kvp.Value.install_folder)
                return false;
        }

        return true;
    }

    /// <summary>
    /// GameConfig serialization preserves all properties.
    /// </summary>
    [Fact]
    public void GameConfig_SerializationRoundTrip_PreservesAllProperties()
    {
        var original = new GameConfig
        {
            game_name = "TestGame",
            full_name = "Test Game Full Name",
            ue_game_path = "TestPath",
            nexus_url = "https://nexus.com/test",
            wiki_url = "https://wiki.com/test",
            note = "Test note",
            gamepass = true,
            no_pak = false,
            no_ue4ss = true,
            install_root_only = false,
            mod_filename_prefixes = new List<string> { "prefix_" },
            executable_name = "test.exe",
            exe_path = "bin/test.exe",
            install_folder = "TestFolder",
            dlss_dll_path = "dlss/path.dll",
            addons = new List<GameAddon>
            {
                new() { Name = "Addon1", FileName = "addon1.pak", Description = "First addon" }
            }
        };

        var json = JsonSerializer.Serialize(original, JsonOptions);
        var deserialized = JsonSerializer.Deserialize<GameConfig>(json, JsonOptions);

        Assert.NotNull(deserialized);
        Assert.Equal(original.game_name, deserialized.game_name);
        Assert.Equal(original.full_name, deserialized.full_name);
        Assert.Equal(original.ue_game_path, deserialized.ue_game_path);
        Assert.Equal(original.nexus_url, deserialized.nexus_url);
        Assert.Equal(original.wiki_url, deserialized.wiki_url);
        Assert.Equal(original.note, deserialized.note);
        Assert.Equal(original.gamepass, deserialized.gamepass);
        Assert.Equal(original.no_pak, deserialized.no_pak);
        Assert.Equal(original.no_ue4ss, deserialized.no_ue4ss);
        Assert.Equal(original.install_root_only, deserialized.install_root_only);
        Assert.Equal(original.mod_filename_prefixes, deserialized.mod_filename_prefixes);
        Assert.Equal(original.executable_name, deserialized.executable_name);
        Assert.Equal(original.exe_path, deserialized.exe_path);
        Assert.Equal(original.install_folder, deserialized.install_folder);
        Assert.Equal(original.dlss_dll_path, deserialized.dlss_dll_path);
        Assert.NotNull(deserialized.addons);
        Assert.Single(deserialized.addons);
        Assert.Equal("Addon1", deserialized.addons[0].Name);
    }

    /// <summary>
    /// Can deserialize actual gamedata.json format.
    /// </summary>
    [Fact]
    public void GameData_CanDeserialize_ActualFormat()
    {
        var json = """
        {
          "Version": "1.0.0",
          "SupportedGames": {
            "Avowed": {
              "game_name": "Avowed",
              "full_name": "Avowed",
              "ue_game_path": "Alabama",
              "nexus_url": "https://www.nexusmods.com/avowed/mods/38",
              "wiki_url": "https://theultraplace.com/games/avowed",
              "gamepass": false,
              "no_pak": false,
              "no_ue4ss": false,
              "install_root_only": false,
              "mod_filename_prefixes": [],
              "note": "",
              "addons": [],
              "launch_options": "",
              "exe_path": "Alabama/Binaries/Win64/Avowed-Win64-Shipping.exe",
              "install_folder": "Avowed"
            }
          }
        }
        """;

        var gameData = JsonSerializer.Deserialize<GameData>(json, JsonOptions);

        Assert.NotNull(gameData);
        Assert.Equal("1.0.0", gameData.Version);
        Assert.Single(gameData.SupportedGames);
        Assert.True(gameData.SupportedGames.ContainsKey("Avowed"));
        
        var avowed = gameData.SupportedGames["Avowed"];
        Assert.Equal("Avowed", avowed.game_name);
        Assert.Equal("Avowed", avowed.full_name);
        Assert.Equal("Alabama", avowed.ue_game_path);
        Assert.Equal("Avowed", avowed.install_folder);
    }
}
