using System;
using System.Collections.Generic;
using System.IO;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Covers SteamDetectionService resolving a detected game's Steam AppID from the
/// library's appmanifest_&lt;appid&gt;.acf files, which is what lets the ProtonDB
/// badge/link work (gamedata.json itself has no AppID field).
/// </summary>
public class SteamAppIdResolutionTests : IDisposable
{
    // RealTempPathService.ExpandPath treats this like $HOME, so "~/.steam/steam" (one
    // of SteamDetectionService's default library roots) resolves under here.
    private readonly string _homeRoot;
    private readonly string _steamappsPath;

    public SteamAppIdResolutionTests()
    {
        _homeRoot = Path.Combine(Path.GetTempPath(), $"uplus-steam-{Guid.NewGuid():N}");
        _steamappsPath = Path.Combine(_homeRoot, ".steam", "steam", "steamapps");
        Directory.CreateDirectory(Path.Combine(_steamappsPath, "common", "TestGameFolder"));
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_homeRoot)) Directory.Delete(_homeRoot, recursive: true); } catch { }
    }

    private void WriteAppManifest(string appId, string installDir)
    {
        var content = $"\"AppState\"\n{{\n\t\"appid\"\t\t\"{appId}\"\n\t\"installdir\"\t\t\"{installDir}\"\n}}";
        File.WriteAllText(Path.Combine(_steamappsPath, $"appmanifest_{appId}.acf"), content);
    }

    private static GameData BuildGameData(string installFolder) => new()
    {
        Version = "1.0.0",
        SupportedGames = new Dictionary<string, GameConfig>
        {
            ["TestGame"] = new GameConfig
            {
                game_name = "TestGame",
                full_name = "Test Game",
                install_folder = installFolder
            }
        }
    };

    [Fact]
    public void DetectInstalledGames_WithMatchingAppManifest_SetsSteamAppId()
    {
        WriteAppManifest("2358720", "TestGameFolder");

        var pathService = new RealTempPathService(_homeRoot);
        var service = new SteamDetectionService(pathService);
        var games = service.DetectInstalledGames(BuildGameData("TestGameFolder"));

        Assert.Single(games);
        Assert.True(games[0].IsInstalled);
        Assert.Equal("2358720", games[0].SteamAppId);
    }

    [Fact]
    public void DetectInstalledGames_NoAppManifest_LeavesSteamAppIdNull()
    {
        var pathService = new RealTempPathService(_homeRoot);
        var service = new SteamDetectionService(pathService);
        var games = service.DetectInstalledGames(BuildGameData("TestGameFolder"));

        Assert.Single(games);
        Assert.True(games[0].IsInstalled);
        Assert.Null(games[0].SteamAppId);
    }

    [Fact]
    public void DetectInstalledGames_AppManifestForDifferentInstallDir_DoesNotMatch()
    {
        WriteAppManifest("999", "SomeOtherGame");

        var pathService = new RealTempPathService(_homeRoot);
        var service = new SteamDetectionService(pathService);
        var games = service.DetectInstalledGames(BuildGameData("TestGameFolder"));

        Assert.Single(games);
        Assert.Null(games[0].SteamAppId);
    }

    /// <summary>
    /// Real-filesystem-backed IPathService pointed at a temp "Steam root", since
    /// SteamDetectionService's appmanifest scan uses Directory.GetFiles directly
    /// rather than going through IPathService.
    /// </summary>
    private class RealTempPathService : IPathService
    {
        private readonly string _steamRoot;
        public RealTempPathService(string steamRoot) => _steamRoot = steamRoot;

        public string GetDataPath() => _steamRoot;
        public string GetGameDatabasePath() => CombinePath(_steamRoot, "gamedata.json");
        public string CombinePath(params string[] paths) => Path.Combine(paths);
        public bool DirectoryExists(string path) => Directory.Exists(ExpandPath(path));
        public bool FileExists(string path) => File.Exists(ExpandPath(path));

        public string ExpandPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            if (path.StartsWith("~/") || path == "~")
                return path == "~" ? _steamRoot : Path.Combine(_steamRoot, path.Substring(2));
            return path;
        }
    }
}
