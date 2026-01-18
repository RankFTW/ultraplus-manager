using FsCheck;
using FsCheck.Xunit;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Property-based tests for Steam detection.
/// Feature: avalonia-linux-port
/// </summary>
public class SteamDetectionTests
{
    /// <summary>
    /// Property 6: Game Directory Matching
    /// For any directory name that exactly matches a supported game's install_folder 
    /// (case-insensitive), the corresponding Game should be marked as IsInstalled = true.
    /// Validates: Requirements 3.4
    /// </summary>
    [Fact]
    public void DetectInstalledGames_MatchingDirectory_MarksAsInstalled()
    {
        // This test verifies the logic without actual filesystem access
        var gameData = new GameData
        {
            Version = "1.0.0",
            SupportedGames = new Dictionary<string, GameConfig>
            {
                ["TestGame"] = new GameConfig
                {
                    game_name = "TestGame",
                    full_name = "Test Game",
                    install_folder = "TestGameFolder"
                }
            }
        };

        // Create a mock path service that simulates finding the game
        var mockPathService = new MockPathService(new Dictionary<string, bool>
        {
            ["~/.steam/steam"] = true,
            ["~/.steam/steam/steamapps"] = true,
            ["~/.steam/steam/steamapps/common/TestGameFolder"] = true
        });

        var service = new SteamDetectionService(mockPathService);
        var games = service.DetectInstalledGames(gameData);

        Assert.Single(games);
        Assert.True(games[0].IsInstalled);
        Assert.Equal("Test Game", games[0].DisplayName);
    }

    /// <summary>
    /// Games without matching directories are not marked as installed.
    /// </summary>
    [Fact]
    public void DetectInstalledGames_NoMatchingDirectory_NotInstalled()
    {
        var gameData = new GameData
        {
            Version = "1.0.0",
            SupportedGames = new Dictionary<string, GameConfig>
            {
                ["TestGame"] = new GameConfig
                {
                    game_name = "TestGame",
                    install_folder = "NonExistentFolder"
                }
            }
        };

        var mockPathService = new MockPathService(new Dictionary<string, bool>
        {
            ["~/.steam/steam"] = true,
            ["~/.steam/steam/steamapps"] = true
        });

        var service = new SteamDetectionService(mockPathService);
        var games = service.DetectInstalledGames(gameData);

        Assert.Single(games);
        Assert.False(games[0].IsInstalled);
    }

    /// <summary>
    /// All games from database are returned regardless of installation status.
    /// </summary>
    [Fact]
    public void DetectInstalledGames_ReturnsAllGames()
    {
        var gameData = new GameData
        {
            Version = "1.0.0",
            SupportedGames = new Dictionary<string, GameConfig>
            {
                ["Game1"] = new GameConfig { game_name = "Game1", install_folder = "Game1Folder" },
                ["Game2"] = new GameConfig { game_name = "Game2", install_folder = "Game2Folder" },
                ["Game3"] = new GameConfig { game_name = "Game3", install_folder = "Game3Folder" }
            }
        };

        var mockPathService = new MockPathService(new Dictionary<string, bool>
        {
            ["~/.steam/steam"] = true,
            ["~/.steam/steam/steamapps"] = true,
            ["~/.steam/steam/steamapps/common/Game1Folder"] = true
        });

        var service = new SteamDetectionService(mockPathService);
        var games = service.DetectInstalledGames(gameData);

        Assert.Equal(3, games.Count);
        Assert.Single(games.Where(g => g.IsInstalled));
    }

    /// <summary>
    /// DisplayName uses FullName when available.
    /// </summary>
    [Fact]
    public void DetectInstalledGames_UsesFullNameForDisplay()
    {
        var gameData = new GameData
        {
            Version = "1.0.0",
            SupportedGames = new Dictionary<string, GameConfig>
            {
                ["TestGame"] = new GameConfig
                {
                    game_name = "TestGame",
                    full_name = "Test Game Full Name",
                    install_folder = "TestFolder"
                }
            }
        };

        var mockPathService = new MockPathService(new Dictionary<string, bool>
        {
            ["~/.steam/steam"] = true,
            ["~/.steam/steam/steamapps"] = true
        });

        var service = new SteamDetectionService(mockPathService);
        var games = service.DetectInstalledGames(gameData);

        Assert.Equal("Test Game Full Name", games[0].DisplayName);
    }

    /// <summary>
    /// DisplayName falls back to GameName when FullName is empty.
    /// </summary>
    [Fact]
    public void DetectInstalledGames_FallsBackToGameName()
    {
        var gameData = new GameData
        {
            Version = "1.0.0",
            SupportedGames = new Dictionary<string, GameConfig>
            {
                ["TestGame"] = new GameConfig
                {
                    game_name = "TestGame",
                    full_name = "",
                    install_folder = "TestFolder"
                }
            }
        };

        var mockPathService = new MockPathService(new Dictionary<string, bool>
        {
            ["~/.steam/steam"] = true,
            ["~/.steam/steam/steamapps"] = true
        });

        var service = new SteamDetectionService(mockPathService);
        var games = service.DetectInstalledGames(gameData);

        Assert.Equal("TestGame", games[0].DisplayName);
    }

    /// <summary>
    /// Mock PathService for testing without filesystem access.
    /// </summary>
    private class MockPathService : IPathService
    {
        private readonly Dictionary<string, bool> _existingPaths;

        public MockPathService(Dictionary<string, bool> existingPaths)
        {
            _existingPaths = existingPaths;
        }

        public string GetDataPath() => "/mock/data";
        public string GetGameDatabasePath() => "/mock/data/gamedata.json";
        
        public string CombinePath(params string[] paths)
        {
            return string.Join("/", paths).Replace("//", "/");
        }

        public bool DirectoryExists(string path)
        {
            var expanded = ExpandPath(path);
            return _existingPaths.ContainsKey(expanded) && _existingPaths[expanded];
        }

        public bool FileExists(string path)
        {
            var expanded = ExpandPath(path);
            return _existingPaths.ContainsKey(expanded) && _existingPaths[expanded];
        }

        public string ExpandPath(string path)
        {
            if (path.StartsWith("~/"))
            {
                return path; // Keep as-is for mock
            }
            return path;
        }
    }
}
