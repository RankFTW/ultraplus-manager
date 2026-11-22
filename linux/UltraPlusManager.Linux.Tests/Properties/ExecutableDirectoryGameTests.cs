using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Games with executable_directory (Phantom Blade Zero: platform/steam) keep UE4SS beside an executable
/// that is not under Binaries/Win*.
/// </summary>
public sealed class ExecutableDirectoryGameTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ExecutableDirectoryGameTests", Guid.NewGuid().ToString("N"));

    private string InstallRoot => Path.Combine(_root, "steamapps", "common", "PBZ");

    private static GameConfig CreateConfig(string? executableDirectory) => new()
    {
        game_name = "PhantomBladeZero",
        full_name = "Phantom Blade Zero",
        ue_game_path = "ProjectPBZ",
        exe_path = "platform/steam/PBZ.exe",
        executable_directory = executableDirectory
    };

    private Game CreateGame(string? executableDirectory = "platform/steam")
    {
        Directory.CreateDirectory(Path.Combine(InstallRoot, "platform", "steam"));
        Directory.CreateDirectory(Path.Combine(InstallRoot, "ProjectPBZ", "Content", "Paks"));
        File.WriteAllText(Path.Combine(InstallRoot, "platform", "steam", "PBZ.exe"), "fixture");
        return new Game
        {
            Name = "PhantomBladeZero",
            DisplayName = "Phantom Blade Zero",
            Path = InstallRoot,
            Config = CreateConfig(executableDirectory)
        };
    }

    private string ConfigPathUnder(string folder) => Path.Combine(
        folder, "ue4ss", "Mods", "UltraPlusExtensions", "scripts", "config", "UltraPlusConfig.ini");

    [Fact]
    public void InstallDetector_FindsUltraPlusExtensionsBesideTheExecutableDirectory()
    {
        var game = CreateGame();
        Assert.False(UltraPlusInstallDetector.IsInstalled(game.Path, game.Config));

        Directory.CreateDirectory(Path.Combine(InstallRoot, "platform", "steam", "ue4ss", "Mods", "UltraPlusExtensions"));

        Assert.True(UltraPlusInstallDetector.IsInstalled(game.Path, game.Config));
        Assert.False(UltraPlusInstallDetector.IsInstalled(game.Path, CreateConfig(null)));
    }

    [Fact]
    public void ConfigService_ResolvesTheConfigInsideTheExecutableDirectory()
    {
        var game = CreateGame();
        var expected = ConfigPathUnder(Path.Combine(InstallRoot, "platform", "steam"));
        Directory.CreateDirectory(Path.GetDirectoryName(expected)!);
        File.WriteAllText(expected, "[General]\n");

        // ConfigService reports Linux-style separators regardless of the host.
        Assert.Equal(expected.Replace('\\', '/'), new ConfigService(new TestPaths(_root)).GetConfigPath(game));
    }

    [Fact]
    public async Task Install_PlacesPackageAndInjectionFilesWhereTheArchiveSays()
    {
        var game = CreateGame();
        var zip = Path.Combine(_root, "PhantomBladeZero Ultra Plus v1.0.0.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            foreach (var name in new[]
                     {
                         "ProjectPBZ/Content/Paks/~mods/~UltraPlus_PhantomBladeZero_P.pak",
                         "platform/steam/dwmapi.dll",
                         "platform/steam/ue4ss/Mods/UltraPlusExtensions/scripts/config/UltraPlusConfig.ini"
                     })
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write("fixture");
            }
        }

        var service = new ModService(new TestPaths(_root), new TestVersions());
        Assert.True(await service.InstallFromFileAsync(game, zip));

        Assert.True(File.Exists(Path.Combine(InstallRoot, "ProjectPBZ", "Content", "Paks", "~mods", "~UltraPlus_PhantomBladeZero_P.pak")));
        Assert.True(File.Exists(Path.Combine(InstallRoot, "platform", "steam", "dwmapi.dll")));
        var installedConfig = ConfigPathUnder(Path.Combine(InstallRoot, "platform", "steam"));
        Assert.True(File.Exists(installedConfig));
        Assert.Equal(installedConfig.Replace('\\', '/'), new ConfigService(new TestPaths(_root)).GetConfigPath(game));
        Assert.False(Directory.Exists(Path.Combine(InstallRoot, "ProjectPBZ", "Binaries")));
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

    private sealed class TestVersions : IModVersionService
    {
        public Task<List<ModVersion>> GetLast5VersionsAsync(string gameKey, string? platform = null, string? modFilenamePrefix = null) => Task.FromResult(new List<ModVersion>());
        public Task<ModManifest?> GetModManifestAsync() => Task.FromResult<ModManifest?>(null);
        public string ExtractVersionFromFileName(string fileName) => "1.0.0";
    }

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
}
