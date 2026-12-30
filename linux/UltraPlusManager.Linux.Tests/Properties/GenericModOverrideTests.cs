using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Models;
using UltraPlusManager.Linux.Services;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

public sealed class GenericModOverrideTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "LinuxGenericModOverrideTests", Guid.NewGuid().ToString("N"));

    private string CreateUnrealGame(string folderName, string projectName = "GameProj", string platform = "Win64")
    {
        var gameRoot = Path.Combine(_root, "steamapps", "common", folderName);
        var binaries = Path.Combine(gameRoot, projectName, "Binaries", platform);
        Directory.CreateDirectory(binaries);
        Directory.CreateDirectory(Path.Combine(gameRoot, projectName, "Content", "Paks"));
        var exePath = Path.Combine(binaries, $"{projectName}-{platform}-Shipping.exe");
        File.WriteAllText(exePath, "fixture");
        return exePath;
    }

    [Theory]
    [InlineData(4, "UE4_Generic")]
    [InlineData(5, "UE5_Generic")]
    public void UserPreferences_RoundTripsGenericModOverrides(int engine, string expectedPrefix)
    {
        Directory.CreateDirectory(_root);
        var service = new UserPreferencesService(new TestPaths(_root));
        var prefs = new UserPreferences
        {
            HideDescriptions = true,
            SettingHighlightDurationSeconds = -1,
            GenericModOverrides = new Dictionary<string, GenericModOverride>
            {
                ["Avowed"] = new GenericModOverride
                {
                    EngineVersion = engine,
                    ExecutablePath = "/games/Avowed/Alabama/Binaries/Win64/Avowed-Win64-Shipping.exe"
                }
            }
        };

        service.Save(prefs);
        var loaded = service.Load();

        Assert.True(loaded.HideDescriptions);
        Assert.Equal(-1, loaded.SettingHighlightDurationSeconds);
        var entry = Assert.Single(loaded.GenericModOverrides);
        Assert.Equal("Avowed", entry.Key);
        Assert.Equal(engine, entry.Value.EngineVersion);
        Assert.Equal(expectedPrefix, UnsupportedGameLayout.GetModPrefix(entry.Value.EngineVersion));
    }

    [Fact]
    public void ApplyGenericModOverrides_AppliesValidOverrideAndPreservesGameIdentity()
    {
        var exePath = CreateUnrealGame("Avowed", "Alabama", "Win64");
        var original = new Game
        {
            Name = "Avowed",
            DisplayName = "Avowed",
            Path = Path.Combine(_root, "steamapps", "common", "Avowed"),
            Platform = "Steam",
            SteamAppId = "2457220",
            ProtonDbTier = "gold",
            ThumbnailPath = "/tmp/Avowed.jpg",
            IsInstalled = true,
            Config = new GameConfig { game_name = "Avowed", ue_game_path = "Alabama", nexus_url = "https://nexusmods.com/1" }
        };
        var list = new List<Game> { original };

        GenericGameService.ApplyGenericModOverrides(list, new Dictionary<string, GenericModOverride>
        {
            ["Avowed"] = new GenericModOverride { EngineVersion = 5, ExecutablePath = exePath }
        });

        var overridden = list[0];
        Assert.Equal("Avowed", overridden.Name);
        Assert.Equal("Avowed", overridden.DisplayName);
        Assert.Equal("Steam", overridden.Platform);
        Assert.Equal("2457220", overridden.SteamAppId);
        Assert.Equal("gold", overridden.ProtonDbTier);
        Assert.Equal("https://nexusmods.com/1", overridden.NexusUrl);
        Assert.Equal("UE5_Generic", overridden.ModSourceDisplay);
        Assert.True(overridden.IsUsingGenericMod);
        Assert.True(GenericGameService.UsesGenericMod(overridden));
        Assert.False(GenericGameService.IsGeneric(overridden));
        Assert.False(overridden.HasModSourceError);
    }

    [Fact]
    public async Task ApplyGenericModOverrides_BrokenExecutable_NeverFallsBackAndBlocksInstall()
    {
        var original = new Game
        {
            Name = "Stalker2",
            DisplayName = "S.T.A.L.K.E.R. 2",
            Path = _root,
            Platform = "Steam",
            IsInstalled = true,
            Config = new GameConfig { game_name = "Stalker2", mod_filename_prefixes = new List<string> { "Stalker2" } }
        };
        var list = new List<Game> { original };

        GenericGameService.ApplyGenericModOverrides(list, new Dictionary<string, GenericModOverride>
        {
            ["Stalker2"] = new GenericModOverride
            {
                EngineVersion = 4,
                ExecutablePath = Path.Combine(_root, "deleted", "Missing.exe")
            }
        });

        var broken = list[0];
        Assert.True(broken.HasModSourceError);
        Assert.Equal("UE4_Generic", broken.ModSourceDisplay);

        var modService = new ModService(new TestPaths(_root), new EmptyVersions());
        Assert.False(await modService.InstallFromS3Async(broken));
        Assert.Contains("Change Mod Source", modService.LastInstallError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task OverriddenSupportedGame_MapsGenericArchiveAndRejectsWrongPrefix()
    {
        var exePath = CreateUnrealGame("SilentHill2", "SHProto", "Win64");
        var original = new Game
        {
            Name = "SilentHill2",
            DisplayName = "Silent Hill 2",
            Path = Path.Combine(_root, "steamapps", "common", "SilentHill2"),
            Platform = "Steam",
            IsInstalled = true,
            Config = new GameConfig { game_name = "SilentHill2", ue_game_path = "SHProto" }
        };

        var overridden = GenericGameService.CreateGenericOverride(original, new GenericModOverride
        {
            EngineVersion = 5,
            ExecutablePath = exePath
        });

        var goodZip = Path.Combine(_root, "UE5_Generic v2.0.0.zip");
        using (var archive = ZipFile.Open(goodZip, ZipArchiveMode.Create))
        {
            WriteZipEntry(archive, "Wrapper/Binaries/Win64/dwmapi.dll", "dll");
            WriteZipEntry(archive, "Wrapper/Binaries/Win64/ue4ss/UE4SS.dll", "ue4ss");
            WriteZipEntry(archive, "Wrapper/Binaries/Win64/ue4ss/Mods/UltraPlusExtensions/scripts/config/UltraPlusConfig.ini", "RayTracing=1\n");
            WriteZipEntry(archive, "Wrapper/Content/Paks/~mods/UltraPlus.pak", "pak");
        }

        var modService = new ModService(new TestPaths(_root), new EmptyVersions());
        Assert.True(await modService.InstallFromFileAsync(overridden, goodZip));

        var exeDir = Path.GetDirectoryName(exePath)!;
        Assert.True(File.Exists(Path.Combine(exeDir, "dwmapi.dll")));
        Assert.True(File.Exists(Path.Combine(overridden.Path, "Content", "Paks", "~mods", "UltraPlus.pak")));
        // Fresh install should also snapshot .default for Reset to Defaults
        Assert.True(File.Exists(Path.Combine(exeDir, "ue4ss", "Mods", "UltraPlusExtensions", "scripts", "config", "UltraPlusConfig.default")));
        Assert.True(UltraPlusInstallDetector.IsInstalled(overridden.Path, overridden.Config));

        // Wrong generic prefix must be rejected
        var wrongZip = Path.Combine(_root, "UE4_Generic v2.0.0.zip");
        File.Copy(goodZip, wrongZip);
        Assert.False(await modService.InstallFromFileAsync(overridden, wrongZip));
        Assert.Contains("UE4_Generic or UE5_Generic", modService.LastInstallError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SkipUE4SS_InstallsOnlyUltraPlusFiles_AndPartialUninstallPreservesUE4SS()
    {
        var exePath = CreateUnrealGame("SkipTest", "SkipProj", "Win64");
        var gameRoot = Path.Combine(_root, "steamapps", "common", "SkipTest");
        var game = new Game
        {
            Name = "SkipTest",
            DisplayName = "Skip Test",
            Path = gameRoot,
            Platform = "Steam",
            IsInstalled = true,
            Config = new GameConfig { game_name = "SkipTest", ue_game_path = "SkipProj" }
        };

        var zipPath = Path.Combine(_root, "SkipTest Ultra v1.0.0.zip");
        using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            WriteZipEntry(archive, "SkipProj/Binaries/Win64/dwmapi.dll", "proxy");
            WriteZipEntry(archive, "SkipProj/Binaries/Win64/ue4ss/UE4SS.dll", "ue4ss");
            WriteZipEntry(archive, "SkipProj/Binaries/Win64/ue4ss/Mods/mods.txt", "mods");
            WriteZipEntry(archive, "SkipProj/Binaries/Win64/ue4ss/Mods/ConsoleEnablerMod/main.lua", "console");
            WriteZipEntry(archive, "SkipProj/Binaries/Win64/ue4ss/Mods/UltraPlusExtensions/scripts/config/UltraPlusConfig.ini", "HDR=1\n");
            WriteZipEntry(archive, "SkipProj/Binaries/Win64/ue4ss/Mods/UObjectCacheMod/main.lua", "cache");
            WriteZipEntry(archive, "SkipProj/Content/Paks/~mods/UltraPlus.pak", "pak");
        }

        var exeDir = Path.GetDirectoryName(exePath)!;
        var modService = new ModService(new TestPaths(_root), new EmptyVersions());

        // 1. Install with skipUE4SS = true
        Assert.True(await modService.InstallFromFileAsync(game, zipPath, skipUE4SS: true));
        Assert.False(File.Exists(Path.Combine(exeDir, "dwmapi.dll")));
        Assert.False(File.Exists(Path.Combine(exeDir, "ue4ss", "UE4SS.dll")));
        Assert.False(File.Exists(Path.Combine(exeDir, "ue4ss", "Mods", "mods.txt")));
        Assert.False(File.Exists(Path.Combine(exeDir, "ue4ss", "Mods", "ConsoleEnablerMod", "main.lua")));
        Assert.True(File.Exists(Path.Combine(exeDir, "ue4ss", "Mods", "UltraPlusExtensions", "scripts", "config", "UltraPlusConfig.ini")));
        Assert.True(File.Exists(Path.Combine(exeDir, "ue4ss", "Mods", "UObjectCacheMod", "main.lua")));
        Assert.True(File.Exists(Path.Combine(gameRoot, "SkipProj", "Content", "Paks", "~mods", "UltraPlus.pak")));

        // 2. Full install, then uninstall with deleteUE4SS = false (Just Ultra+)
        Assert.True(await modService.InstallFromFileAsync(game, zipPath, skipUE4SS: false));
        Assert.True(File.Exists(Path.Combine(exeDir, "ue4ss", "UE4SS.dll")));

        Assert.True(await modService.UninstallModAsync(game, deleteUE4SS: false));
        Assert.True(File.Exists(Path.Combine(exeDir, "ue4ss", "UE4SS.dll")));
        Assert.False(Directory.Exists(Path.Combine(exeDir, "ue4ss", "Mods", "UltraPlusExtensions")));
        Assert.False(File.Exists(Path.Combine(gameRoot, "SkipProj", "Content", "Paks", "~mods", "UltraPlus.pak")));
    }

    [Fact]
    public void TryFindExecutableDirectoryMatch_DetectsCustomExecutableDirectoryGame()
    {
        var pbzRoot = Path.Combine(_root, "PBZ");
        var customExeDir = Path.Combine(pbzRoot, "platform", "steam");
        Directory.CreateDirectory(customExeDir);
        var pbzExe = Path.Combine(customExeDir, "PBZ.exe");
        File.WriteAllText(pbzExe, "fixture");

        var supported = new Dictionary<string, GameConfig>
        {
            ["PhantomBladeZero"] = new GameConfig
            {
                game_name = "Phantom Blade Zero",
                executable_directory = "platform/steam",
                exe_path = "platform/steam/PBZ.exe",
                executable_name = "PBZ.exe"
            }
        };

        var folderMatch = GenericGameService.TryFindExecutableDirectoryMatch(pbzRoot, supported);
        Assert.NotNull(folderMatch);
        Assert.Equal("PhantomBladeZero", folderMatch.Value.Key);

        var exeMatch = GenericGameService.TryFindExecutableDirectoryMatch(pbzExe, supported);
        Assert.NotNull(exeMatch);
        Assert.Equal("PhantomBladeZero", exeMatch.Value.Key);
    }

    private static void WriteZipEntry(ZipArchive archive, string name, string content)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name).Open());
        writer.Write(content);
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

    private sealed class EmptyVersions : IModVersionService
    {
        public Task<List<ModVersion>> GetLast5VersionsAsync(string gameKey, string? platform = null, string? modFilenamePrefix = null) =>
            Task.FromResult(new List<ModVersion>());
        public Task<ModManifest?> GetModManifestAsync() => Task.FromResult<ModManifest?>(null);
        public string ExtractVersionFromFileName(string fileName) => "1.0.0";
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
