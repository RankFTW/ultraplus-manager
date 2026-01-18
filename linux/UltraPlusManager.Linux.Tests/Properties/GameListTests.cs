using FsCheck;
using FsCheck.Xunit;
using UltraPlusManager.Linux.Models;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Property-based tests for game list operations.
/// Feature: avalonia-linux-port
/// </summary>
public class GameListTests
{
    /// <summary>
    /// Property 2: Game List Completeness
    /// For any GameData with N supported games, converting to Game objects
    /// should produce exactly N Game objects.
    /// Validates: Requirements 2.1
    /// </summary>
    [Property(MaxTest = 100)]
    public bool GameData_ToGameList_PreservesCount(NonEmptyString[] gameKeys)
    {
        // Create GameData with unique keys
        var gameData = new GameData
        {
            Version = "1.0.0",
            SupportedGames = new Dictionary<string, GameConfig>()
        };

        var uniqueKeys = new HashSet<string>();
        foreach (var key in gameKeys ?? Array.Empty<NonEmptyString>())
        {
            if (uniqueKeys.Add(key.Get))
            {
                gameData.SupportedGames[key.Get] = new GameConfig
                {
                    game_name = key.Get,
                    full_name = $"Full {key.Get}"
                };
            }
        }

        // Convert to Game list
        var games = ConvertToGameList(gameData);

        // Verify count matches
        return games.Count == gameData.SupportedGames.Count;
    }

    /// <summary>
    /// Property 3: Game Display Properties
    /// For any Game object, the DisplayName should equal full_name if it exists 
    /// and is non-empty, otherwise it should equal game_name.
    /// Validates: Requirements 2.2, 2.3
    /// </summary>
    [Property(MaxTest = 100)]
    public bool Game_DisplayName_UsesFullNameOrGameName(
        NonEmptyString gameName,
        string? fullName)
    {
        var config = new GameConfig
        {
            game_name = gameName.Get,
            full_name = fullName
        };

        var displayName = GetDisplayName(config);

        if (!string.IsNullOrEmpty(fullName))
        {
            return displayName == fullName;
        }
        else
        {
            return displayName == gameName.Get;
        }
    }

    /// <summary>
    /// Empty GameData produces empty game list.
    /// </summary>
    [Fact]
    public void EmptyGameData_ProducesEmptyList()
    {
        var gameData = new GameData
        {
            Version = "1.0.0",
            SupportedGames = new Dictionary<string, GameConfig>()
        };

        var games = ConvertToGameList(gameData);

        Assert.Empty(games);
    }

    /// <summary>
    /// All games from GameData are present in converted list.
    /// </summary>
    [Fact]
    public void AllGames_ArePresentInConvertedList()
    {
        var gameData = new GameData
        {
            Version = "1.0.0",
            SupportedGames = new Dictionary<string, GameConfig>
            {
                ["Game1"] = new GameConfig { game_name = "Game1", full_name = "Game One" },
                ["Game2"] = new GameConfig { game_name = "Game2", full_name = "Game Two" },
                ["Game3"] = new GameConfig { game_name = "Game3" }
            }
        };

        var games = ConvertToGameList(gameData);

        Assert.Equal(3, games.Count);
        Assert.Contains(games, g => g.Name == "Game1" && g.DisplayName == "Game One");
        Assert.Contains(games, g => g.Name == "Game2" && g.DisplayName == "Game Two");
        Assert.Contains(games, g => g.Name == "Game3" && g.DisplayName == "Game3");
    }

    // Helper methods that mirror the logic that will be in the ViewModel

    private static List<Game> ConvertToGameList(GameData gameData)
    {
        var games = new List<Game>();
        
        foreach (var kvp in gameData.SupportedGames)
        {
            games.Add(new Game
            {
                Name = kvp.Key,
                DisplayName = GetDisplayName(kvp.Value),
                Config = kvp.Value,
                IsInstalled = false
            });
        }

        return games;
    }

    private static string GetDisplayName(GameConfig config)
    {
        return !string.IsNullOrEmpty(config.FullName) 
            ? config.FullName 
            : config.GameName ?? string.Empty;
    }
}
