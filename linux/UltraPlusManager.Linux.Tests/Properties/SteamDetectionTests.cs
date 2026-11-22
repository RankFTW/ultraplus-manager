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
    /// Deep-search property: a game whose installed directory name doesn't exactly (or
    /// case-insensitively) match its configured install_folder - e.g. "Stellar Blade" on
    /// disk vs. "StellarBlade" in gamedata.json - is still matched via GameSearchTerms
    /// aliases, using a real temp directory since the alias scan reads the filesystem
    /// directly rather than through IPathService.
    /// </summary>
    [Fact]
    public void DetectInstalledGames_MatchesByAliasWhenInstallFolderNameDiffers()
    {
        var tempRoot = Directory.CreateTempSubdirectory("uplus_test_");
        try
        {
            var steamRoot = tempRoot.FullName;
            var steamappsPath = Path.Combine(steamRoot, "steamapps");
            var commonPath = Path.Combine(steamappsPath, "common");
            var actualInstallDir = Path.Combine(commonPath, "Stellar Blade");
            Directory.CreateDirectory(actualInstallDir);

            var gameData = new GameData
            {
                Version = "1.0.0",
                SupportedGames = new Dictionary<string, GameConfig>
                {
                    ["StellarBlade"] = new GameConfig
                    {
                        game_name = "StellarBlade",
                        full_name = "Stellar Blade",
                        install_folder = "StellarBlade"
                    }
                },
                GameSearchTerms = new Dictionary<string, string[]>
                {
                    ["StellarBlade"] = new[] { "Stellar Blade", "StellarBlade" }
                }
            };

            var mockPathService = new MockPathService(
                new Dictionary<string, bool>
                {
                    [steamRoot] = true,
                    [steamappsPath] = true,
                    [commonPath] = true
                },
                new Dictionary<string, string>
                {
                    ["~/.steam/steam"] = steamRoot
                });

            var service = new SteamDetectionService(mockPathService);
            var games = service.DetectInstalledGames(gameData);

            Assert.Single(games);
            Assert.True(games[0].IsInstalled);
            // Detection normalizes discovered paths to forward slashes (Linux convention).
            Assert.Equal(actualInstallDir.Replace('\\', '/'), games[0].Path);
        }
        finally
        {
            Directory.Delete(tempRoot.FullName, recursive: true);
        }
    }

    /// <summary>
    /// A short alias (normalized length &lt;= 5) must not be used for matching, to avoid
    /// false positives like a generic term matching an unrelated install.
    /// </summary>
    [Fact]
    public void DetectInstalledGames_IgnoresShortAliasesToAvoidFalsePositives()
    {
        var tempRoot = Directory.CreateTempSubdirectory("uplus_test_");
        try
        {
            var steamRoot = tempRoot.FullName;
            var steamappsPath = Path.Combine(steamRoot, "steamapps");
            var commonPath = Path.Combine(steamappsPath, "common");
            Directory.CreateDirectory(Path.Combine(commonPath, "Ark"));

            var gameData = new GameData
            {
                Version = "1.0.0",
                SupportedGames = new Dictionary<string, GameConfig>
                {
                    ["SomeOtherGame"] = new GameConfig
                    {
                        game_name = "SomeOtherGame",
                        install_folder = "SomeOtherGameFolder"
                    }
                },
                GameSearchTerms = new Dictionary<string, string[]>
                {
                    ["SomeOtherGame"] = new[] { "Ark" }
                }
            };

            var mockPathService = new MockPathService(
                new Dictionary<string, bool>
                {
                    [steamRoot] = true,
                    [steamappsPath] = true,
                    [commonPath] = true
                },
                new Dictionary<string, string>
                {
                    ["~/.steam/steam"] = steamRoot
                });

            var service = new SteamDetectionService(mockPathService);
            var games = service.DetectInstalledGames(gameData);

            Assert.Single(games);
            Assert.False(games[0].IsInstalled);
        }
        finally
        {
            Directory.Delete(tempRoot.FullName, recursive: true);
        }
    }

    /// <summary>
    /// Mock PathService for testing without filesystem access.
    /// Mirrors the real <see cref="PathService"/> contract: every path it returns is
    /// normalized to forward slashes, so tests behave identically whether the suite runs
    /// on Linux or on a Windows dev machine (where Path.Combine emits backslashes).
    /// </summary>
    private class MockPathService : IPathService
    {
        private readonly Dictionary<string, bool> _existingPaths;
        private readonly Dictionary<string, string> _expandOverrides;

        public MockPathService(Dictionary<string, bool> existingPaths, Dictionary<string, string>? expandOverrides = null)
        {
            _existingPaths = NormalizeKeys(existingPaths);
            _expandOverrides = expandOverrides == null
                ? new Dictionary<string, string>()
                : expandOverrides.ToDictionary(kvp => NormalizePath(kvp.Key), kvp => NormalizePath(kvp.Value));
        }

        public string GetDataPath() => "/mock/data";
        public string GetGameDatabasePath() => "/mock/data/gamedata.json";

        public string CombinePath(params string[] paths)
        {
            if (paths == null || paths.Length == 0)
                return string.Empty;

            return NormalizePath(Path.Combine(paths));
        }

        public bool DirectoryExists(string path)
        {
            var expanded = ExpandPath(path);
            return _existingPaths.TryGetValue(expanded, out var exists) && exists;
        }

        public bool FileExists(string path)
        {
            var expanded = ExpandPath(path);
            return _existingPaths.TryGetValue(expanded, out var exists) && exists;
        }

        public string ExpandPath(string path)
        {
            var normalized = NormalizePath(path);
            if (_expandOverrides.TryGetValue(normalized, out var overridden))
            {
                return overridden;
            }
            return normalized; // "~/" prefixes are kept as-is for mock lookups
        }

        private static Dictionary<string, bool> NormalizeKeys(Dictionary<string, bool> paths)
        {
            var normalized = new Dictionary<string, bool>();
            foreach (var kvp in paths)
            {
                normalized[NormalizePath(kvp.Key)] = kvp.Value;
            }
            return normalized;
        }

        private static string NormalizePath(string path)
        {
            return string.IsNullOrEmpty(path) ? path : path.Replace('\\', '/');
        }
    }
}
